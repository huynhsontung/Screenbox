using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Events;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Windows.Media.Playback;
using Windows.Storage;
using Screenbox.Core.MediaSources;
using Windows.Storage.Search;

namespace Screenbox.Core.ViewModels;

public sealed partial class CompositeTrackPickerViewModel : ObservableRecipient,
    IRecipient<QueueCurrentItemChangedMessage>
{
    public ObservableCollection<string> SubtitleTracks { get; }

    public ObservableCollection<string> AudioTracks { get; }

    public ObservableCollection<string> VideoTracks { get; }

    private ISubtitleTrackList? ItemSubtitleTrackList => MediaPlayer?.PlaybackItem?.SubtitleTracks;

    private ISingleSelectMediaTrackList<AudioTrack>? ItemAudioTrackList => MediaPlayer?.PlaybackItem?.AudioTracks;

    private ISingleSelectMediaTrackList<VideoTrack>? ItemVideoTrackList => MediaPlayer?.PlaybackItem?.VideoTracks;

    private IMediaPlayer? MediaPlayer => _playerContext.MediaPlayer;

    /// <summary>
    /// The currently selected subtitle track UI index.
    /// <list type="bullet">
    /// <item><description><c>0</c> = subtitles disabled (corresponds to the prepended "Disable" option in the UI).</description></item>
    /// <item><description><c>1</c> to <c>SubtitleTracks.Count</c> = the <c>SelectedIndex</c> of an enabled subtitle track in the UI; the
    /// actual underlying subtitle track index is typically obtained by subtracting <c>1</c> from this value.</description></item>
    /// </list>
    /// </summary>
    [ObservableProperty] public partial int SubtitleTrackIndex { get; set; }

    /// <summary>
    /// The currently selected audio track index. <c>-1</c> means no track is selected.
    /// </summary>
    [ObservableProperty] public partial int AudioTrackIndex { get; set; }

    /// <summary>
    /// The currently selected video track index. <c>-1</c> means no track is selected.
    /// </summary>
    [ObservableProperty] public partial int VideoTrackIndex { get; set; }

    /// <summary>The show playing now, or null when the file has no show folder.</summary>
    [ObservableProperty] public partial string? ShowName { get; set; }

    /// <summary>The audio track the show's default chose, as the menu counts it, or <c>-1</c>.</summary>
    [ObservableProperty] public partial int AudioDefaultIndex { get; set; }

    /// <summary>The subtitle row the show's default chose, as the menu counts it with Disable at <c>0</c>, or <c>-1</c>.</summary>
    [ObservableProperty] public partial int SubtitleDefaultIndex { get; set; }

    /// <summary>The show's audio default when this episode has nothing close to it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTrackWarning))]
    public partial TrackPreference? MissingAudio { get; set; }

    /// <summary>The show's subtitle default when this episode has nothing close to it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTrackWarning))]
    public partial TrackPreference? MissingSubtitle { get; set; }

    /// <summary>True when the show's defaults could not be read or saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTrackWarning))]
    public partial bool DefaultsFailed { get; set; }

    /// <summary>True when a show default could not be used for this episode, which the "!" on the button shows.</summary>
    public bool HasTrackWarning => MissingAudio is not null || MissingSubtitle is not null || DefaultsFailed;

    // The folders searched above a file for its show, as on Discord.
    private const int MaxFolderDepth = 32;
    /// <summary>
    /// Gets or sets a value that indicates whether the flyout shows audio, subtitle,
    /// or composite options in the picker.
    /// </summary>
    /// <returns>
    /// A value of the enumeration that indicates whether the flyout shows audio, subtitle,
    /// or composite options. The default is <b><see cref="TrackPickerDisplayMode.Composite"/></b>.
    /// </returns>
    [ObservableProperty]
    public partial TrackPickerDisplayMode DisplayMode { get; set; } = TrackPickerDisplayMode.Composite;

    private readonly IFilesService _filesService;
    private readonly PlaybackSettingsContext _playbackSettings;
    private readonly PlayerContext _playerContext;
    private readonly ILogger<CompositeTrackPickerViewModel> _logger;
    private readonly IShowTrackDefaultsStore _trackDefaultsStore;
    private readonly LibraryContext _libraryContext;
    private const int NoTrack = int.MinValue;
    private ShowLocation? _show;
    private IReadOnlyList<ShowTrackDefaultsDto> _defaults = [];
    private int _defaultsGeneration;
    private int _wantedAudioTrackId = NoTrack;
    private bool _flyoutOpened;
    private bool _isRebuildingTrackLists;
    private CancellationTokenSource? _cts;

    public CompositeTrackPickerViewModel(PlayerContext playerContext, IFilesService filesService,
        PlaybackSettingsContext playbackSettings, IShowTrackDefaultsStore trackDefaultsStore, LibraryContext libraryContext,
        ILogger<CompositeTrackPickerViewModel> logger)
    {
        _filesService = filesService;
        _playbackSettings = playbackSettings;
        _trackDefaultsStore = trackDefaultsStore;
        _libraryContext = libraryContext;
        _playerContext = playerContext;
        _logger = logger;
        AudioDefaultIndex = -1;
        SubtitleDefaultIndex = -1;
        SubtitleTracks = new ObservableCollection<string>();
        AudioTracks = new ObservableCollection<string>();
        VideoTracks = new ObservableCollection<string>();
        DisplayMode = TrackPickerDisplayMode.Composite;

        Messenger.Register<QueueCurrentItemChangedMessage>(this);
    }

    /// <summary>
    /// Try load a subtitle in the same directory with the same name
    /// </summary>
    public async void Receive(QueueCurrentItemChangedMessage message)
    {
        _cts?.Cancel();
        ResetShowDefaults();
        if (MediaPlayer is not VlcMediaPlayer player) return;
        if (message.Value is not { MediaType: MediaPlaybackType.Video } media ||
            media.Source is not IFileMediaSource fileSource ||
            await fileSource.GetStorageFileAsync() is not { } file)
            return;

        bool subtitleInitialized = false;
        var playbackSubtitleTrackList = MediaPlayer.PlaybackItem?.SubtitleTracks;
        if (playbackSubtitleTrackList == null) return;
        if (playbackSubtitleTrackList.Count > 0) subtitleInitialized = true;

        if (!subtitleInitialized)
        {
            IReadOnlyList<StorageFile> subtitles = await GetSubtitlesForFile(file, message.NeighboringFilesQuery);
            foreach (StorageFile subtitleFile in subtitles)
            {
                // Preload subtitle but don't select it
                playbackSubtitleTrackList.AddExternalSubtitle(subtitleFile, false);
            }
        }

        if (!subtitleInitialized && MediaPlayer.PlaybackItem is { } playbackItem)
        {
            try
            {
                using var cts = new CancellationTokenSource();
                _cts = cts;
                await playbackItem.WaitForParsedAsync(TimeSpan.FromSeconds(5), cts.Token);
            }
            catch (OperationCanceledException)
            {
                // pass
            }
            finally
            {
                _cts = null;
            }
        }

        if (player.PlaybackItem is { } item)
        {
            await ApplyTrackDefaultsAsync(player, item, file);
        }
    }

    /// <summary>
    /// Starts the episode with its show's default tracks, or the closest ones another release has, then the languages
    /// last picked. A default with nothing close in this episode is reported for the "!" on the button.
    /// </summary>
    private async Task ApplyTrackDefaultsAsync(VlcMediaPlayer player, IPlaybackItem item, StorageFile file)
    {
        int generation = _defaultsGeneration;
        HashSet<string> roots = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            StorageLibrary library = _libraryContext.VideosStorageLibrary ?? await StorageLibrary.GetLibraryAsync(KnownLibraryId.Videos);
            roots.UnionWith(library.Folders.Select(folder => folder.Path));
        }
        catch (Exception e)
        {
            // Without the library the show is still found by walking up from the file.
            _logger.LogInformation(e, "Could not read the video library's folders.");
        }

        ShowLocation? show = ShowFolders.Locate(file.Path, roots, MaxFolderDepth);
        IReadOnlyList<ShowTrackDefaultsDto> defaults = [];
        bool failed = false;
        if (show is not null)
        {
            try
            {
                defaults = await _trackDefaultsStore.ListShowTrackDefaultsAsync();
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Could not read the audio and subtitle defaults for '{Show}'.", show.ShowPath);
                failed = true;
            }
        }

        // The next episode has started meanwhile.
        if (generation != _defaultsGeneration) return;

        _show = show;
        _defaults = defaults;
        ShowName = show?.ShowName;
        DefaultsFailed = failed;
        RefreshShowDefaults(item);

        int audioIndex = AudioDefaultIndex >= 0 ? AudioDefaultIndex : FindLanguage(item.AudioTracks, _playbackSettings.AudioLanguage);
        if (audioIndex >= 0 && audioIndex < item.AudioTracks.Count)
        {
            item.AudioTracks.SelectedIndex = audioIndex;
            _wantedAudioTrackId = int.TryParse(item.AudioTracks[audioIndex].Id, out int trackId) ? trackId : NoTrack;

            // VLC can still choose the file's own track when it starts, so the choice is made again once it plays.
            player.PlaybackStateChanged -= OnPlaybackStateChanged;
            player.PlaybackStateChanged += OnPlaybackStateChanged;
        }

        if (SubtitleDefaultIndex >= 0)
        {
            item.SubtitleTracks.SelectedIndex = SubtitleDefaultIndex - 1;
        }
        else
        {
            TrySetSubtitleFromLanguage(item.SubtitleTracks, _playbackSettings.SubtitleLanguage);
        }
    }

    private void OnPlaybackStateChanged(IMediaPlayer sender, ValueChangedEventArgs<MediaPlaybackState> args)
    {
        if (args.NewValue != MediaPlaybackState.Playing || sender is not VlcMediaPlayer player) return;
        sender.PlaybackStateChanged -= OnPlaybackStateChanged;
        int id = _wantedAudioTrackId;
        if (id == NoTrack) return;

        // LibVLC must not be called from inside one of its own events.
        _ = Task.Run(() =>
        {
            int playing = player.VlcPlayer.AudioTrack;
            if (playing != id) player.VlcPlayer.SetAudioTrack(id);
            _logger.LogInformation("Audio track {Chosen} chosen; VLC started on {Playing} and is now on {Now}.", id, playing, player.VlcPlayer.AudioTrack);
        });
    }

    /// <summary>Works out which rows the show's defaults point at in this episode, without changing the selection.</summary>
    private void RefreshShowDefaults(IPlaybackItem item)
    {
        AudioDefaultIndex = -1;
        SubtitleDefaultIndex = -1;
        MissingAudio = null;
        MissingSubtitle = null;
        if (_show is null) return;

        if (TrackDefaults.Find(_show, _defaults, TrackKind.Audio)?.Preference is { } audio)
        {
            (int index, TrackMatchQuality quality) = TrackDefaults.Match(Describe(item.AudioTracks), audio);
            if (quality == TrackMatchQuality.None) MissingAudio = audio;
            else AudioDefaultIndex = index;
        }

        if (TrackDefaults.Find(_show, _defaults, TrackKind.Subtitle)?.Preference is { } subtitle)
        {
            (int index, TrackMatchQuality quality) = TrackDefaults.Match(Describe(item.SubtitleTracks), subtitle);
            if (quality == TrackMatchQuality.None) MissingSubtitle = subtitle;
            else SubtitleDefaultIndex = index + 1;
        }
    }

    private void ResetShowDefaults()
    {
        _defaultsGeneration++;
        _show = null;
        _defaults = [];
        _wantedAudioTrackId = NoTrack;
        ShowName = null;
        DefaultsFailed = false;
        AudioDefaultIndex = -1;
        SubtitleDefaultIndex = -1;
        MissingAudio = null;
        MissingSubtitle = null;
    }

    /// <summary>
    /// Makes a track this show's default and plays it, or, when it already is the default, stops using it. The index is
    /// the menu's: for subtitles, <c>0</c> is Disable.
    /// </summary>
    /// <param name="kind">Audio or subtitles.</param>
    /// <param name="menuIndex">The row.</param>
    /// <param name="displayLabel">The row's name as the menu shows it, for the notification.</param>
    public async Task ToggleShowDefaultAsync(TrackKind kind, int menuIndex, string displayLabel)
    {
        if (_show is not { } show || MediaPlayer?.PlaybackItem is not { } item) return;

        bool isDefault = menuIndex >= 0 && menuIndex == (kind == TrackKind.Audio ? AudioDefaultIndex : SubtitleDefaultIndex);
        ShowTrackDefaultsDto updated;
        if (isDefault && TrackDefaults.Find(show, _defaults, kind) is { } current)
        {
            updated = kind == TrackKind.Audio ? current.Row with { Audio = null } : current.Row with { Subtitle = null };
        }
        else
        {
            if (PreferenceAt(item, kind, menuIndex) is not { } preference) return;
            ShowTrackDefaultsDto row = _defaults.FirstOrDefault(r => string.Equals(r.ShowPath, show.ShowPath, StringComparison.OrdinalIgnoreCase))
                                       ?? new ShowTrackDefaultsDto(show.ShowPath, show.ShowName, null, null);
            updated = kind == TrackKind.Audio ? row with { Audio = preference } : row with { Subtitle = preference };
            if (kind == TrackKind.Audio) AudioTrackIndex = menuIndex;
            else SubtitleTrackIndex = menuIndex;
        }

        int generation = _defaultsGeneration;
        try
        {
            await _trackDefaultsStore.SaveShowTrackDefaultsAsync(updated);
            List<ShowTrackDefaultsDto> defaults = await _trackDefaultsStore.ListShowTrackDefaultsAsync();
            if (generation != _defaultsGeneration) return;
            _defaults = defaults;
            DefaultsFailed = false;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Could not save the {Kind} default for '{Show}'.", kind, show.ShowPath);
            if (generation == _defaultsGeneration) DefaultsFailed = true;
            return;
        }

        RefreshShowDefaults(item);
        Messenger.Send(new NotificationMessage(NotificationLevel.Success,
            isDefault ? NotificationKind.ShowDefaultCleared : NotificationKind.ShowDefaultSet, title: show.ShowName, message: displayLabel));
    }

    private static TrackPreference? PreferenceAt(IPlaybackItem item, TrackKind kind, int menuIndex)
    {
        if (kind == TrackKind.Subtitle && menuIndex == 0) return new TrackPreference(string.Empty, string.Empty, string.Empty, IsOff: true);

        int index = kind == TrackKind.Audio ? menuIndex : menuIndex - 1;
        IReadOnlyList<TrackInfo> tracks = kind == TrackKind.Audio ? Describe(item.AudioTracks) : Describe(item.SubtitleTracks);
        if (index < 0 || index >= tracks.Count) return null;
        TrackInfo track = tracks[index];
        return new TrackPreference(track.Label, track.Language, track.LanguageTag);
    }

    // A track with no name is known by its place, so two unnamed tracks stay apart.
    private static List<TrackInfo> Describe<T>(IEnumerable<T> tracks) where T : MediaTrack =>
        tracks.Select((track, i) => new TrackInfo(string.IsNullOrEmpty(track.Label) ? $"#{i + 1}" : track.Label, track.Language, track.LanguageTag)).ToList();

    /// <summary>The first track in a remembered language, written as "tag,name", or <c>-1</c>.</summary>
    private static int FindLanguage<T>(IReadOnlyList<T> tracks, string remembered) where T : MediaTrack
    {
        foreach (string language in remembered.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            for (int i = 0; i < tracks.Count; i++)
            {
                if (language == tracks[i].LanguageTag || language.Equals(tracks[i].Language, StringComparison.CurrentCultureIgnoreCase)) return i;
            }
        }

        return -1;
    }

    private static void TrySetSubtitleFromLanguage(ISubtitleTrackList subtitleTrackList, string persistentLanguage)
    {
        // Check persistent subtitle value to try and select a subtitle
        if (!string.IsNullOrEmpty(persistentLanguage))
        {
            // If there is only one subtitle then select it
            if (subtitleTrackList.Count == 1)
            {
                subtitleTrackList.SelectedIndex = 0;
                return;
            }

            // Try to select the subtitle with the same language as the persistent value
            var langPreferences = persistentLanguage.Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (string language in langPreferences)
            {
                for (int i = 0; i < subtitleTrackList.Count; i++)
                {
                    var subtitleTrack = subtitleTrackList[i];
                    // Try to match language tag first, then language name
                    if (language == subtitleTrack.LanguageTag || language.Equals(subtitleTrack.Language, StringComparison.CurrentCultureIgnoreCase))
                    {
                        subtitleTrackList.SelectedIndex = i;
                        break;
                    }
                }
            }
        }
    }

    private async Task<IReadOnlyList<StorageFile>> GetSubtitlesForFile(StorageFile sourceFile, StorageFileQueryResult? neighboringFilesQuery = null)
    {
        IReadOnlyList<StorageFile> subtitles = Array.Empty<StorageFile>();
        string rawName = Path.GetFileNameWithoutExtension(sourceFile.Name);

        // 1. Define your separators
        char[] separators = [' ', '.', '_', '-', '[', ']', '(', ')', '{', '}', ',', ';', '"', '\''];

        // 2. Break the name into tokens, removing empty entries to avoid double wildcards (**)
        string[] tokens = rawName.Split(separators, StringSplitOptions.RemoveEmptyEntries);

        if (tokens.Length == 0) return subtitles;

        // If we have a neighboring files query from the playlist, use it and filter for subtitles
        if (neighboringFilesQuery != null)
        {
            try
            {
                var escapedTokens = tokens.Select(token => Regex.Escape(token)).ToList();

                // STRATEGY A: Strict "Skeleton" Match
                var strictRegexPattern = "^" + string.Join(".*", escapedTokens) + ".*$";
                IReadOnlyList<StorageFile> files = await neighboringFilesQuery.GetFilesAsync(0, 50);
                subtitles = files.Where(f =>
                       f.IsSupportedSubtitle() && Regex.IsMatch(f.Name, strictRegexPattern, RegexOptions.IgnoreCase))
                    .ToArray();
                if (subtitles.Count == 0 && tokens.Length > 1)
                {
                    // STRATEGY B: Fallback (Partial Tokens Match)
                    var fallbackPattern = "^" + string.Join(".*", escapedTokens.Take(Math.Min(escapedTokens.Count - 1, 3))) + ".*$";
                    subtitles = files.Where(f =>
                            f.IsSupportedSubtitle() && Regex.IsMatch(f.Name, fallbackPattern, RegexOptions.IgnoreCase))
                        .ToArray();
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to enumerate matching subtitle files for file type '{FileType}'.", sourceFile.FileType);
            }
        }
        else
        {
            // Fallback to creating a new query with subtitle filter

            // STRATEGY A: Strict "Skeleton" Match
            // "Iron.Man.2008" -> "Iron*Man*2008*"
            string strictPattern = string.Join("*", tokens) + "*";

            QueryOptions options = new(CommonFileQuery.DefaultQuery, FilesHelpers.SupportedSubtitleFormats.ToArray())
            {
                ApplicationSearchFilter = $"System.FileName:~\"{strictPattern}\""
            };

            var query = await _filesService.GetNeighboringFilesQueryAsync(sourceFile, options);
            if (query != null)
            {
                subtitles = await query.GetFilesAsync(0, 50);

                // STRATEGY B: Fallback (Partial Tokens Match)
                // If "Iron*Man*2008*" fails, try "Iron*Man*"
                if (subtitles.Count == 0 && tokens.Length > 1)
                {
                    string fallbackPattern = string.Join("*", tokens.Take(Math.Min(tokens.Length - 1, 3))) + "*";
                    options.ApplicationSearchFilter = $"System.FileName:~\"{fallbackPattern}\"";
                    query.ApplyNewQueryOptions(options);
                    subtitles = await query.GetFilesAsync(0, 50);
                }
            }
        }

        return subtitles;
    }

    partial void OnSubtitleTrackIndexChanged(int value)
    {
        if (ItemSubtitleTrackList == null || _isRebuildingTrackLists) return;

        // VM index 0 maps to actual track index -1, which is "Disable"
        if (!SubtitlePickerRow.TryGetTrackIndex(value, out value)) return;
        if (value >= ItemSubtitleTrackList.Count) return;
        ItemSubtitleTrackList.SelectedIndex = value;

        if (!_flyoutOpened) return;

        if (value < 0)
        {
            _playbackSettings.SubtitleLanguage = string.Empty;
        }
        else if (value < SubtitleTracks.Count)
        {
            var subtitle = ItemSubtitleTrackList[value];
            _playbackSettings.SubtitleLanguage =
                $"{subtitle.LanguageTag},{subtitle.Language},{LanguageHelper.GetPreferredLanguage().Substring(0, 2)}";
        }
    }

    partial void OnAudioTrackIndexChanged(int value)
    {
        if (ItemAudioTrackList == null || _isRebuildingTrackLists || value < 0 || value >= ItemAudioTrackList.Count) return;
        ItemAudioTrackList.SelectedIndex = value;
        _wantedAudioTrackId = int.TryParse(ItemAudioTrackList[value].Id, out int trackId) ? trackId : NoTrack;

        // A track picked in the menu is remembered for every video, as subtitles are.
        if (!_flyoutOpened) return;
        AudioTrack track = ItemAudioTrackList[value];
        _playbackSettings.AudioLanguage = $"{track.LanguageTag},{track.Language}";
    }

    partial void OnVideoTrackIndexChanged(int value)
    {
        if (ItemVideoTrackList != null && !_isRebuildingTrackLists && value >= 0 && value < ItemVideoTrackList.Count)
            ItemVideoTrackList.SelectedIndex = value;
    }

    /// <summary>
    /// Adds a subtitle file to the current media.
    /// </summary>
    [RelayCommand]
    private async Task AddSubtitleAsync()
    {
        try
        {
            if (ItemSubtitleTrackList == null) return;
            StorageFile? file = await _filesService.PickFileAsync(FilesHelpers.SupportedSubtitleFormats.Add("*").ToArray());
            if (file == null) return;

            ItemSubtitleTrackList.AddExternalSubtitle(file, true);
            Messenger.Send(new NotificationMessage(NotificationLevel.Success, NotificationKind.SubtitleAdded, message: file.Name));
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.SubtitleLoadFailed, message: e.Message));
        }
    }

    public void OnFlyoutOpening()
    {
        // Replacing the rows can move or clear the ListView's selection, which is not the user
        // choosing a track. The indexes are set from the playing item straight afterwards.
        _isRebuildingTrackLists = true;
        UpdateSubtitleTrackList();
        UpdateAudioTrackList();
        UpdateVideoTrackList();
        _isRebuildingTrackLists = false;

        SubtitleTrackIndex = (ItemSubtitleTrackList?.SelectedIndex + 1) ?? 0;
        AudioTrackIndex = ItemAudioTrackList?.SelectedIndex ?? -1;
        VideoTrackIndex = ItemVideoTrackList?.SelectedIndex ?? -1;

        _flyoutOpened = true;
    }

    public void OnFlyoutClosed()
    {
        _flyoutOpened = false;
        DisplayMode = TrackPickerDisplayMode.Composite;
    }

    [RelayCommand]
    private void SetDisplayMode(TrackPickerDisplayMode value)
    {
        DisplayMode = value;
    }

    private void UpdateAudioTrackList()
    {
        if (ItemAudioTrackList == null) return;
        ItemAudioTrackList.Refresh();
        var trackLabels = ItemAudioTrackList.Select(track => track.Label).ToList();
        AudioTracks.SyncItems(trackLabels);
    }

    private void UpdateVideoTrackList()
    {
        if (ItemVideoTrackList == null) return;
        ItemVideoTrackList.Refresh();
        var trackLabels = ItemVideoTrackList.Select(track => track.Label).ToList();
        VideoTracks.SyncItems(trackLabels);
    }

    private void UpdateSubtitleTrackList()
    {
        if (ItemSubtitleTrackList == null) return;
        var trackLabels = ItemSubtitleTrackList.Select(track => track.Label).ToList();
        SubtitleTracks.SyncItems(trackLabels);
    }
}
