using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.System;

namespace Screenbox.Core.ViewModels;

public sealed partial class HomePageViewModel : ObservableRecipient,
    IRecipient<PropertyChangedMessage<IReadOnlyList<IRecentItem>>>,
    IRecipient<TenFootModeChangedMessage>,
    IRecipient<SettingChangedMessage<GeneralSettingsContext, bool>>,
    IRecipient<NetworkSourcesChangedMessage>
{
    public ObservableCollection<IRecentItem> Recent { get; } = [];

    public ObservableCollection<RemovableDriveInfo> RemovableDrives { get; } = [];

    public ObservableCollection<NetworkSource> PinnedNetworkSources { get; } = [];

    public ObservableCollection<PlaylistViewModel> Playlists => _playlistsContext.Playlists;

    public IReadOnlyList<HomeOnboardingActionKind> OnboardingActions { get; } =
        (HomeOnboardingActionKind[])[
            HomeOnboardingActionKind.BrowseUsbMedia,
            HomeOnboardingActionKind.NetworkSources,
            HomeOnboardingActionKind.OpenUrl
        ];

    public IReadOnlyList<HomeShortcutTarget> LibraryShortcuts { get; } =
        (HomeShortcutTarget[])[
            HomeShortcutTarget.Videos,
            HomeShortcutTarget.Music,
            HomeShortcutTarget.Network,
            HomeShortcutTarget.Playlists
        ];

    public SelectionViewModel Selection { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOnboardingHero))]
    [NotifyPropertyChangedFor(nameof(ShowDesktopWelcome))]
    public partial bool IsTenFootEnabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContinueWatching))]
    [NotifyPropertyChangedFor(nameof(ShowOnboardingHero))]
    public partial bool ShowRecentSetting { get; set; }

    public bool IsXbox => _platformInfo.IsXbox;

    public bool ShowContinueWatching => ShowRecentSetting && Recent.Count > 0;

    public bool ShowOnboardingHero => IsTenFootEnabled && ShowRecentSetting && Recent.Count == 0;

    public bool ShowDesktopWelcome => !IsTenFootEnabled && Recent.Count == 0;

    public bool ShowUsbEmptyCard => RemovableDrives.Count == 0;

    public bool ShowUsbPermissionGuidance => IsXbox && RemovableDrives.Any(d => !d.IsAccessible || d.IsEmpty);

    public bool HasPinnedNetworkSources => PinnedNetworkSources.Count > 0;

    public bool HasPlaylists => Playlists.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ContextAlbum))]
    [NotifyPropertyChangedFor(nameof(ContextArtist))]
    [NotifyPropertyChangedFor(nameof(ContextPlaylist))]
    public partial IRecentItem? ContextMedia { get; set; }

    public AlbumViewModel? ContextAlbum => ContextMedia switch
    {
        AlbumViewModel { HasSongs: true } album => album,
        RecentMediaItemViewModel mediaItem => mediaItem.Media.Album,
        _ => null
    };

    public ArtistViewModel? ContextArtist => ContextMedia switch
    {
        ArtistViewModel { HasSongs: true } artist => artist,
        AlbumViewModel album => album.RelatedSongs.FirstOrDefault()?.MainArtist,
        RecentMediaItemViewModel mediaItem => mediaItem.Media.MainArtist,
        _ => null
    };

    public PlaylistViewModel? ContextPlaylist => ContextMedia is PlaylistViewModel { HasItems: true } playlist
        ? playlist
        : null;

    private readonly RecentContext _recentContext;
    private readonly IRecentMediaCoordinator _recentMediaCoordinator;
    private readonly MediaViewModelFactory _mediaFactory;
    private readonly IInAppPickerService _inAppPickerService;
    private readonly GeneralSettingsContext _generalSettings;
    private readonly IQueueService _queueService;
    private readonly PlaylistsContext _playlistsContext;
    private readonly INavigationService _navigationService;
    private readonly IRemovableStorageService _removableStorageService;
    private readonly INetworkSourceService _networkSourceService;
    private readonly IPlaybackProgressTracker _playbackProgressTracker;
    private readonly IPlatformInfoService _platformInfo;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly SemaphoreSlim _networkRefreshLock = new(1, 1);
    private readonly SemaphoreSlim _drivesRefreshLock = new(1, 1);
    private readonly WeakPlaylistsCollectionRelay _playlistsRelay;
    private readonly WeakDrivesChangedRelay _drivesRelay;
    private int _networkRefreshQueued;
    private int _drivesRefreshQueued;

    public HomePageViewModel(
        RecentContext recentContext,
        IRecentMediaCoordinator recentMediaCoordinator,
        SelectionViewModel selection,
        MediaViewModelFactory mediaFactory,
        IInAppPickerService inAppPickerService,
        GeneralSettingsContext generalSettings,
        IQueueService queueService,
        PlaylistsContext playlistsContext,
        INavigationService navigationService,
        IRemovableStorageService removableStorageService,
        INetworkSourceService networkSourceService,
        IPlaybackProgressTracker playbackProgressTracker,
        IPlatformInfoService platformInfo,
        IMessenger? messenger = null)
        : base(messenger ?? WeakReferenceMessenger.Default)
    {
        Selection = selection;
        _recentContext = recentContext;
        _recentMediaCoordinator = recentMediaCoordinator;
        _mediaFactory = mediaFactory;
        _inAppPickerService = inAppPickerService;
        _generalSettings = generalSettings;
        _queueService = queueService;
        _playlistsContext = playlistsContext;
        _navigationService = navigationService;
        _removableStorageService = removableStorageService;
        _networkSourceService = networkSourceService;
        _playbackProgressTracker = playbackProgressTracker;
        _platformInfo = platformInfo;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        IsTenFootEnabled = _generalSettings.UseTenFootUi;
        ShowRecentSetting = _generalSettings.ShowRecent;

        Selection.SetItemsSource(Recent);
        Selection.PropertyChanged += Selection_OnPropertyChanged;
        Recent.CollectionChanged += Recent_OnCollectionChanged;
        RemovableDrives.CollectionChanged += RemovableDrives_OnCollectionChanged;
        PinnedNetworkSources.CollectionChanged += PinnedNetworkSources_OnCollectionChanged;
        _playlistsRelay = new WeakPlaylistsCollectionRelay(this, _playlistsContext.Playlists);
        _drivesRelay = new WeakDrivesChangedRelay(this, _removableStorageService);
        AttachSingletonRelays();

        if (ShowRecentSetting)
        {
            Recent.SyncItems(_recentContext.Recent);
            HydrateResumePositions();
        }

        Messenger.Register<PropertyChangedMessage<IReadOnlyList<IRecentItem>>>(this);
        Messenger.Register<TenFootModeChangedMessage>(this);
        Messenger.Register<SettingChangedMessage<GeneralSettingsContext, bool>>(this);
        Messenger.Register<NetworkSourcesChangedMessage>(this);
    }

    public void Receive(PropertyChangedMessage<IReadOnlyList<IRecentItem>> message)
    {
        if (ReferenceEquals(message.Sender, _recentContext) && _generalSettings.ShowRecent)
        {
            _dispatcherQueue.TryExecuteOrEnqueue(() =>
            {
                Recent.SyncItems(message.NewValue);
                HydrateResumePositions();
            });
        }
    }

    public void Receive(TenFootModeChangedMessage message)
    {
        _dispatcherQueue.TryExecuteOrEnqueue(() => IsTenFootEnabled = message.IsTenFootEnabled);
    }

    public void Receive(SettingChangedMessage<GeneralSettingsContext, bool> message)
    {
        if (ReferenceEquals(message.Context, _generalSettings) &&
            message.PropertyName == nameof(GeneralSettingsContext.ShowRecent))
        {
            _dispatcherQueue.TryExecuteOrEnqueue(() => ApplyShowRecentSetting(message.NewValue));
        }
    }

    public void Receive(NetworkSourcesChangedMessage message)
    {
        QueueNetworkSourcesRefresh();
    }

    public async void OnLoaded()
    {
        try
        {
            AttachSingletonRelays();
            _removableStorageService.StartWatching();
            IsTenFootEnabled = _generalSettings.UseTenFootUi;
            ShowRecentSetting = _generalSettings.ShowRecent;

            if (ShowRecentSetting)
            {
                Recent.SyncItems(_recentContext.Recent);
                await _recentMediaCoordinator.LoadAsync();
                await _recentMediaCoordinator.LoadDetailsAsync();
                if (!_playbackProgressTracker.IsLoaded)
                {
                    await _playbackProgressTracker.LoadFromDiskAsync();
                }

                await RunOnDispatcherAsync(HydrateResumePositions);
            }
            else
            {
                Recent.Clear();
            }

            await Task.WhenAll(RefreshDrivesAsync(), RefreshNetworkSourcesAsync());
        }
        catch (Exception)
        {
            // Prevent unhandled async void exceptions during page lifecycle.
        }
    }

    public void OnUnloaded()
    {
        _playlistsRelay.Detach();
        _drivesRelay.Detach();
        _removableStorageService.StopWatching();
    }

    public async Task RefreshNetworkSourcesAsync()
    {
        await _networkRefreshLock.WaitAsync();
        try
        {
            IReadOnlyList<NetworkSource> pinned = await _networkSourceService.GetPinnedSourcesAsync();
            await RunOnDispatcherAsync(() => SyncCollection(PinnedNetworkSources, pinned));
        }
        finally
        {
            _networkRefreshLock.Release();
        }
    }

    public async Task<NetworkSource> AddNetworkSourceAsync(NetworkSourceInput input)
    {
        return await _networkSourceService.AddOrUpdateSourceAsync(input);
    }

    private void ApplyShowRecentSetting(bool showRecent)
    {
        ShowRecentSetting = showRecent;
        if (showRecent)
        {
            Recent.SyncItems(_recentContext.Recent);
            HydrateResumePositions();
        }
        else
        {
            Recent.Clear();
        }
    }

    private void HydrateResumePositions()
    {
        if (!_playbackProgressTracker.IsLoaded)
        {
            return;
        }

        foreach (IRecentItem item in Recent)
        {
            if (item is RecentMediaItemViewModel mediaItem)
            {
                string location = mediaItem.Media.Location;
                TimeSpan targetPosition = string.IsNullOrEmpty(location)
                    ? TimeSpan.Zero
                    : _playbackProgressTracker.GetPosition(location);
                if (mediaItem.ResumePosition == targetPosition && targetPosition > TimeSpan.Zero)
                {
                    mediaItem.RefreshResumeProgress();
                }
                else
                {
                    mediaItem.ResumePosition = targetPosition;
                }
            }
        }
    }

    private void AttachSingletonRelays()
    {
        _playlistsRelay.Attach();
        _drivesRelay.Attach();
    }

    private void QueueNetworkSourcesRefresh()
    {
        if (Interlocked.Exchange(ref _networkRefreshQueued, 1) == 0)
        {
            _ = RefreshNetworkSourcesSafeAsync();
        }
    }

    private async Task RefreshNetworkSourcesSafeAsync()
    {
        try
        {
            while (Interlocked.Exchange(ref _networkRefreshQueued, 0) == 1)
            {
                try
                {
                    await RefreshNetworkSourcesAsync();
                }
                catch (Exception)
                {
                    // Prevent unobserved task exceptions from background refresh triggers.
                }
            }
        }
        catch (Exception)
        {
            // Defensive outer guard against unexpected scheduling exceptions.
        }
    }

    private void QueueDrivesRefresh()
    {
        if (Interlocked.Exchange(ref _drivesRefreshQueued, 1) == 0)
        {
            _ = RefreshDrivesSafeAsync();
        }
    }

    private async Task RefreshDrivesSafeAsync()
    {
        try
        {
            while (Interlocked.Exchange(ref _drivesRefreshQueued, 0) == 1)
            {
                try
                {
                    await RefreshDrivesAsync();
                }
                catch (Exception)
                {
                    // Prevent unobserved task exceptions from background drive triggers.
                }
            }
        }
        catch (Exception)
        {
            // Defensive outer guard against unexpected scheduling exceptions.
        }
    }

    private Task RunOnDispatcherAsync(Action action)
    {
        if (_dispatcherQueue is null || _dispatcherQueue.HasThreadAccess)
        {
            action();
            return Task.CompletedTask;
        }

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_dispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    action();
                    tcs.TrySetResult();
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            }))
        {
            tcs.TrySetResult();
        }

        return tcs.Task;
    }

    private void NotifyPlaylistsChanged()
    {
        _dispatcherQueue.TryExecuteOrEnqueue(() => OnPropertyChanged(nameof(HasPlaylists)));
    }

    private void Recent_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ShowContinueWatching));
        OnPropertyChanged(nameof(ShowOnboardingHero));
        OnPropertyChanged(nameof(ShowDesktopWelcome));
    }

    private void RemovableDrives_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ShowUsbEmptyCard));
        OnPropertyChanged(nameof(ShowUsbPermissionGuidance));
    }

    private void PinnedNetworkSources_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasPinnedNetworkSources));
    }

    private void Selection_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SelectionViewModel.IsAllSelected))
        {
            PlaySelectedCommand.NotifyCanExecuteChanged();
            PlaySelectedNextCommand.NotifyCanExecuteChanged();
            AddSelectedToQueueCommand.NotifyCanExecuteChanged();
            RemoveSelectedCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand]
    private async Task RefreshDrivesAsync()
    {
        await _drivesRefreshLock.WaitAsync();
        try
        {
            IReadOnlyList<RemovableDriveInfo> drives = await _removableStorageService.GetDrivesAsync();
            await RunOnDispatcherAsync(() => SyncCollection(RemovableDrives, drives));
        }
        finally
        {
            _drivesRefreshLock.Release();
        }
    }

    [RelayCommand]
    private void OpenDrive(RemovableDriveInfo? drive)
    {
        if (drive?.Folder is null)
        {
            return;
        }

        _navigationService.Navigate(
            typeof(FolderViewPageViewModel),
            new NavigationMetadata(typeof(HomePageViewModel), new[] { drive.Folder }));
    }

    [RelayCommand]
    private void OpenNetworkSource(NetworkSource? source)
    {
        if (source is null)
        {
            _navigationService.Navigate(typeof(NetworkPageViewModel));
            return;
        }

        _navigationService.Navigate(
            typeof(NetworkPageViewModel),
            new NavigationMetadata(typeof(NetworkPageViewModel), source));
    }

    [RelayCommand]
    private void OpenNetworkHub()
    {
        _navigationService.Navigate(typeof(NetworkPageViewModel));
    }

    [RelayCommand]
    private void OpenShortcut(HomeShortcutTarget target)
    {
        Type? targetVm = target switch
        {
            HomeShortcutTarget.Videos => typeof(VideosPageViewModel),
            HomeShortcutTarget.Music => typeof(MusicPageViewModel),
            HomeShortcutTarget.Network => typeof(NetworkPageViewModel),
            HomeShortcutTarget.Playlists => typeof(PlaylistsPageViewModel),
            _ => null
        };

        if (targetVm is not null)
        {
            _navigationService.Navigate(targetVm);
        }
    }

    [RelayCommand]
    private void ExecuteOnboardingAction(HomeOnboardingActionKind action)
    {
        switch (action)
        {
            case HomeOnboardingActionKind.BrowseUsbMedia:
                RemovableDriveInfo? drive =
                    RemovableDrives.FirstOrDefault(d => d.Folder is not null && d.IsAccessible)
                    ?? RemovableDrives.FirstOrDefault(d => d.Folder is not null);
                if (drive is not null)
                {
                    OpenDrive(drive);
                }
                else
                {
                    _navigationService.Navigate(typeof(VideosPageViewModel));
                }
                break;

            case HomeOnboardingActionKind.NetworkSources:
                _navigationService.Navigate(typeof(NetworkPageViewModel));
                break;

            case HomeOnboardingActionKind.OpenUrl:
                break;
        }
    }

    [RelayCommand]
    private void OpenUrl(Uri? url)
    {
        if (url == null) return;
        Messenger.Send(new PlayMediaMessage(_mediaFactory.Create(url)));
    }

    [RelayCommand(CanExecute = nameof(CanPlayItem))]
    private async Task PlayAsync(IRecentItem? item)
    {
        if (!CanPlayItem(item)) return;

        switch (item)
        {
            case RecentMediaItemViewModel mediaItem:
                if (mediaItem.IsMediaActive)
                {
                    Messenger.Send(new TogglePlayPauseMessage(false));
                }
                else
                {
                    Messenger.Send(new PlayMediaMessage(mediaItem.Media, false));
                }
                break;

            case AlbumViewModel album:
                album.PlayAlbumCommand.Execute(null);
                break;

            case ArtistViewModel artist:
                artist.PlayArtistCommand.Execute(null);
                break;

            case PlaylistViewModel playlist:
                playlist.PlayCommand.Execute(null);
                break;

            case MediaCollectionViewModel collection:
                await collection.PlayAsync();
                break;
        }
    }

    [RelayCommand(CanExecute = nameof(CanPlayItem))]
    private async Task PlayNextAsync(IRecentItem? item)
    {
        if (item is null) return;
        var items = await ResolveQueueItemsAsync(item);
        if (items.Count > 0)
        {
            Messenger.SendPlayNext(items);
        }
    }

    [RelayCommand(CanExecute = nameof(CanPlayItem))]
    private async Task AddToQueueAsync(IRecentItem? item)
    {
        if (item is null) return;
        var items = await ResolveQueueItemsAsync(item);
        if (items.Count > 0)
        {
            Messenger.SendAddToQueue(items);
        }
    }

    [RelayCommand]
    private async Task RemoveAsync(IRecentItem? item)
    {
        if (item is null) return;
        await _recentMediaCoordinator.RemoveAsync(item);
    }

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        try
        {
            InAppPickerResult? result = await _inAppPickerService.PickFolderAsync();
            if (result is null) return;

            if (result.Folder is { } folder)
            {
                await Messenger.PlayFilesAsync(new IStorageItem[] { folder }, _queueService, _generalSettings.EnqueueAllFilesInFolder);
                return;
            }

            if (result.NetworkEntries.Count > 0)
            {
                var items = new List<MediaViewModel>(result.NetworkEntries.Count);
                foreach (BrowseEntry entry in result.NetworkEntries)
                {
                    if (!entry.IsPlayable)
                    {
                        continue;
                    }

                    if (entry.File is not null)
                    {
                        items.Add(_mediaFactory.GetOrCreate(entry.File));
                    }
                    else if (entry.Uri is not null)
                    {
                        MediaViewModel vm = _mediaFactory.GetOrCreate(entry.Uri);
                        if (!string.IsNullOrWhiteSpace(entry.Name))
                        {
                            vm.Name = entry.Name;
                        }

                        items.Add(vm);
                    }
                }

                if (items.Count > 0)
                {
                    QueueOrigin? origin = result.NetworkFolder is { } nf
                        ? QueueOrigin.ForMediaCollection(nf.Title, nf.Uri?.OriginalString ?? string.Empty)
                        : null;
                    Messenger.Send(new SetQueueMessage(new QueueSession(0, items, origin: origin), shouldPlay: true));
                }
            }
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.FileOpenFailed, message: e.Message));
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task PlaySelectedAsync()
    {
        var selected = Selection.GetSelectedItems<IRecentItem>();
        Selection.DisableSelectionMode();

        if (selected.Count == 1)
        {
            await PlayAsync(selected[0]);
        }
        else if (selected.Count > 1)
        {
            var items = await ResolveSelectedQueueItemsAsync(selected);
            if (items.Length > 0)
            {
                Messenger.Send(new SetQueueMessage(new QueueSession(0, items), shouldPlay: true));
            }
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task PlaySelectedNextAsync()
    {
        var selected = Selection.GetSelectedItems<IRecentItem>();
        Selection.DisableSelectionMode();

        var items = await ResolveSelectedQueueItemsAsync(selected);
        if (items.Length > 0)
        {
            Messenger.SendPlayNext(items);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task AddSelectedToQueueAsync()
    {
        var selected = Selection.GetSelectedItems<IRecentItem>();
        Selection.DisableSelectionMode();

        var items = await ResolveSelectedQueueItemsAsync(selected);
        if (items.Length > 0)
        {
            Messenger.SendAddToQueue(items);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task RemoveSelectedAsync()
    {
        var copy = Selection.GetSelectedItems<IRecentItem>().ToArray();
        foreach (var item in copy)
        {
            await _recentMediaCoordinator.RemoveAsync(item);
        }

        Selection.DisableSelectionMode();
    }

    private static void SyncCollection<T>(ObservableCollection<T> target, IReadOnlyList<T> source)
    {
        for (int i = 0; i < source.Count; i++)
        {
            T item = source[i];
            if (i < target.Count)
            {
                if (!EqualityComparer<T>.Default.Equals(target[i], item))
                {
                    target[i] = item;
                }
            }
            else
            {
                target.Add(item);
            }
        }

        for (int i = target.Count - 1; i >= source.Count; i--)
        {
            target.RemoveAt(i);
        }
    }

    private static async Task<QueueItemViewModel[]> ResolveSelectedQueueItemsAsync(IReadOnlyList<IRecentItem> selected)
    {
        var resolvedLists = await Task.WhenAll(selected.Select(ResolveQueueItemsAsync));
        return resolvedLists.SelectMany(list => list).ToArray();
    }

    private static async Task<IReadOnlyList<QueueItemViewModel>> ResolveQueueItemsAsync(IRecentItem item)
    {
        switch (item)
        {
            case RecentMediaItemViewModel mediaItem:
                return new[] { new QueueItemViewModel(mediaItem.Media) };
            case AlbumViewModel album:
            {
                QueueOrigin origin = QueueOrigin.ForAlbum(album);
                return album.OrderedSongs.Select(song => new QueueItemViewModel(song, origin)).ToArray();
            }
            case ArtistViewModel artist:
            {
                QueueOrigin origin = QueueOrigin.ForArtist(artist);
                return artist.OrderedSongs.Select(song => new QueueItemViewModel(song, origin)).ToArray();
            }
            case PlaylistViewModel playlist:
            {
                QueueOrigin origin = QueueOrigin.ForPlaylist(playlist);
                return playlist.Items.Select(entry => new QueueItemViewModel(entry.Media, origin)).ToArray();
            }
            case MediaCollectionViewModel collection:
            {
                QueueOrigin origin = QueueOrigin.ForMediaCollection(collection.Name, collection.SourcePath, collection.Token);
                var playable = await collection.GetPlayableItemsAsync();
                return playable.Select(media => new QueueItemViewModel(media, origin)).ToArray();
            }
            default:
                return Array.Empty<QueueItemViewModel>();
        }
    }

    private static bool CanPlayItem(IRecentItem? item) => item switch
    {
        AlbumViewModel album => album.HasSongs,
        ArtistViewModel artist => artist.HasSongs,
        PlaylistViewModel playlist => playlist.HasItems,
        not null => true,
        _ => false
    };

    private bool HasSelection() => Selection.SelectedRanges.Count > 0;

    private sealed class WeakPlaylistsCollectionRelay
    {
        private readonly WeakReference<HomePageViewModel> _target;
        private readonly INotifyCollectionChanged _source;
        private readonly object _gate = new();
        private bool _isAttached;

        public WeakPlaylistsCollectionRelay(HomePageViewModel target, INotifyCollectionChanged source)
        {
            _target = new WeakReference<HomePageViewModel>(target);
            _source = source;
        }

        public void Attach()
        {
            lock (_gate)
            {
                if (_isAttached)
                {
                    return;
                }

                _source.CollectionChanged += OnCollectionChanged;
                _isAttached = true;
            }
        }

        public void Detach()
        {
            lock (_gate)
            {
                if (!_isAttached)
                {
                    return;
                }

                _source.CollectionChanged -= OnCollectionChanged;
                _isAttached = false;
            }
        }

        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (!_target.TryGetTarget(out HomePageViewModel? vm))
            {
                Detach();
                return;
            }

            vm.NotifyPlaylistsChanged();
        }
    }

    private sealed class WeakDrivesChangedRelay
    {
        private readonly WeakReference<HomePageViewModel> _target;
        private readonly IRemovableStorageService _source;
        private readonly object _gate = new();
        private bool _isAttached;

        public WeakDrivesChangedRelay(HomePageViewModel target, IRemovableStorageService source)
        {
            _target = new WeakReference<HomePageViewModel>(target);
            _source = source;
        }

        public void Attach()
        {
            lock (_gate)
            {
                if (_isAttached)
                {
                    return;
                }

                _source.DrivesChanged += OnDrivesChanged;
                _isAttached = true;
            }
        }

        public void Detach()
        {
            lock (_gate)
            {
                if (!_isAttached)
                {
                    return;
                }

                _source.DrivesChanged -= OnDrivesChanged;
                _isAttached = false;
            }
        }

        private void OnDrivesChanged(object? sender, EventArgs e)
        {
            if (!_target.TryGetTarget(out HomePageViewModel? vm))
            {
                Detach();
                return;
            }

            vm.QueueDrivesRefresh();
        }
    }
}
