using Screenbox.Core.MediaSources;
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
using Microsoft.Extensions.Logging;
using CommunityToolkit.WinUI;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.AccessCache;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI.Xaml.Media.Imaging;

namespace Screenbox.Core.ViewModels;

public sealed partial class HomePageViewModel : ObservableRecipient,
    IRecipient<QueueCurrentItemChangedMessage>
{
    /// <summary>
    /// Matches the effective size of <see cref="Recent"/>, which is bounded by the platform's
    /// MRU list capacity (<see cref="StorageApplicationPermissions.MostRecentlyUsedList"/> allows
    /// at most 25 entries).
    /// </summary>
    private const int ContinueWatchingLimit = 25;

    /// <summary>Twice the hero's height, so the poster stays sharp at 200% display scaling.</summary>
    private const int HeroPosterDecodeHeight = 904;

    /// <summary>Plenty to average the wash's colours from, and quick to decode.</summary>
    private const int HeroWashSourceSize = 256;

    /// <summary>A library is never this deep. This only stops a walk up the folders from running on forever.</summary>
    private const int MaxFolderDepth = 32;

    public ObservableCollection<MediaViewModel> Recent => _recentContext.Recent;

    public ObservableCollection<MediaViewModel> ContinueWatching => _watchStateContext.ContinueWatching;

    public SelectionViewModel Selection { get; }

    [ObservableProperty]
    public partial MediaViewModel? ContextMedia { get; set; }

    /// <summary>Gets what the hero shows, or null when there is nothing to show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHero))]
    public partial HomeHeroViewModel? Hero { get; set; }

    /// <summary>Gets a value indicating whether there is anything for the hero to show.</summary>
    public bool HasHero => Hero is not null;

    /// <summary>Gets the number of items on the Continue watching shelf.</summary>
    [ObservableProperty]
    public partial int ContinueWatchingCount { get; set; }

    /// <summary>
    /// Gets a value indicating whether the library is known to be empty, so the page should show its welcome screen.
    /// </summary>
    [ObservableProperty]
    public partial bool IsWelcomeVisible { get; set; }

    private readonly RecentContext _recentContext;
    private readonly WatchStateContext _watchStateContext;
    private readonly MediaViewModelFactory _mediaFactory;
    private readonly IFilesService _filesService;
    private readonly GeneralSettingsContext _generalSettings;
    private readonly IPlaylistService _playlistService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _changeDebounceTimer;
    private readonly DispatcherQueueTimer _shelvesDebounceTimer;
    private readonly ILogger<HomePageViewModel> _logger;
    private readonly LibraryContext _libraryContext;
    private readonly INavigationService _navigationService;
    private readonly IArtworkService _artworkService;
    private readonly IDatabaseService _databaseService;
    private bool _isContentLoaded;
    private int _heroGeneration;

    public HomePageViewModel(
        RecentContext recentContext,
        WatchStateContext watchStateContext,
        SelectionViewModel selection,
        MediaViewModelFactory mediaFactory,
        IFilesService filesService,
        GeneralSettingsContext generalSettings,
        IPlaylistService playlistService,
        LibraryContext libraryContext,
        INavigationService navigationService,
        IArtworkService artworkService,
        IDatabaseService databaseService,
        ILogger<HomePageViewModel> logger)
    {
        Selection = selection;
        _recentContext = recentContext;
        _watchStateContext = watchStateContext;
        _mediaFactory = mediaFactory;
        _filesService = filesService;
        _generalSettings = generalSettings;
        _playlistService = playlistService;
        _libraryContext = libraryContext;
        _navigationService = navigationService;
        _artworkService = artworkService;
        _databaseService = databaseService;
        _logger = logger;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _changeDebounceTimer = _dispatcherQueue.CreateTimer();
        _shelvesDebounceTimer = _dispatcherQueue.CreateTimer();

        Selection.SetItemsSource(Recent);
        Selection.PropertyChanged += Selection_OnPropertyChanged;

        Messenger.Register<QueueCurrentItemChangedMessage>(this);
    }

    public void Receive(QueueCurrentItemChangedMessage message)
    {
        _changeDebounceTimer.Debounce(DebouncedAction, TimeSpan.FromMilliseconds(100));

        async void DebouncedAction()
        {
            try
            {
                Task recentTask = _generalSettings.ShowRecent
                    ? UpdateRecentMediaListAsync(false)
                    : Task.CompletedTask;
                await Task.WhenAll(recentTask, RefreshContinueWatchingAsync());
            }
            catch (Exception e)
            {
                // This callback runs detached from any awaiter (fire-and-forget via the debounce
                // timer), so an unhandled exception here would otherwise escape as an unobserved
                // async void failure and take down the app with no crash log.
                _logger.LogError(e, "Failed to refresh home page content after queue change.");
            }
        }
    }

    public async void OnLoaded()
    {
        // async void: an exception escaping here ends the process with no crash record. The Recent
        // list reads the system's most-recently-used list and resolves each entry to a file, and
        // either can fail; the home page must still open.
        try
        {
            // These lists outlive the page, so this subscription has to end with it. See OnUnloaded.
            Recent.CollectionChanged += Shelves_OnCollectionChanged;
            ContinueWatching.CollectionChanged += Shelves_OnCollectionChanged;

            // On a return visit the lists are already filled, so the hero need not wait for them to be checked again.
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
    }

    /// <summary>Stops following the shared lists once the page has gone.</summary>
    public void OnUnloaded()
    {
        Recent.CollectionChanged -= Shelves_OnCollectionChanged;
        ContinueWatching.CollectionChanged -= Shelves_OnCollectionChanged;
        _shelvesDebounceTimer.Stop();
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
        IsWelcomeVisible = _isContentLoaded && Recent.Count == 0 && ContinueWatching.Count == 0;
    }

    /// <summary>
    /// Works out what the hero should show and, if that has changed, builds it. Reading the folders and artwork takes
    /// a moment, so the generation check keeps a slow answer from replacing a newer one.
    /// </summary>
    private async Task RefreshHeroAsync()
    {
        int generation = ++_heroGeneration;
        if (HomeHeroChooser.Choose<MediaViewModel>(ContinueWatching, Recent) is not { } choice)
        {
            Hero = null;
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

        StorageFile? file = media.Source is IFileMediaSource fileSource ? await fileSource.GetStorageFileAsync() : null;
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
            hero.Wash = await TryCreateWashAsync(media.GetThumbnailSourceAsync, media);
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

    private async Task UpdateContentAsync()
    {
        // Update recent media
        Task recentTask;
        if (_generalSettings.ShowRecent)
        {
            recentTask = UpdateRecentMediaListAsync(true);
        }
        else
        {
            lock (Recent)
            {
                Recent.Clear();
                _recentContext.PathToMruMappings.Clear();
                _recentContext.TokenToMediaMappings.Clear();
                _recentContext.IsLoaded = true;
            }
            recentTask = Task.CompletedTask;
        }

        await Task.WhenAll(recentTask, RefreshContinueWatchingAsync());
    }

    private async Task RefreshContinueWatchingAsync()
    {
        try
        {
            await _watchStateContext.RefreshAsync(ContinueWatchingLimit);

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

    [DynamicWindowsRuntimeCast(typeof(StorageFile))]
    private async Task UpdateRecentMediaListAsync(bool loadMediaDetails)
    {
        // Assume UI Thread
        string[] tokens = StorageApplicationPermissions.MostRecentlyUsedList.Entries
            .OrderByDescending(x => x.Metadata)
            .Select(x => x.Token)
            .Where(t => !string.IsNullOrEmpty(t))
            .ToArray();

        if (tokens.Length == 0)
        {
            lock (Recent)
            {
                Recent.Clear();
                _recentContext.PathToMruMappings.Clear();
                _recentContext.TokenToMediaMappings.Clear();
                _recentContext.IsLoaded = true;
            }
            return;
        }

        // Fast path: for tokens already known and cached in _recentContext, reuse existing MediaViewModel and StorageFile
        var fetchTasks = tokens.Select(async token =>
        {
            if (_recentContext.TokenToMediaMappings.TryGetValue(token, out var cachedMedia) &&
                cachedMedia.Source is IFileMediaSource { StorageFile: { } cachedFile })
            {
                return (Token: token, File: (StorageFile?)cachedFile, Media: (MediaViewModel?)cachedMedia);
            }

            StorageFile? file = await ConvertMruTokenToStorageFileAsync(token).ConfigureAwait(false);
            return (Token: token, File: file, Media: (MediaViewModel?)null);
        });

        var results = await Task.WhenAll(fetchTasks).ConfigureAwait(true);

        var validPairs = new List<(string Token, StorageFile File, MediaViewModel Media)>();
        var tokensToRemove = new List<string>();

        foreach (var (token, file, cachedMedia) in results)
        {
            if (file == null)
            {
                tokensToRemove.Add(token);
                continue;
            }

            // TODO: Add support for playing playlist file from home page
            if (file.IsSupportedPlaylist())
            {
                continue;
            }

            MediaViewModel media = cachedMedia ?? _mediaFactory.GetOrCreate(file);
            validPairs.Add((token, file, media));
        }

        var targetList = validPairs.Select(p => p.Media).ToList();

        lock (Recent)
        {
            // Update mappings for all valid pairs
            _recentContext.PathToMruMappings.Clear();
            _recentContext.TokenToMediaMappings.Clear();
            foreach (var (token, _, media) in validPairs)
            {
                _recentContext.PathToMruMappings[media.Location] = token;
                _recentContext.TokenToMediaMappings[token] = media;
            }

            // Sync the observable collection in-place
            Recent.SyncItems(targetList);
            _recentContext.IsLoaded = true;
        }

        // Remove stale/inaccessible MRU tokens
        foreach (string token in tokensToRemove)
        {
            try
            {
                StorageApplicationPermissions.MostRecentlyUsedList.Remove(token);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to remove stale MRU token '{Token}'.", token);
            }
        }

        // Load media details & thumbnails for any items that need them
        if (!loadMediaDetails) return;
        var loadingTasks = new List<Task>();
        foreach (MediaViewModel media in Recent)
        {
            if (!media.DetailsLoaded)
            {
                loadingTasks.Add(SafeLoadDetailsAsync(media));
            }

            if (media.Thumbnail == null)
            {
                loadingTasks.Add(SafeLoadThumbnailAsync(media));
            }
        }

        if (loadingTasks.Count > 0)
        {
            await Task.WhenAll(loadingTasks);
        }
    }

    private async Task SafeLoadDetailsAsync(MediaViewModel media)
    {
        try
        {
            await media.LoadDetailsAsync(_filesService);
        }
        catch (ArgumentException)
        {
            // Expected: the underlying StorageFile (e.g. from MRU) may be stale and
            // throw ArgumentException. Ignore silently — this is a known bad state.
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to load recent media details for file type '{FileType}'.", Path.GetExtension(media.Location));
        }
    }

    private async Task SafeLoadThumbnailAsync(MediaViewModel media)
    {
        try
        {
            await media.LoadThumbnailAsync();
        }
        catch (ArgumentException)
        {
            // Expected: the underlying StorageFile (e.g. from MRU) may be stale and
            // throw ArgumentException. Ignore silently — this is a known bad state.
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to load a thumbnail for file type '{FileType}'.", Path.GetExtension(media.Location));
        }
    }

    /// <summary>The hero's Resume: like <see cref="Play"/>, but it starts at the saved position.</summary>
    [RelayCommand]
    private void Resume(MediaViewModel media) => StartPlayback(media, resume: true);

    [RelayCommand]
    private void Play(MediaViewModel media) => StartPlayback(media, resume: false);

    /// <summary>
    /// Plays an item queued with the rest of its folder, as the season page does, so Next moves on to the following
    /// episode. An item the library does not hold plays on its own.
    /// </summary>
    private void StartPlayback(MediaViewModel media, bool resume)
    {
        if (media.IsMediaActive)
        {
            Messenger.Send(new TogglePlayPauseMessage(false));
            return;
        }

        List<MediaViewModel> queue = FolderQueue.Build(_libraryContext.Videos.Videos, v => v.Location, media.Location);
        MediaViewModel start = queue.Find(v => string.Equals(v.Location, media.Location, StringComparison.OrdinalIgnoreCase)) ?? media;
        start.IsResumeRequested = resume;
        if (queue.Count > 1)
        {
            Messenger.SendQueueAndPlay(start, queue);
        }
        else
        {
            Messenger.Send(new PlayMediaMessage(start, false));
        }
    }

    [RelayCommand]
    private void Remove(MediaViewModel media)
    {
        lock (Recent)
        {
            Recent.Remove(media);
            if (_recentContext.PathToMruMappings.Remove(media.Location, out var token))
            {
                _recentContext.TokenToMediaMappings.Remove(token);
                StorageApplicationPermissions.MostRecentlyUsedList.Remove(token);
            }
        }
    }

    /// <summary>Empties the Recent list. Files, watch progress and Continue watching are not touched.</summary>
    [RelayCommand]
    private void ClearRecent()
    {
        _recentContext.Clear();
    }

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        StorageFolder? folder = await _filesService.PickFolderAsync();
        if (folder == null) return;
        IReadOnlyList<IStorageItem> items = await _filesService.GetSupportedItems(folder).GetItemsAsync();
        IStorageFile[] files = items.OfType<IStorageFile>().ToArray();
        if (files.Length == 0) return;
        await Messenger.PlayFilesAsync(files, _playlistService, _generalSettings.EnqueueAllFilesInFolder);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void PlaySelected()
    {
        var items = Selection.GetSelectedItems<MediaViewModel>().ToArray();
        if (items.Length > 0)
        {
            Messenger.SendQueueAndPlay(items[0], items, pauseIfExists: false);
        }

        Selection.DisableSelectionMode();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void PlaySelectedNext()
    {
        var items = Selection.GetSelectedItems<MediaViewModel>();
        items.Reverse();
        Messenger.SendPlayNext(items.ToArray());
        Selection.DisableSelectionMode();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void AddSelectedToQueue()
    {
        var items = Selection.GetSelectedItems<MediaViewModel>().ToArray();
        Messenger.SendAddToQueue(items);
        Selection.DisableSelectionMode();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void RemoveSelected()
    {
        var copy = Selection.GetSelectedItems<MediaViewModel>().ToArray();
        foreach (var item in copy)
        {
            Remove(item);
        }

        Selection.DisableSelectionMode();
    }

    private async Task<StorageFile?> ConvertMruTokenToStorageFileAsync(string token)
    {
        try
        {
            return await StorageApplicationPermissions.MostRecentlyUsedList.GetFileAsync(token,
                AccessCacheOptions.SuppressAccessTimeUpdate);
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (System.IO.FileNotFoundException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to resolve MRU token '{Token}' to a file.", token);
            return null;
        }
    }

    private bool HasSelection() => Selection.SelectedRanges.Count > 0;

    /// <summary>The folders above a file, nearest first, stopping short of the library folder if it sits in one.</summary>
    private readonly record struct FolderChain(IReadOnlyList<StorageFolder> FromParentUp, bool IsInLibrary)
    {
        public static FolderChain Empty { get; } = new(Array.Empty<StorageFolder>(), false);
    }
}


