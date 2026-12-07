using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Events;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.ViewModels;
using Windows.ApplicationModel;
using Windows.Media.Playback;
using Windows.Storage;

namespace Screenbox.Core.Services;

/// <inheritdoc cref="IDiscordPresenceService"/>
/// <remarks>
/// Event driven. An update is offered when the item changes, on play and pause, when the length becomes known, and
/// once a seek has settled for a second. Position ticks are only compared with where playback should be, to notice a
/// seek: Discord draws the progress itself from the timestamps. <see cref="DiscordUpdateThrottle"/> holds updates to
/// one every 4 seconds. One lock guards the state, because VLC raises its events on its own threads.
/// </remarks>
public sealed class DiscordPresenceService : IDiscordPresenceService,
    IRecipient<QueueCurrentItemChangedMessage>,
    IRecipient<PropertyChangedMessage<IMediaPlayer?>>
{
    private static readonly TimeSpan HelperTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SeekSettle = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan SeekTolerance = TimeSpan.FromSeconds(2);

    /// <summary>A library is never this deep. This only stops a walk up the folders from running on forever.</summary>
    private const int MaxFolderDepth = 32;

    private readonly GeneralSettingsContext _settings;
    private readonly LibrarySettingsContext _librarySettings;
    private readonly IDatabaseService _database;
    private readonly IMetadataProviderFactory _metadataProviders;

    // Covers looked up by AniList id, once per show per run, so nothing is asked for twice.
    private readonly Dictionary<string, string> _onlineCovers = [];
    private readonly LibraryContext _libraryContext;
    private readonly PlayerContext _playerContext;
    private readonly PlayQueueContext _playQueueContext;
    private readonly IFilesService _filesService;
    private readonly DiscordActivityLabels _labels;
    private readonly ILogger<DiscordPresenceService> _logger;
    private readonly IMessenger _messenger = WeakReferenceMessenger.Default;
    private readonly Lock _gate = new();
    private readonly DiscordUpdateThrottle _throttle = new();

    // Everything below exists only while the activity is on. _session is new each time it is turned on, so work that
    // finishes after it was turned off can tell, and drops its result.
    private object? _session;
    private NamedPipeServerStream? _pipe;
    private StreamWriter? _writer;
    private Timer? _sendTimer;
    private Timer? _settleTimer;
    private IMediaPlayer? _player;
    private MediaViewModel? _item;
    private MediaViewModel? _describedItem;
    private DiscordMediaSource? _source;
    private TimeSpan _anchorPosition;
    private DateTimeOffset _anchorTime;
    private double _anchorRate;

    // When the app last had nothing playing, which the Browsing activity counts from. Null while something plays.
    private DateTimeOffset? _browsingSince;

    public DiscordPresenceService(
        GeneralSettingsContext settings,
        LibrarySettingsContext librarySettings,
        IDatabaseService database,
        IMetadataProviderFactory metadataProviders,
        LibraryContext libraryContext,
        PlayerContext playerContext,
        PlayQueueContext playQueueContext,
        DiscordActivityLabels labels,
        IFilesService filesService,
        ILogger<DiscordPresenceService> logger)
    {
        _filesService = filesService;
        _settings = settings;
        _librarySettings = librarySettings;
        _database = database;
        _metadataProviders = metadataProviders;
        _libraryContext = libraryContext;
        _playerContext = playerContext;
        _playQueueContext = playQueueContext;
        _labels = labels;
        _logger = logger;
    }

    /// <inheritdoc/>
    public DiscordStatus Status { get; private set; }

    /// <inheritdoc/>
    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            _ = StartAsync();
        }
        else
        {
            Stop(DiscordStatus.None);
        }
    }

    /// <inheritdoc/>
    public void Refresh() => Offer();

    public void Receive(QueueCurrentItemChangedMessage message)
    {
        object? session;
        lock (_gate) session = _session;
        if (session is not null) _ = LoadItemAsync(message.Value, session);
    }

    public void Receive(PropertyChangedMessage<IMediaPlayer?> message)
    {
        if (!ReferenceEquals(message.Sender, _playerContext)) return;
        lock (_gate)
        {
            if (_session is null) return;
            AttachPlayer(message.NewValue);
        }

        Offer();
    }

    private async Task StartAsync()
    {
        object session = new();
        lock (_gate)
        {
            if (_session is not null) return;
            _session = session;
        }

        SetStatus(DiscordStatus.None);
        try
        {
            // Throws when another instance of the app already holds the pipe, which then reports the helper as failed.
            NamedPipeServerStream pipe = new(@"LOCAL\" + DiscordBridgeProtocol.AppPipeName, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            lock (_gate)
            {
                if (_session != session)
                {
                    pipe.Dispose();
                    return;
                }

                _pipe = pipe;
            }

            await FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync();
            using CancellationTokenSource timeout = new(HelperTimeout);
            await pipe.WaitForConnectionAsync(timeout.Token);

            lock (_gate)
            {
                if (_session != session) return;
                _writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
                _sendTimer = new Timer(_ => SendDue());
                _settleTimer = new Timer(_ => Offer());
                AttachPlayer(_playerContext.MediaPlayer);
                _messenger.Register<QueueCurrentItemChangedMessage>(this);
                _messenger.Register<PropertyChangedMessage<IMediaPlayer?>>(this);
            }

            _ = ReadStatusAsync(pipe, session);
            await LoadItemAsync(_playQueueContext.CurrentItem?.Media, session);
        }
        catch (Exception e)
        {
            lock (_gate)
            {
                // Turned off while starting: that already tidied up, and it is not a failure.
                if (_session != session) return;
            }

            _logger.LogWarning(e, "Could not start the Discord helper.");
            Stop(DiscordStatus.HelperFailed);
        }
    }

    /// <summary>Clears the activity and lets the helper go, at once rather than throttled, then drops everything.</summary>
    private void Stop(DiscordStatus status)
    {
        lock (_gate)
        {
            if (_session is not null)
            {
                _session = null;
                _messenger.UnregisterAll(this);
                AttachPlayer(null);
                _sendTimer?.Dispose();
                _settleTimer?.Dispose();
                _sendTimer = null;
                _settleTimer = null;
                _throttle.Reset();
                _item = null;
                _describedItem = null;
                _source = null;
                _browsingSince = null;
                if (_writer is not null)
                {
                    Write(DiscordBridgeProtocol.Clear(DiscordActivityBuilder.ToCommand(null, Environment.ProcessId, NewNonce())));
                    Write(DiscordBridgeProtocol.Quit);
                    _writer = null;
                }

                // Closing the pipe also ends the helper, even if it never read the quit line.
                _pipe?.Dispose();
                _pipe = null;
            }
        }

        SetStatus(status);
    }

    /// <summary>Reads the helper's status lines until it closes its end, which it does only when something went wrong.</summary>
    private async Task ReadStatusAsync(NamedPipeServerStream pipe, object session)
    {
        try
        {
            using StreamReader reader = new(pipe, new UTF8Encoding(false), false, -1, leaveOpen: true);
            while (await reader.ReadLineAsync() is { } line)
            {
                if (line == DiscordBridgeProtocol.StatusConnected) SetStatus(DiscordStatus.Connected);
                else if (line == DiscordBridgeProtocol.StatusAbsent) SetStatus(DiscordStatus.DiscordNotRunning);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // The pipe closed.
        }

        lock (_gate)
        {
            if (_session != session) return;
        }

        _logger.LogWarning("The Discord helper stopped on its own.");
        Stop(DiscordStatus.HelperFailed);
    }

    private async Task LoadItemAsync(MediaViewModel? item, object session)
    {
        lock (_gate)
        {
            if (_session != session) return;
            _item = item;
        }

        DiscordMediaSource? source = item is null ? null : await DescribeAsync(item);
        lock (_gate)
        {
            if (_session != session || !ReferenceEquals(_item, item)) return;
            _describedItem = item;
            _source = source;
        }

        Offer();
    }

    /// <summary>
    /// Reads what the builder needs about a file: its folders up to the library folder, the series folder's custom
    /// title, and the poster's web address. Music is named by its file alone.
    /// </summary>
    [DynamicWindowsRuntimeCast(typeof(StorageFile))]
    private async Task<DiscordMediaSource?> DescribeAsync(MediaViewModel item)
    {
        StorageFile? file = item.Source is IFileMediaSource fileSource ? await _filesService.ResolveFileAsync(fileSource) : null;

        // Music is named by its file alone, so its folders are not read.
        if (item.MediaType == MediaPlaybackType.Music)
        {
            return new DiscordMediaSource(file?.Name ?? item.Name, [], false, null, null, IsMusic: true,
                TitleTag: item.MediaInfo.MusicProperties.Title);
        }
        if (file is null) return new DiscordMediaSource(item.Name, [], false, null, null);

        try
        {
            StorageLibrary library = _libraryContext.VideosStorageLibrary ?? await StorageLibrary.GetLibraryAsync(KnownLibraryId.Videos);
            HashSet<string> roots = new(library.Folders.Select(folder => folder.Path), StringComparer.OrdinalIgnoreCase);

            (IReadOnlyList<string> walked, bool inLibrary) = ShowFolders.Walk(file.Path, roots, MaxFolderDepth);
            List<string> paths = [.. walked];
            List<string> folders = paths.Select(path => Path.GetFileName(path)).ToList();
            int seriesIndex = DiscordActivityBuilder.FindSeriesFolder(folders);
            FolderMetadataDto? series = seriesIndex >= 0 ? await _database.LoadFolderMetadataAsync(paths[seriesIndex]) : null;
            FolderMetadataDto? parent = paths.Count == 0 ? null
                : seriesIndex == 0 ? series
                : await _database.LoadFolderMetadataAsync(paths[0]);

            // A season's own poster, then its series' poster, as on the Home hero, then the show's cover online. The
            // online search stops at the series folder: a franchise folder above it is matched to a different show.
            IReadOnlyList<string> showPaths = seriesIndex >= 0 ? paths.GetRange(0, seriesIndex + 1) : paths;
            // The online cover only stands in where nobody chose a poster: next to the owner's own art it may be a
            // wrong match (a franchise's old OVA, say) contradicting their choice.
            bool ownArt = ArtworkResolver.IsUsersOwnPoster(parent) || ArtworkResolver.IsUsersOwnPoster(series);
            string? posterUrl = parent?.PosterUrl ?? series?.PosterUrl ?? (ownArt ? null : await FindOnlineCoverAsync(showPaths));
            return new DiscordMediaSource(file.Name, folders, inLibrary, series?.CustomTitle, posterUrl);
        }
        catch (Exception e)
        {
            _logger.LogInformation(e, "Could not read the folders above '{Path}'. Its name alone is used.", file.Path);
            return new DiscordMediaSource(file.Name, [], false, null, null);
        }
    }

    /// <summary>
    /// The AniList cover of the nearest folder matched online, for a poster with no web address: one the user chose from
    /// a file, or one scraped before addresses were kept. Asks only while online metadata and Show artwork are both on.
    /// </summary>
    /// <param name="paths">The folders above the file, nearest first.</param>
    private async Task<string?> FindOnlineCoverAsync(IReadOnlyList<string> paths)
    {
        if (!_settings.DiscordShowArtwork || !_librarySettings.MetadataEnabled) return null;

        foreach (string path in paths)
        {
            FolderScrapeCacheDto? match = await _database.LoadScrapeCacheAsync(path);
            // shortcut: only AniList matches are looked up, which is 33 of the owner's 34; add Jikan and TMDB if needed.
            if (match is not { Provider: "anilist", ProviderId: { Length: > 0 } id }) continue;

            lock (_onlineCovers)
            {
                if (_onlineCovers.TryGetValue(id, out string? known)) return known;
            }

            AniListMetadataProvider? aniList = _metadataProviders.GetEnabledProviders().OfType<AniListMetadataProvider>().FirstOrDefault();
            if (aniList is null) return null;

            string? url = await aniList.GetPosterUrlAsync(id, CancellationToken.None);
            // Only a found cover is kept: a failed request is tried again on the next episode.
            if (url is not null) lock (_onlineCovers) _onlineCovers[id] = url;
            return url;
        }

        return null;
    }

    /// <summary>Attaches to the player's events, and detaches from the previous one. The caller holds <see cref="_gate"/>.</summary>
    private void AttachPlayer(IMediaPlayer? player)
    {
        if (ReferenceEquals(player, _player)) return;
        if (_player is { } previous)
        {
            previous.PlaybackStateChanged -= OnPlaybackStateChanged;
            previous.NaturalDurationChanged -= OnNaturalDurationChanged;
            previous.PositionChanged -= OnPositionChanged;
        }

        _player = player;
        if (player is not null)
        {
            player.PlaybackStateChanged += OnPlaybackStateChanged;
            player.NaturalDurationChanged += OnNaturalDurationChanged;
            player.PositionChanged += OnPositionChanged;
        }
    }

    private void OnPlaybackStateChanged(IMediaPlayer sender, ValueChangedEventArgs<MediaPlaybackState> args) => Offer();

    private void OnNaturalDurationChanged(IMediaPlayer sender, ValueChangedEventArgs<TimeSpan> args) => Offer();

    /// <summary>Notices a seek: a position that is not where playback should have got to. Never sends anything itself.</summary>
    private void OnPositionChanged(IMediaPlayer sender, ValueChangedEventArgs<TimeSpan> args)
    {
        lock (_gate)
        {
            if (_settleTimer is null || _source is null) return;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            TimeSpan expected = _anchorPosition + (now - _anchorTime) * _anchorRate;
            if ((args.NewValue - expected).Duration() <= SeekTolerance) return;

            // Waits for the position to settle for a second, so a run of skips becomes one update.
            _anchorPosition = args.NewValue;
            _anchorTime = now;
            _settleTimer.Change(SeekSettle, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Builds what Discord should show now and hands it to the throttle.</summary>
    private void Offer()
    {
        lock (_gate)
        {
            if (_sendTimer is null) return;

            // The item is still being looked up, or is opening: what follows says what to show.
            if (_item is not null && !ReferenceEquals(_describedItem, _item)) return;
            if (_player?.PlaybackState is MediaPlaybackState.Opening or MediaPlaybackState.Buffering) return;

            DateTimeOffset now = DateTimeOffset.UtcNow;
            string state = string.Empty;
            if (_source is not null && _player is { PlaybackState: not MediaPlaybackState.None } player)
            {
                bool playing = player.PlaybackState == MediaPlaybackState.Playing;
                TimeSpan position = player.Position;
                DiscordPlayback playback = new(playing, position, player.NaturalDuration);
                DiscordActivity activity = _source.IsMusic
                    ? DiscordActivityBuilder.BuildMusic(_source.FileName, playback, _labels, now, _source.TitleTag)
                    : DiscordActivityBuilder.Build(
                        _source, playback, _settings.DiscordShowArtwork, _settings.DiscordShowEpisodeTitle, _labels, now);
                state = DiscordActivityBuilder.ToJson(activity);
                _anchorPosition = position;
                _anchorTime = now;
                _anchorRate = playing ? player.PlaybackRate : 0;
                _browsingSince = null;
            }
            else
            {
                // Nothing playing or paused. The start stays put while idle, so the same text repeats and the throttle drops it.
                _browsingSince ??= now;
                state = DiscordActivityBuilder.ToJson(DiscordActivityBuilder.BuildBrowsing(_labels, _browsingSince.Value));
            }

            // An empty state would clear the activity; while connected there is always something to show.
            if (_throttle.Offer(state, now) is { } due)
            {
                _sendTimer.Change(due - now, Timeout.InfiniteTimeSpan);
            }
        }
    }

    private void SendDue()
    {
        lock (_gate)
        {
            if (_sendTimer is null) return;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            if (_throttle.TakeDue(now) is not { } state)
            {
                // The timer can fire a moment early. Try again when the state is due.
                if (_throttle.PendingDue is { } due) _sendTimer.Change(due - now + TimeSpan.FromMilliseconds(20), Timeout.InfiniteTimeSpan);
                return;
            }

            string command = DiscordActivityBuilder.ToCommand(state.Length == 0 ? null : state, Environment.ProcessId, NewNonce());
            Write(state.Length == 0 ? DiscordBridgeProtocol.Clear(command) : DiscordBridgeProtocol.Set(command));
        }
    }

    /// <summary>Writes one line to the helper. The caller holds <see cref="_gate"/>.</summary>
    private void Write(string line)
    {
        try
        {
            _writer?.WriteLine(line);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // The helper has gone; ReadStatusAsync reports it.
        }
    }

    private void SetStatus(DiscordStatus status)
    {
        lock (_gate)
        {
            if (Status == status) return;
            Status = status;
        }

        _messenger.Send(new DiscordStatusChangedMessage(status));
    }

    private static string NewNonce() => Guid.NewGuid().ToString();
}
