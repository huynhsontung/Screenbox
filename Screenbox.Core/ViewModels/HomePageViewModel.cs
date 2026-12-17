using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using CommunityToolkit.WinUI;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI.Xaml.Media.Imaging;

namespace Screenbox.Core.ViewModels;

public sealed partial class HomePageViewModel : ObservableRecipient,
    IRecipient<PropertyChangedMessage<IReadOnlyList<IRecentItem>>>,
    IRecipient<PropertyChangedMessage<VideosLibrary>>,
    IRecipient<PropertyChangedMessage<MusicLibrary>>,
    IRecipient<PropertyChangedMessage<bool>>,
    IRecipient<QueueCurrentItemChangedMessage>
{
    /// <summary>Twice the hero's height, so the poster stays sharp at 200% display scaling.</summary>
    private const int HeroPosterDecodeHeight = 904;

    /// <summary>Plenty to average the wash's colours from, and quick to decode.</summary>
    private const int HeroWashSourceSize = 256;

    /// <summary>A library is never this deep. This only stops a walk up the folders from running on forever.</summary>
    private const int MaxFolderDepth = 32;

    public ObservableCollection<IRecentItem> Recent { get; } = [];

    public ObservableCollection<MediaViewModel> ContinueWatching => _watchStateContext.ContinueWatching;

    public SelectionViewModel Selection { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ContextAlbum))]
    [NotifyPropertyChangedFor(nameof(ContextArtist))]
    [NotifyPropertyChangedFor(nameof(ContextPlaylist))]
    public partial IRecentItem? ContextMedia { get; set; }

    /// <summary>Gets the Continue watching item a context menu was opened on.</summary>
    [ObservableProperty]
    public partial MediaViewModel? ContinueWatchingContextMedia { get; set; }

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

    /// <summary>Gets what the hero shows, or null when there is nothing to show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHero))]
    public partial HomeHeroViewModel? Hero { get; set; }

    /// <summary>Gets a value indicating whether there is anything for the hero to show.</summary>
    public bool HasHero => Hero is not null;

    /// <summary>Gets the number of items on the Continue watching shelf.</summary>
    [ObservableProperty]
    public partial int ContinueWatchingCount { get; set; }

    /// <summary>Gets whether the hero may still arrive, so the page keeps its space and the shelves never jump.</summary>
    [ObservableProperty]
    public partial bool IsHeroPending { get; set; }

    /// <summary>Gets whether the shelves have not been read yet and there is nothing to show from before.</summary>
    [ObservableProperty]
    public partial bool IsLoadingShelves { get; set; }

    /// <summary>Gets whether both shelves have been read and there is nothing on them.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    /// <summary>Gets whether anything has been found in the Videos or Music library.</summary>
    [ObservableProperty]
    public partial bool HasLibraryItems { get; set; }

    /// <summary>Gets whether both libraries have been read and hold nothing, so the page offers to add a folder.</summary>
    [ObservableProperty]
    public partial bool IsLibraryEmpty { get; set; }

    private readonly RecentContext _recentContext;
    private readonly IRecentMediaCoordinator _recentMediaCoordinator;
    private readonly MediaViewModelFactory _mediaFactory;
    private readonly IFilesService _filesService;
    private readonly GeneralSettingsContext _generalSettings;
    private readonly IQueueService _queueService;
    private readonly WatchStateContext _watchStateContext;
    private readonly LibraryContext _libraryContext;
    private readonly INavigationService _navigationService;
    private readonly IArtworkService _artworkService;
    private readonly IDatabaseService _databaseService;
    private readonly ISourceMetadataService _sourceMetadataService;
    private readonly IMediaThumbnailService _thumbnailService;
    private readonly ILogger<HomePageViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _changeDebounceTimer;
    private readonly DispatcherQueueTimer _shelvesDebounceTimer;
    private bool _isContentLoaded;
    private int _heroGeneration;

    public HomePageViewModel(
        RecentContext recentContext,
        IRecentMediaCoordinator recentMediaCoordinator,
        SelectionViewModel selection,
        MediaViewModelFactory mediaFactory,
        IFilesService filesService,
        GeneralSettingsContext generalSettings,
        IQueueService queueService,
        WatchStateContext watchStateContext,
        LibraryContext libraryContext,
        INavigationService navigationService,
        IArtworkService artworkService,
        IDatabaseService databaseService,
        ISourceMetadataService sourceMetadataService,
        IMediaThumbnailService thumbnailService,
        ILogger<HomePageViewModel> logger,
        IMessenger? messenger = null)
        : base(messenger ?? WeakReferenceMessenger.Default)
    {
        Selection = selection;
        _recentContext = recentContext;
        _recentMediaCoordinator = recentMediaCoordinator;
        _mediaFactory = mediaFactory;
        _filesService = filesService;
        _generalSettings = generalSettings;
        _queueService = queueService;
        _watchStateContext = watchStateContext;
        _libraryContext = libraryContext;
        _navigationService = navigationService;
        _artworkService = artworkService;
        _databaseService = databaseService;
        _sourceMetadataService = sourceMetadataService;
        _thumbnailService = thumbnailService;
        _logger = logger;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _changeDebounceTimer = _dispatcherQueue.CreateTimer();
        _shelvesDebounceTimer = _dispatcherQueue.CreateTimer();

        Selection.SetItemsSource(Recent);
        Selection.PropertyChanged += Selection_OnPropertyChanged;
        if (_generalSettings.ShowRecent)
        {
            Recent.SyncItems(_recentContext.Recent);
        }

        Messenger.Register<PropertyChangedMessage<IReadOnlyList<IRecentItem>>>(this);
        Messenger.Register<PropertyChangedMessage<VideosLibrary>>(this);
        Messenger.Register<PropertyChangedMessage<MusicLibrary>>(this);
        Messenger.Register<PropertyChangedMessage<bool>>(this);
        Messenger.Register<QueueCurrentItemChangedMessage>(this);
    }

    public void Receive(PropertyChangedMessage<IReadOnlyList<IRecentItem>> message)
    {
        if (ReferenceEquals(message.Sender, _recentContext) && _generalSettings.ShowRecent)
        {
            _dispatcherQueue.TryExecuteOrEnqueue(() => Recent.SyncItems(message.NewValue));
        }
    }

    public void Receive(PropertyChangedMessage<VideosLibrary> message) => _dispatcherQueue.TryEnqueue(UpdateLibraryState);

    public void Receive(PropertyChangedMessage<MusicLibrary> message) => _dispatcherQueue.TryEnqueue(UpdateLibraryState);

    public void Receive(PropertyChangedMessage<bool> message)
    {
        // A scan that finds nothing ends without a new library to announce.
        if (ReferenceEquals(message.Sender, _libraryContext)) _dispatcherQueue.TryEnqueue(UpdateLibraryState);
    }

    public void Receive(QueueCurrentItemChangedMessage message)
    {
        _changeDebounceTimer.Debounce(DebouncedAction, TimeSpan.FromMilliseconds(100));

        async void DebouncedAction()
        {
            // Runs detached from any awaiter: RefreshContinueWatchingAsync catches its own failures.
            await RefreshContinueWatchingAsync();
        }
    }

    public async void OnLoaded()
    {
        // async void: an exception escaping here ends the process with no crash record. The home page must still open.
        try
        {
            // These lists outlive the page, so this subscription has to end with it. See OnUnloaded.
            Recent.CollectionChanged += Shelves_OnCollectionChanged;
            ContinueWatching.CollectionChanged += Shelves_OnCollectionChanged;

            // On a return visit the lists are already filled, so the hero need not wait for them to be checked again.
            IsHeroPending = true;
            UpdateLibraryState();
            UpdatePageState();
            Task heroTask = RefreshHeroAsync();
            try
            {
                await UpdateContentAsync();
            }
            finally
            {
                // Even a failed read has to end the wait, or an empty page would show nothing at all.
                _isContentLoaded = true;
                UpdatePageState();
            }

            await heroTask;
            await RefreshHeroAsync();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to load home page content.");
        }
        finally
        {
            IsHeroPending = false;
        }
    }

    /// <summary>Stops following the shared lists once the page has gone.</summary>
    public void OnUnloaded()
    {
        Recent.CollectionChanged -= Shelves_OnCollectionChanged;
        ContinueWatching.CollectionChanged -= Shelves_OnCollectionChanged;
        _shelvesDebounceTimer.Stop();
    }

    private async Task UpdateContentAsync()
    {
        Task recentTask;
        if (_generalSettings.ShowRecent)
        {
            Recent.SyncItems(_recentContext.Recent);
            recentTask = LoadRecentAsync();
        }
        else
        {
            Recent.Clear();
            recentTask = Task.CompletedTask;
        }

        await Task.WhenAll(recentTask, RefreshContinueWatchingAsync());
    }

    private async Task LoadRecentAsync()
    {
        await _recentMediaCoordinator.LoadAsync();

        // The new list may have arrived off this thread and still be queued; the page's state needs it now.
        Recent.SyncItems(_recentContext.Recent);
        await _recentMediaCoordinator.LoadDetailsAsync();
    }

    private async Task RefreshContinueWatchingAsync()
    {
        try
        {
            await _watchStateContext.RefreshAsync();

            // The shelf says how long each item has left, which needs its duration.
            await Task.WhenAll(ContinueWatching.Where(media => !media.DetailsLoaded).Select(SafeLoadDetailsAsync));
        }
        catch (Exception e)
        {
            // OnLoaded (the ultimate caller here) is async void: nothing may escape from this
            // path or the app terminates with no crash log and no Application Error event.
            _logger.LogError(e, "Failed to refresh continue watching list.");
        }
    }

    private void Shelves_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // A refresh arrives as a run of single changes, and the hero only needs to look once they have settled.
        _shelvesDebounceTimer.Debounce(OnShelvesSettled, TimeSpan.FromMilliseconds(100));

        async void OnShelvesSettled()
        {
            // Runs detached from any awaiter: an exception escaping here would end the process with no crash log.
            try
            {
                UpdatePageState();
                await RefreshHeroAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to refresh the home page hero.");
            }
        }
    }

    private void UpdatePageState()
    {
        ContinueWatchingCount = ContinueWatching.Count;

        // Not before the first load has finished: an empty list until then only means it has not been read yet.
        bool hasItems = Recent.Count > 0 || ContinueWatching.Count > 0;
        IsEmpty = _isContentLoaded && !hasItems;
        IsLoadingShelves = !_isContentLoaded && !hasItems;
    }

    private void UpdateLibraryState()
    {
        HasLibraryItems = _libraryContext.Videos.Videos.Count > 0 || _libraryContext.Music.Songs.Count > 0;
        IsLibraryEmpty = !HasLibraryItems && _libraryContext.VideosStorageLibrary is not null
            && !_libraryContext.IsLoadingVideos && !_libraryContext.IsLoadingMusic;
    }

    [RelayCommand]
    private void BrowseVideos() => _navigationService.Navigate(typeof(VideosPageViewModel));

    /// <summary>Asks for a folder to add to the Videos library.</summary>
    [RelayCommand]
    private async Task AddFolderAsync()
    {
        if (_libraryContext.VideosStorageLibrary is not { } library) return;
        try
        {
            await library.RequestAddFolderAsync();
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.FolderAddFailed, message: e.Message));
        }
    }

    /// <summary>
    /// Works out what the hero should show and, if that has changed, builds it. Reading the folders and artwork takes
    /// a moment, so the generation check keeps a slow answer from replacing a newer one.
    /// </summary>
    private async Task RefreshHeroAsync()
    {
        int generation = ++_heroGeneration;
        MediaViewModel[] recentMedia = Recent.OfType<RecentMediaItemViewModel>().Select(item => item.Media).ToArray();
        if (HomeHeroChooser.Choose<MediaViewModel>(ContinueWatching, recentMedia) is not { } choice)
        {
            Hero = null;
            IsHeroPending = !_isContentLoaded;
            return;
        }

        if (Hero is { } current && ReferenceEquals(current.Media, choice.Item) && current.IsInProgress == choice.IsInProgress)
        {
            return;
        }

        HomeHeroViewModel hero = await CreateHeroAsync(choice.Item, choice.IsInProgress);
        if (generation == _heroGeneration)
        {
            Hero = hero;
            IsHeroPending = false;
        }
    }

    /// <summary>
    /// Builds the hero for one item. Nothing here may stop the hero appearing: each thing that cannot be read leaves
    /// only its own part out, and the worst case is the file's name on a plain background.
    /// </summary>
    [DynamicWindowsRuntimeCast(typeof(StorageFile))]
    private async Task<HomeHeroViewModel> CreateHeroAsync(MediaViewModel media, bool isInProgress)
    {
        // The time left needs the duration, and nothing else guarantees it has been read for this item.
        if (!media.DetailsLoaded)
        {
            await SafeLoadDetailsAsync(media);
        }

        StorageFile? file = media.Source is IFileMediaSource fileSource ? await _filesService.ResolveFileAsync(fileSource) : null;
        string fileName = file?.Name ?? media.Name;

        // Music has no series or episodes: a track named "Artist - 03" is not episode 3 of anything.
        bool isVideo = media.MediaType != MediaPlaybackType.Music;
        FolderChain chain = file is not null && isVideo ? await GetFolderChainAsync(file) : FolderChain.Empty;
        StorageFolder? parent = chain.FromParentUp.Count > 0 ? chain.FromParentUp[0] : null;
        EpisodeInfo episode = isVideo ? EpisodeInfoParser.Parse(fileName, parent?.Name) : default;

        StorageFolder? series = parent;
        if (HomeHeroChooser.IsSeasonOrSpecialsFolder(parent?.Name))
        {
            series = chain.FromParentUp.Count > 1 ? chain.FromParentUp[1] : null;
        }

        FolderMetadataDto? seriesMetadata = series is not null ? await TryLoadFolderMetadataAsync(series) : null;
        string title = HomeHeroChooser.ChooseTitle(seriesMetadata?.CustomTitle, series?.DisplayName, episode, media.Name, fileName);

        HomeHeroViewModel hero = new(
            media,
            isInProgress,
            title,
            HomeHeroChooser.FormatEpisodeFigure(episode),
            episode.Title ?? string.Empty,
            CreateFolderNavigation(chain));

        // A season's own poster, then its series' poster: the same order the season page uses.
        string? posterFile = parent is not null
            ? await GetKeyArtAsync(parent, ReferenceEquals(parent, series) ? seriesMetadata : null)
            : null;
        if (posterFile is null && series is not null && !ReferenceEquals(series, parent))
        {
            posterFile = await GetKeyArtAsync(series, seriesMetadata);
        }

        if (posterFile is not null)
        {
            Uri posterUri = new($"ms-appdata:///local/{ArtworkService.ArtworkFolderName}/{posterFile}");
            hero.SetPoster(posterUri, HeroPosterDecodeHeight);
            hero.Wash = await TryCreateWashAsync(
                async () => await (await StorageFile.GetFileFromApplicationUriAsync(posterUri)).OpenReadAsync(), media);
        }
        else
        {
            hero.Wash = await TryCreateWashAsync(() => _thumbnailService.GetThumbnailStreamAsync(media.Source), media);
        }

        return hero;
    }

    /// <summary>
    /// Walks up from a file to the library folder it sits in. Every step can fail: a file opened from outside the
    /// library often has a parent the app is not allowed to see, and that only means the walk stops there.
    /// </summary>
    private async Task<FolderChain> GetFolderChainAsync(StorageFile file)
    {
        HashSet<string> libraryRoots = await GetVideoLibraryRootsAsync();
        List<StorageFolder> folders = [];
        try
        {
            StorageFolder? current = await file.GetParentAsync();
            while (current is not null && folders.Count < MaxFolderDepth)
            {
                if (libraryRoots.Contains(current.Path))
                {
                    return new FolderChain(folders, true);
                }

                folders.Add(current);
                current = await current.GetParentAsync();
            }
        }
        catch (Exception e)
        {
            _logger.LogInformation(e, "Stopped looking for the folders above '{Path}'.", file.Path);
        }

        return new FolderChain(folders, false);
    }

    /// <summary>
    /// Reads where the videos library's folders are. The hero can be built before the app's own library start-up has
    /// finished, so it asks the system for them itself when the shared handle is not there yet.
    /// </summary>
    private async Task<HashSet<string>> GetVideoLibraryRootsAsync()
    {
        HashSet<string> roots = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            StorageLibrary library = _libraryContext.VideosStorageLibrary
                ?? await StorageLibrary.GetLibraryAsync(KnownLibraryId.Videos);
            foreach (StorageFolder root in library.Folders)
            {
                roots.Add(root.Path);
            }
        }
        catch (Exception e)
        {
            _logger.LogInformation(e, "Could not read the videos library's folders.");
        }

        return roots;
    }

    /// <summary>
    /// Builds what All episodes navigates with, the same way clicking through the Videos page would: the library
    /// itself, then each folder down to the file's own, so the breadcrumbs lead back up. A file outside the library
    /// opens its own folder alone.
    /// </summary>
    private object? CreateFolderNavigation(FolderChain chain)
    {
        if (chain.FromParentUp.Count == 0) return null;

        if (chain.IsInLibrary)
        {
            try
            {
                StorageFolder libraryRoot = SystemInformation.IsXbox ? KnownFolders.RemovableDevices : KnownFolders.VideosLibrary;
                StorageFolder[] crumbs = [libraryRoot, .. Enumerable.Reverse(chain.FromParentUp)];
                return new NavigationMetadata(typeof(VideosPageViewModel), crumbs);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to resolve the videos library for the hero's folder.");
            }
        }

        return new StorageFolder[] { chain.FromParentUp[0] };
    }

    private async Task<FolderMetadataDto?> TryLoadFolderMetadataAsync(StorageFolder folder)
    {
        try
        {
            return await _databaseService.LoadFolderMetadataAsync(folder.Path);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to read the stored details of '{Path}'.", folder.Path);
            return null;
        }
    }

    /// <summary>Finds a folder's poster, reading its metadata first unless the caller already has it.</summary>
    private async Task<string?> GetKeyArtAsync(StorageFolder folder, FolderMetadataDto? metadata)
    {
        metadata ??= await TryLoadFolderMetadataAsync(folder);
        return await _artworkService.GetKeyArtFileNameAsync(folder, metadata);
    }

    /// <summary>
    /// Builds the hero's wash the way the folder cards build theirs: the image averaged down, blurred, darkened and
    /// scaled up in stages. Stretching a tiny decode across the hero instead showed its pixels as blocks.
    /// </summary>
    private async Task<BitmapImage?> TryCreateWashAsync(Func<Task<IRandomAccessStream?>> openSource, MediaViewModel media)
    {
        try
        {
            using IRandomAccessStream? source = await openSource();
            if (source is null) return null;

            BitmapDecoder decoder = await BitmapDecoder.CreateAsync(source);
            (int width, int height) = ArtworkCard.FitInside(
                (int)decoder.PixelWidth, (int)decoder.PixelHeight, HeroWashSourceSize, HeroWashSourceSize);
            BitmapTransform transform = new()
            {
                ScaledWidth = (uint)width,
                ScaledHeight = (uint)height,
                InterpolationMode = BitmapInterpolationMode.Fant
            };

            // Orientation is ignored: the wash keeps only the colours, which a turned image shares.
            PixelDataProvider pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.ColorManageToSRgb);
            byte[] image = pixels.DetachPixelData();
            byte[] wash = await Task.Run(() => ArtworkCard.BuildWash(
                ArtworkCard.SampleWash(image, width, height), ArtworkCard.WashSampleWidth, ArtworkCard.WashSampleHeight));

            using InMemoryRandomAccessStream output = new();
            BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.BmpEncoderId, output);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                ArtworkCard.Width, ArtworkCard.Height, 96, 96, wash);
            await encoder.FlushAsync();
            output.Seek(0);

            BitmapImage result = new();
            await result.SetSourceAsync(output);
            return result;
        }
        catch (Exception e)
        {
            _logger.LogInformation(e, "Could not build the hero's wash for '{Path}'.", media.Location);
            return null;
        }
    }

    /// <summary>
    /// Opens the hero item's folder. The hero's Resume and Play use <see cref="PlayCommand"/>, like the tiles do.
    /// </summary>
    [RelayCommand]
    private void OpenHeroFolder()
    {
        if (Hero?.FolderNavigation is { } parameter)
        {
            _navigationService.Navigate(typeof(FolderViewPageViewModel), parameter);
        }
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
                    QueueFolderAndPlay(mediaItem.Media, resume: false);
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

    /// <summary>Empties the Recent list. Files, watch progress and Continue watching are not touched.</summary>
    [RelayCommand]
    private async Task ClearRecentAsync()
    {
        await _recentMediaCoordinator.ClearAsync();
    }

    /// <summary>The hero's Resume: like <see cref="PlayMedia"/>, but it starts at the saved position.</summary>
    [RelayCommand]
    private void Resume(MediaViewModel media) => StartPlayback(media, resume: true);

    /// <summary>Plays a Continue watching item.</summary>
    [RelayCommand]
    private void PlayMedia(MediaViewModel media) => StartPlayback(media, resume: false);

    private void StartPlayback(MediaViewModel media, bool resume)
    {
        if (media.IsMediaActive)
        {
            Messenger.Send(new TogglePlayPauseMessage(false));
            return;
        }

        QueueFolderAndPlay(media, resume);
    }

    /// <summary>
    /// Plays an item queued with the rest of its folder, as the season page does, so Next moves on to the following
    /// episode. An item the library does not hold plays on its own.
    /// </summary>
    private void QueueFolderAndPlay(MediaViewModel media, bool resume)
    {
        List<MediaViewModel> queue = FolderQueue.Build(_libraryContext.Videos.Videos, v => v.Location, media.Location);
        MediaViewModel start = queue.Find(v => string.Equals(v.Location, media.Location, StringComparison.OrdinalIgnoreCase)) ?? media;
        start.IsResumeRequested = resume;
        if (queue.Count > 1)
        {
            Messenger.SendQueueAndPlay(start, queue, pauseIfExists: false);
        }
        else
        {
            Messenger.Send(new PlayMediaMessage(start, false));
        }
    }

    private async Task SafeLoadDetailsAsync(MediaViewModel media)
    {
        try
        {
            await media.LoadDetailsAsync(_sourceMetadataService);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to load media details for file type '{FileType}'.", Path.GetExtension(media.Location));
        }
    }

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        StorageFolder? folder = await _filesService.PickFolderAsync();
        if (folder == null) return;
        await Messenger.PlayFilesAsync(new IStorageItem[] { folder }, _queueService, _generalSettings.EnqueueAllFilesInFolder);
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

    /// <summary>The folders above a file, nearest first, stopping short of the library folder if it sits in one.</summary>
    private readonly record struct FolderChain(IReadOnlyList<StorageFolder> FromParentUp, bool IsInLibrary)
    {
        public static FolderChain Empty { get; } = new(Array.Empty<StorageFolder>(), false);
    }
}
