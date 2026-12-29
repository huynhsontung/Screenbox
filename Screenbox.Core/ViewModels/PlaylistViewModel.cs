using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.System;
using Windows.UI.Xaml.Media.Imaging;

namespace Screenbox.Core.ViewModels;

public sealed partial class PlaylistViewModel : ObservableRecipient,
    IRecentItem,
    IRecipient<QueuePlaybackStateChangedMessage>
{
    private const int ThumbnailDecodePixelHeight = 300;

    private readonly BulkObservableCollection<PlaylistItemViewModel> _items = new();

    public ObservableCollection<PlaylistItemViewModel> Items => _items;

    public double ItemsCount => Items.Count;    // For binding

    [ObservableProperty] public partial string Name { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsPlaying { get; set; }
    [ObservableProperty] public partial bool IsQueueActive { get; set; }
    [ObservableProperty] public partial BitmapImage? Thumbnail { get; set; }
    [ObservableProperty] public partial DateTimeOffset LastUpdated { get; set; } = DateTimeOffset.Now;

    public string Id => _id.ToString();

    public bool HasItems => Items.Count > 0;

    private Guid _id = Guid.NewGuid();

    private bool _isLoading;
    private bool _suppressThumbnailRefresh;
    private int _thumbnailVersion;
    private CancellationTokenSource? _thumbnailCts;
    private Task? _activeThumbnailTask;

    private readonly IPlaylistService _playlistService;
    private readonly IPlaylistThumbnailService _thumbnailService;
    private readonly MediaViewModelFactory _mediaFactory;
    private readonly IFilesService _filesService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _playlistSaveTimer;
    private readonly DispatcherQueueTimer _collageTimer;
    private readonly ILogger<PlaylistViewModel> _logger;

    public PlaylistViewModel(
        IPlaylistService playlistService,
        IPlaylistThumbnailService thumbnailService,
        MediaViewModelFactory mediaFactory,
        IFilesService filesService,
        ILogger<PlaylistViewModel> logger)
        : this(playlistService, thumbnailService, mediaFactory, filesService, logger, WeakReferenceMessenger.Default)
    {
    }

    public PlaylistViewModel(
        IPlaylistService playlistService,
        IPlaylistThumbnailService thumbnailService,
        MediaViewModelFactory mediaFactory,
        IFilesService filesService,
        ILogger<PlaylistViewModel> logger,
        IMessenger messenger)
        : base(messenger)
    {
        _playlistService = playlistService;
        _thumbnailService = thumbnailService;
        _mediaFactory = mediaFactory;
        _filesService = filesService;
        _logger = logger;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _playlistSaveTimer = _dispatcherQueue.CreateTimer();
        _collageTimer = _dispatcherQueue.CreateTimer();

        Items.CollectionChanged += Items_CollectionChanged;

        Messenger.Register<QueuePlaybackStateChangedMessage>(this);
        RefreshPlaybackState();
    }

    private void Items_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ItemsCount));
        OnPropertyChanged(nameof(HasItems));
        PlayCommand.NotifyCanExecuteChanged();
        PlayNextCommand.NotifyCanExecuteChanged();
        AddToQueueCommand.NotifyCanExecuteChanged();

        if (_isLoading)
            return;

        _playlistSaveTimer.Debounce(async () =>
        {
            // Ensures the playlist is up to date when items are reordered.
            try
            {
                await SaveAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to persist playlist '{PlaylistId}'.", Id);
            }
        }, TimeSpan.FromMilliseconds(50));

        if (!_suppressThumbnailRefresh && ShouldRefreshThumbnail(e))
        {
            _collageTimer.Debounce(async () =>
            {
                await RefreshThumbnailAsync();
            }, TimeSpan.FromMilliseconds(50));
        }
    }

    private bool ShouldRefreshThumbnail(NotifyCollectionChangedEventArgs e)
    {
        if (Items.Count == 0)
            return true;

        if (Thumbnail is null && e.Action == NotifyCollectionChangedAction.Add)
            return true;

        const int scanCount = PlaylistThumbnailService.MaxScanCount;
        return e.Action switch
        {
            NotifyCollectionChangedAction.Add => e.NewStartingIndex < scanCount,
            NotifyCollectionChangedAction.Remove => e.OldStartingIndex < scanCount,
            NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Move =>
                e.NewStartingIndex < scanCount || e.OldStartingIndex < scanCount,
            NotifyCollectionChangedAction.Reset => true,
            _ => false
        };
    }

    public QueueSession ToQueueSession()
    {
        return new QueueSession(0, Items.Select(item => item.Media).ToList(), origin: QueueOrigin.ForPlaylist(this));
    }

    /// <summary>
    /// Populates placeholder identity and display metadata without modifying <see cref="Items"/> or triggering persistence.
    /// </summary>
    public void LoadPlaceholder(string id, string displayName)
    {
        if (!Guid.TryParse(id, out _id)) return;
        Name = displayName;
        RefreshPlaybackState();
    }

    public void Load(PlaylistRecordDto persistentPlaylist)
    {
        if (!Guid.TryParse(persistentPlaylist.Id, out _id)) return;
        Name = persistentPlaylist.DisplayName;
        LastUpdated = persistentPlaylist.LastUpdated;
        _isLoading = true;
        try
        {
            RefreshPlaybackState();

            var albumFactory = new AlbumViewModelFactory();
            var artistFactory = new ArtistViewModelFactory();
            var loadedItems = new List<PlaylistItemViewModel>(persistentPlaylist.Items.Count);

            foreach (var item in persistentPlaylist.Items)
            {
                try
                {
                    var vm = ToMediaViewModel(item, albumFactory, artistFactory);
                    loadedItems.Add(new PlaylistItemViewModel(vm));
                }
                catch { }
            }

            _items.ReplaceAll(loadedItems);
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>
    /// Loads the playlist and asynchronously restores access to its persisted files so that
    /// playback works after the app restarts.
    /// </summary>
    public async Task LoadAsync(PlaylistRecordDto persistentPlaylist)
    {
        Load(persistentPlaylist);

        if (_filesService is null)
            return;

        IFileMediaSource[] fileSources = Items
            .Select(item => item.Media.Source)
            .OfType<IFileMediaSource>()
            .Distinct()
            .ToArray();
        if (fileSources.Length == 0)
            return;

        // Resolve in bounded batches so large playlists do not flood the access cache with concurrent requests.
        const int batchSize = 16;
        for (int i = 0; i < fileSources.Length; i += batchSize)
        {
            await Task.WhenAll(fileSources
                .Skip(i)
                .Take(batchSize)
                .Select(EnsureFileAccessAsync));
        }
    }

    private async Task EnsureFileAccessAsync(IFileMediaSource fileSource)
    {
        try
        {
            await _filesService.EnsureFileAccessTokenAsync(fileSource);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to restore file access for a playlist item in '{PlaylistId}'.", Id);
        }
    }

    /// <summary>
    /// Loads the playlist thumbnail from cache, generating and caching a collage if no saved thumbnail exists.
    /// </summary>
    /// <returns>A task that represents the asynchronous load operation.</returns>
    public Task LoadThumbnailAsync()
    {
        if (Thumbnail is not null)
            return Task.CompletedTask;

        if (_activeThumbnailTask is { IsCompleted: false } existingTask)
            return existingTask;

        Task loadTask = LoadThumbnailCoreAsync();
        _activeThumbnailTask = loadTask;

        return loadTask;
    }

    private async Task LoadThumbnailCoreAsync()
    {
        (int version, CancellationToken ct) = BeginThumbnailOperation();
        try
        {
            // Check cache even when Items is empty so recent-playlist placeholders on HomePage display cached art.
            byte[]? cachedBytes = await _thumbnailService.ReadThumbnailAsync(Id, ct);
            if (version != _thumbnailVersion || ct.IsCancellationRequested)
                return;

            if (cachedBytes is not null)
            {
                ApplyThumbnailResult applyResult = await TryApplyThumbnailBytesAsync(cachedBytes, version, ct);
                if (applyResult is ApplyThumbnailResult.Applied or ApplyThumbnailResult.Superseded)
                    return;

                if (version != _thumbnailVersion || ct.IsCancellationRequested)
                    return;

                // Cached file is corrupt or unreadable; remove it and fall through to regeneration.
                await _thumbnailService.DeleteThumbnailAsync(Id);
            }

            if (Items.Count == 0 || version != _thumbnailVersion || ct.IsCancellationRequested)
                return;

            await GenerateThumbnailCoreAsync(version, ct);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer update.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load thumbnail for playlist {PlaylistId}.", Id);
        }
    }

    public async Task SaveAsync()
    {
        LastUpdated = DateTimeOffset.Now;
        var persistentPlaylist = await ToPersistentPlaylistAsync();
        await _playlistService.SavePlaylistAsync(persistentPlaylist);
    }

    private void RefreshPlaybackState()
    {
        var request = new QueuePlaybackStateRequestMessage();
        Messenger.Send(request);
        if (request.HasReceivedResponse)
        {
            UpdatePlaybackState(request.Response);
        }
    }

    public async Task RenameAsync(string newDisplayName)
    {
        Name = newDisplayName;
        await SaveAsync();
    }

    public void Receive(QueuePlaybackStateChangedMessage message)
    {
        UpdatePlaybackState(message.State);
    }

    private void UpdatePlaybackState(QueuePlaybackState state)
    {
        bool isActive = state.SessionId != Guid.Empty &&
                        state.CurrentItem is not null &&
                        (state.Origin?.Matches(RecentItemKind.Playlist, Id) ?? false);
        IsQueueActive = isActive;
        IsPlaying = isActive && state.IsPlaying;
    }

    [RelayCommand(CanExecute = nameof(HasItems))]
    private void Play()
    {
        if (IsQueueActive)
        {
            Messenger.Send(new TogglePlayPauseMessage(showBadge: false));
            return;
        }

        Messenger.Send(new SetQueueMessage(ToQueueSession(), true));
    }

    [RelayCommand(CanExecute = nameof(HasItems))]
    private void PlayNext()
    {
        Messenger.SendPlayNext(Items.Select(item => item.Media).ToList(), QueueOrigin.ForPlaylist(this));
    }

    [RelayCommand(CanExecute = nameof(HasItems))]
    private void AddToQueue()
    {
        Messenger.SendAddToQueue(Items.Select(item => item.Media).ToList(), QueueOrigin.ForPlaylist(this));
    }

    [RelayCommand]
    public async Task AddItemsAsync(IReadOnlyList<MediaViewModel> items)
    {
        if (items.Count == 0) return;

        // AddRange emits Reset for multi-item adds; preserve the scan-window skip when appending beyond MaxScanCount.
        _suppressThumbnailRefresh = Thumbnail is not null && Items.Count >= PlaylistThumbnailService.MaxScanCount;
        try
        {
            _items.AddRange(items.Select(static item => new PlaylistItemViewModel(item)));
        }
        finally
        {
            _suppressThumbnailRefresh = false;
        }

        //await SaveAsync();
        Messenger.Send(new NotificationMessage(NotificationLevel.Success, NotificationKind.PlaylistItemsAdded, title: Name, numericValue: items.Count));
    }

    public async Task AddItemsAtIndexAsync(IReadOnlyList<MediaViewModel> items, int insertIndex = -1)
    {
        if (items.Count == 0) return;

        int effectiveStartIndex = insertIndex < 0 || insertIndex >= Items.Count ? Items.Count : insertIndex;
        _suppressThumbnailRefresh = Thumbnail is not null && effectiveStartIndex >= PlaylistThumbnailService.MaxScanCount;
        try
        {
            using IDisposable? deferred = items.Count > 1 ? _items.DeferNotifications() : null;
            foreach (var item in items)
            {
                var entry = new PlaylistItemViewModel(item);
                if (insertIndex < 0 || insertIndex >= Items.Count)
                {
                    Items.Add(entry);
                }
                else
                {
                    Items.Insert(insertIndex, entry);
                    insertIndex++;
                }
            }
        }
        finally
        {
            _suppressThumbnailRefresh = false;
        }

        //await SaveAsync();
        Messenger.Send(new NotificationMessage(NotificationLevel.Success, NotificationKind.PlaylistItemsAdded, title: Name, numericValue: items.Count));
    }

    /// <summary>
    /// Rebuilds and caches the playlist thumbnail collage from the current <see cref="Items"/>,
    /// or deletes the cached thumbnail when the playlist has no items or readable artwork.
    /// </summary>
    /// <returns>A task that represents the asynchronous refresh operation.</returns>
    public Task RefreshThumbnailAsync()
    {
        Task refreshTask = RefreshThumbnailCoreAsync();
        _activeThumbnailTask = refreshTask;

        return refreshTask;
    }

    private async Task RefreshThumbnailCoreAsync()
    {
        (int version, CancellationToken ct) = BeginThumbnailOperation();

        if (Items.Count == 0)
        {
            Thumbnail = null;
            await _thumbnailService.DeleteThumbnailAsync(Id);
            return;
        }

        try
        {
            await GenerateThumbnailCoreAsync(version, ct);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer update.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update thumbnail for playlist {PlaylistId}.", Id);
        }
    }

    private (int Version, CancellationToken Token) BeginThumbnailOperation()
    {
        _thumbnailCts?.Cancel();
        _thumbnailCts?.Dispose();

        CancellationTokenSource cts = new();
        _thumbnailCts = cts;
        int version = ++_thumbnailVersion;

        return (version, cts.Token);
    }

    private async Task GenerateThumbnailCoreAsync(int version, CancellationToken cancellationToken)
    {
        PlaylistThumbnailItem[] itemsSnapshot = Items
            .Take(PlaylistThumbnailService.MaxScanCount)
            .Select(item => ToThumbnailItem(item.Media))
            .ToArray();
        byte[]? encodedBytes = await _thumbnailService.BuildAndCacheThumbnailAsync(Id, itemsSnapshot, cancellationToken);
        if (version != _thumbnailVersion || cancellationToken.IsCancellationRequested)
            return;

        if (encodedBytes is null)
        {
            Thumbnail = null;
            return;
        }

        await TryApplyThumbnailBytesAsync(encodedBytes, version, cancellationToken);
    }

    private static PlaylistThumbnailItem ToThumbnailItem(MediaViewModel media)
    {
        string? groupKey = null;
        if (media.MediaType == MediaPlaybackType.Music)
        {
            if (media.Album is not null && !string.IsNullOrWhiteSpace(media.Album.Name))
            {
                groupKey = "album:" + media.Album.AlbumKey;
            }
            else if (!string.IsNullOrWhiteSpace(media.MediaInfo.MusicProperties.Album))
            {
                groupKey = "album:" + AlbumViewModelFactory.GetAlbumKey(
                    media.MediaInfo.MusicProperties.Album,
                    media.MediaInfo.MusicProperties.AlbumArtist);
            }
        }

        return new PlaylistThumbnailItem(media.Source, groupKey);
    }

    private enum ApplyThumbnailResult
    {
        Applied,
        Superseded,
        Failed
    }

    private async Task<ApplyThumbnailResult> TryApplyThumbnailBytesAsync(
        byte[] imageBytes,
        int version,
        CancellationToken cancellationToken)
    {
        if (version != _thumbnailVersion || cancellationToken.IsCancellationRequested)
            return ApplyThumbnailResult.Superseded;

        try
        {
            BitmapImage bitmapImage = new()
            {
                DecodePixelType = DecodePixelType.Logical,
                DecodePixelHeight = ThumbnailDecodePixelHeight
            };

            using MemoryStream memoryStream = new(imageBytes);
            await bitmapImage.SetSourceAsync(memoryStream.AsRandomAccessStream());

            if (version != _thumbnailVersion || cancellationToken.IsCancellationRequested)
                return ApplyThumbnailResult.Superseded;

            Thumbnail = bitmapImage;
            return ApplyThumbnailResult.Applied;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (version != _thumbnailVersion || cancellationToken.IsCancellationRequested)
                return ApplyThumbnailResult.Superseded;

            _logger.LogWarning(ex, "Failed to decode cached thumbnail for playlist {PlaylistId}.", Id);
            return ApplyThumbnailResult.Failed;
        }
    }

    private async Task<PlaylistRecordDto> ToPersistentPlaylistAsync()
    {
        PlaylistItemViewModel[] itemsSnapshot = Items.ToArray();
        RawMediaRecordDto[] records = await Task.WhenAll(
            itemsSnapshot.Select(item => CreatePersistentRecordAsync(item.Media)));

        return new PlaylistRecordDto
        {
            Id = _id.ToString(),
            DisplayName = Name,
            LastUpdated = LastUpdated,
            Items = records.ToList()
        };
    }

    private async Task<RawMediaRecordDto> CreatePersistentRecordAsync(MediaViewModel media)
    {
        if (media.Source is IFileMediaSource fileSource && _filesService is not null)
        {
            try
            {
                await _filesService.EnsureFileAccessTokenAsync(fileSource);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to persist file access for a playlist item in '{PlaylistId}'.", Id);
            }
        }

        return RawMediaRecordDto.FromMediaViewModel(media);
    }

    private MediaViewModel ToMediaViewModel(RawMediaRecordDto record, AlbumViewModelFactory albumFactory, ArtistViewModelFactory artistFactory)
    {
        MediaViewModel media;
        bool existing = false;
        if (Uri.TryCreate(record.Path, UriKind.Absolute, out var uri))
        {
            if (_mediaFactory.TryGetOrCreate(uri, out var existingMedia))
            {
                media = existingMedia!;
                existing = true;
            }
            else
            {
                media = _mediaFactory.GetOrCreate(uri);
            }
        }
        else
        {
            media = _mediaFactory.Create(new Uri("about:blank"));
            media.IsAvailable = false;
        }

        if (!existing)
        {
            if (!string.IsNullOrEmpty(record.Title))
                media.Name = record.Title;

            media.MediaInfo = record.ToMediaInfo();

            if (media.MediaType == MediaPlaybackType.Music)
            {
                // Placeholder album and artist for media list view.
                // This path can happen when playlist is loaded before the music library is loaded
                albumFactory.AddSong(media);
                artistFactory.AddSong(media);
                media.Album = albumFactory.SongsToAlbums[media];
                media.Artists = artistFactory.SongsToArtists[media].ToArray();
                media.Album.UpdateProperties();
            }

            if (record.DateAdded != default)
            {
                media.DateAdded = record.DateAdded.ToLocalTime();
            }
        }

        if (!string.IsNullOrEmpty(record.Token) && media.Source is IFileMediaSource fileSource)
        {
            fileSource.Token = record.Token;
        }

        return media;
    }
}
