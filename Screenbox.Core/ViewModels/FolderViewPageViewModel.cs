using Screenbox.Core.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using CommunityToolkit.WinUI;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.Storage.Search;
using Windows.System;
using Windows.UI.Xaml.Media.Imaging;

namespace Screenbox.Core.ViewModels;

public partial class FolderViewPageViewModel : ObservableRecipient,
    IRecipient<RefreshFolderMessage>,
    IRecipient<QueueCurrentItemChangedMessage>,
    IRecipient<PropertyChangedMessage<PlayerVisibilityState>>
{
    /// <summary>Twice the column's 339 px height, so the poster stays sharp at 200% display scaling.</summary>
    private const int PosterDecodePixelHeight = 678;

    public string TitleText => BreadcrumbLocations.LastOrDefault()?.Name ?? string.Empty;

    public ObservableCollection<StorageItemViewModel> Items { get; } = [];

    // Due to some regression in BreadcrumbBar, each breadcrumb item must be a string,
    // so we need to maintain a separate list of StorageFolder for navigation.
    public string[] Breadcrumbs { get; private set; } = [];

    public StorageFolder[] BreadcrumbLocations { get; private set; } = [];

    internal NavigationMetadata? NavData { get; private set; }

    [ObservableProperty] public partial StorageItemViewModel? ContextItem { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial bool IsLoading { get; set; }

    /// <summary>Gets whether the folder is being read and the page has nothing to show for it yet.</summary>
    [ObservableProperty] public partial bool IsWaiting { get; set; }

    /// <summary>Gets whether the poster has been looked for, so the page knows if its column will open.</summary>
    [ObservableProperty] public partial bool IsPosterKnown { get; set; }

    /// <summary>Gets the library's categories while the page waits for its folders, so their headings can show first.</summary>
    [ObservableProperty] public partial IReadOnlyList<FolderCategoryDto> WaitingCategories { get; set; } = [];

    /// <summary>Gets whether the folder could not be read. <see cref="IsEmpty"/> stays false then: nothing is known.</summary>
    [ObservableProperty] public partial bool HasLoadError { get; set; }

    /// <summary>
    /// Gets how many folders this page lists, or null until they have all been read. A partial count would be a wrong
    /// number, so there is none to show while loading, or at all if reading them fails.
    /// </summary>
    [ObservableProperty] public partial int? FolderCount { get; set; }

    /// <summary>Gets the folder this page is showing, or null when it is showing something other than a folder.</summary>
    public StorageFolder? CurrentFolder => BreadcrumbLocations.LastOrDefault();

    /// <summary>
    /// Gets the poster for the column beside the episodes: this folder's, else its parent's, or null when neither has
    /// one and the column closes up.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPoster))]
    public partial BitmapImage? Poster { get; set; }

    /// <summary>Gets a value indicating whether there is a poster to show.</summary>
    public bool HasPoster => Poster is not null;

    /// <summary>Gets the item in this folder that was most recently left part way through, if there is one.</summary>
    [ObservableProperty] public partial StorageItemViewModel? ResumeItem { get; set; }

    /// <summary>
    /// Gets which library this page is in: Music for the Music page's Folders tab and the folders opened from it, Video
    /// everywhere else. Each library has its own categories.
    /// </summary>
    public MediaPlaybackType Library { get; internal set; } = MediaPlaybackType.Video;

    /// <summary>Gets the sections of a library root, empty everywhere else or while there are no categories.</summary>
    public ObservableCollection<FolderCategoryGroup> Groups { get; } = [];

    /// <summary>Gets whether this page is the Videos or Music library root, the only places categories apply.</summary>
    [ObservableProperty] public partial bool IsCategoryRoot { get; set; }

    /// <summary>Gets whether the page shows <see cref="Groups"/> rather than <see cref="Items"/>.</summary>
    [ObservableProperty] public partial bool IsGrouped { get; set; }

    /// <summary>Gets the owner's categories in their order.</summary>
    public IReadOnlyList<FolderCategoryDto> Categories => _categories;

    private readonly IFilesService _filesService;
    private readonly INavigationService _navigationService;
    private readonly StorageItemViewModelFactory _storageVmFactory;
    private readonly IArtworkService _artworkService;
    private readonly IDatabaseService _databaseService;
    private readonly IFolderStatsService _folderStatsService;
    private readonly IWatchStateService _watchStateService;
    private readonly IFolderCategoryStore _folderCategoryStore;
    private readonly LibrarySettingsContext _librarySettings;
    private readonly LibraryContext _libraryContext;
    private readonly ILogger<FolderViewPageViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _loadingTimer;
    private readonly List<MediaViewModel> _playableItems = [];
    private bool _isActive;
    private object? _source;
    private int _posterGeneration;
    private List<FolderCategoryDto> _categories = [];

    public FolderViewPageViewModel(IFilesService filesService, INavigationService navigationService,
        StorageItemViewModelFactory storageVmFactory, IArtworkService artworkService, IDatabaseService databaseService,
        IFolderStatsService folderStatsService, IWatchStateService watchStateService,
        IFolderCategoryStore folderCategoryStore, LibrarySettingsContext librarySettings, LibraryContext libraryContext,
        ILogger<FolderViewPageViewModel> logger)
    {
        _filesService = filesService;
        _storageVmFactory = storageVmFactory;
        _navigationService = navigationService;
        _artworkService = artworkService;
        _databaseService = databaseService;
        _folderStatsService = folderStatsService;
        _watchStateService = watchStateService;
        _folderCategoryStore = folderCategoryStore;
        _librarySettings = librarySettings;
        _libraryContext = libraryContext;
        _logger = logger;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _loadingTimer = _dispatcherQueue.CreateTimer();

        Messenger.Register<RefreshFolderMessage>(this);
        Messenger.Register<QueueCurrentItemChangedMessage>(this);
        Messenger.Register<PropertyChangedMessage<PlayerVisibilityState>>(this);
    }

    public void Receive(QueueCurrentItemChangedMessage message)
    {
        // Playback may have moved on to, or finished, something in this folder.
        if (!_isActive) return;
        _dispatcherQueue.TryEnqueue(UpdateResumeItem);
    }

    public void Receive(PropertyChangedMessage<PlayerVisibilityState> message)
    {
        // Coming back from the player is when an episode has most likely just been left part way through.
        if (!_isActive) return;
        _dispatcherQueue.TryEnqueue(UpdateResumeItem);
    }

    public void Receive(RefreshFolderMessage message)
    {
        if (!_isActive) return;
        // Watch state (and possibly the library itself) may have changed since the cache was
        // filled, so drop it here, right before the view re-reads its items. The next per-tile
        // stats request recomputes. This is an accepted limitation: counts refresh when the
        // folder view refreshes, not the instant an episode crosses the watched threshold
        // mid-playback.
        _folderStatsService.Invalidate();
        _dispatcherQueue.TryEnqueue(RefreshFolderContent);
    }

    public async Task OnNavigatedTo(object? parameter)
    {
        _isActive = true;
        _source = parameter;
        NavData = parameter as NavigationMetadata;
        await FetchContentAsync(NavData?.Parameter ?? parameter);
    }

    public void OnBreadcrumbBarItemClicked(int index)
    {
        IReadOnlyList<StorageFolder> crumbs = BreadcrumbLocations.Take(index + 1).ToArray();
        if (NavData != null)
        {
            if (index == 0)
            {
                _navigationService.Navigate(NavData.RootViewModelType);
            }
            else
            {
                _navigationService.Navigate(typeof(FolderViewPageViewModel),
                    new NavigationMetadata(NavData.RootViewModelType, crumbs));
            }
        }
        else
        {
            _navigationService.Navigate(typeof(FolderViewPageViewModel),
                new NavigationMetadata(typeof(FolderViewPageViewModel), crumbs));
        }
    }

    [DynamicWindowsRuntimeCast(typeof(StorageLibrary))]
    [DynamicWindowsRuntimeCast(typeof(StorageFileQueryResult))]
    private async Task FetchContentAsync(object? parameter)
    {
        FolderCount = null;
        IsCategoryRoot = false;
        HasLoadError = false;
        IsEmpty = false;
        IsWaiting = Items.Count == 0;
        IsPosterKnown = false;
        Task? posterTask = null;
        Library = parameter is "MusicLibrary" || NavData?.RootViewModelType == typeof(MusicPageViewModel)
            ? MediaPlaybackType.Music
            : MediaPlaybackType.Video;
        try
        {
            switch (parameter)
            {
                case IReadOnlyList<StorageFolder> { Count: > 0 } breadcrumbs:
                    BreadcrumbLocations = [.. breadcrumbs];
                    Breadcrumbs = breadcrumbs.Select(f => f.DisplayName).ToArray();

                    // Beside the listing rather than after it, which can be slow: the pressed tile's artwork lands on the poster.
                    posterTask = LoadPosterAsync();
                    await FetchFolderContentAsync(breadcrumbs.Last());
                    break;
                case StorageLibrary library:
                    await FetchFolderContentAsync(library);
                    break;
                case StorageFileQueryResult queryResult:
                    await FetchQueryItemAsync(queryResult);
                    break;
                case "VideosLibrary":   // Special case for VideosPage
                    // VideosPage needs to serialize navigation state so it cannot set nav data
                    BreadcrumbLocations = [SystemInformation.IsXbox ? KnownFolders.RemovableDevices : KnownFolders.VideosLibrary];
                    Breadcrumbs = [BreadcrumbLocations[0].DisplayName];
                    NavData = new NavigationMetadata(typeof(VideosPageViewModel), BreadcrumbLocations);
                    await FetchRootContentAsync(BreadcrumbLocations[0]);
                    break;
                case "MusicLibrary":   // The Music page's Folders tab, which serializes its navigation state the same way
                    BreadcrumbLocations = [SystemInformation.IsXbox ? KnownFolders.RemovableDevices : KnownFolders.MusicLibrary];
                    Breadcrumbs = [BreadcrumbLocations[0].DisplayName];
                    NavData = new NavigationMetadata(typeof(MusicPageViewModel), BreadcrumbLocations);
                    await FetchRootContentAsync(BreadcrumbLocations[0]);
                    break;
            }
        }
        catch (Exception e)
        {
            // Type and HRESULT only: the message can hold the folder's path.
            _logger.LogError("Failed to read a folder ({ExceptionType}, 0x{HResult:X8}).", e.GetType().Name, e.HResult);
            IsEmpty = false;

            // A library's last listing is worth more than the error. A folder read only part-way would pass for a whole one.
            HasLoadError = !IsCategoryRoot || Items.Count == 0;
            if (HasLoadError) ClearItems();
        }
        finally
        {
            _loadingTimer.Stop();
            IsLoading = false;
            IsWaiting = false;
            WaitingCategories = [];
        }

        if (!IsCategoryRoot) await LoadCategoriesAsync();

        // The column belongs to a real folder, and the library's root list has none of its own to show.
        await (posterTask ?? LoadPosterAsync());
        await LoadResumeItemAsync();
    }

    /// <summary>
    /// Finds the poster for the column. Neither of these can stop the page opening: a failure only closes the column.
    /// </summary>
    public async Task LoadPosterAsync()
    {
        int generation = ++_posterGeneration;
        string? posterFile = null;
        try
        {
            for (int i = BreadcrumbLocations.Length - 1; i >= 0 && i >= BreadcrumbLocations.Length - 2 && posterFile is null; i--)
            {
                StorageFolder folder = BreadcrumbLocations[i];

                // The library root is a virtual folder with no path of its own.
                if (string.IsNullOrEmpty(folder.Path)) continue;
                FolderMetadataDto? metadata = await _databaseService.LoadFolderMetadataAsync(folder.Path);
                posterFile = await _artworkService.GetKeyArtFileNameAsync(folder, metadata);
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to find a poster for the folder page.");
        }

        if (generation != _posterGeneration) return;

        if (posterFile is null)
        {
            Poster = null;
            IsPosterKnown = true;
            return;
        }

        BitmapImage poster = new(new Uri($"ms-appdata:///local/{ArtworkService.ArtworkFolderName}/{posterFile}"))
        {
            DecodePixelHeight = PosterDecodePixelHeight
        };
        poster.ImageFailed += (_, _) =>
        {
            if (ReferenceEquals(Poster, poster)) Poster = null;
        };
        Poster = poster;
        IsPosterKnown = true;
    }

    private async Task LoadResumeItemAsync()
    {
        try
        {
            // Self-guarding, and the watch state may not have been read yet on a folder opened at launch.
            await _watchStateService.LoadAsync();
            UpdateResumeItem();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to look for an episode to resume.");
        }
    }

    private void UpdateResumeItem()
    {
        StorageItemViewModel? item = ResumeItemChooser.Choose(
            _watchStateService.GetContinueWatching(int.MaxValue),
            Items.Where(i => i.Media is not null),
            i => i.Media!.Location,
            _watchStateService.GetProgress);

        // An episode further down the page has not been drawn yet, so nothing has given it its watch state.
        item?.Media?.RefreshWatchState(_watchStateService);
        ResumeItem = item;
    }

    public void OnNavigatedFrom()
    {
        _isActive = false;
    }

    /// <summary>
    /// Persists an edited folder title and, when supplied, a new manual poster, or removes the
    /// existing manual poster when <paramref name="removePoster"/> is set.
    /// An empty title, or a title that matches the folder's on-disk name, clears the custom
    /// title so the folder name is used again (and stays in sync if the folder is later renamed).
    /// A chosen <paramref name="poster"/> wins over <paramref name="removePoster"/>: replacing the
    /// old image already removes it.
    /// </summary>
    public async Task ApplyFolderEditAsync(StorageFolder folder, string title, StorageFile? poster, bool removePoster)
    {
        // Writes the title column only. Reading the row, editing it in memory and writing it back
        // whole would race the artwork writer, which shares this row, and would undo a poster
        // recorded while the dialog was open.
        bool isDefaultTitle = string.IsNullOrWhiteSpace(title) || title == folder.Name;
        await _databaseService.SetFolderCustomTitleAsync(folder.Path, isDefaultTitle ? null : title);
        Messenger.Send(new FolderTitleChangedMessage(folder.Path, isDefaultTitle ? null : title));

        if (poster is not null)
        {
            await _artworkService.SetManualPosterAsync(folder, poster);
        }
        else if (removePoster)
        {
            await _artworkService.RemoveManualPosterAsync(folder.Path);
        }
    }

    /// <summary>
    /// Gets what the edit dialog should offer as a folder's title: its custom title, or else its name.
    /// </summary>
    public async Task<string> GetFolderTitleAsync(StorageFolder folder)
    {
        FolderMetadataDto? metadata = await _databaseService.LoadFolderMetadataAsync(folder.Path);
        return metadata?.CustomTitle is { Length: > 0 } title ? title : folder.Name;
    }

    /// <summary>
    /// Whether the folder's stored poster is one the user chose themselves. The edit dialog offers
    /// to remove a custom image only when this is true, because a manual poster is the only kind
    /// that removal applies to and the only kind nothing else can ever replace.
    /// </summary>
    public async Task<bool> HasManualPosterAsync(StorageFolder folder)
    {
        FolderMetadataDto? metadata = await _databaseService.LoadFolderMetadataAsync(folder.Path);
        return metadata is { PosterSource: PosterSource.Manual };
    }

    /// <summary>Reads the categories and sorts the listed items into sections. Never rescans the disk.</summary>
    internal async Task LoadCategoriesAsync()
    {
        _categories = IsCategoryRoot ? await ReadCategoriesAsync() : [];
        Regroup();
    }

    private async Task<List<FolderCategoryDto>> ReadCategoriesAsync()
    {
        try
        {
            return await _folderCategoryStore.ListFolderCategoriesAsync(Library);
        }
        catch (Exception e)
        {
            // Without categories the page still lists every folder, as it did before they existed.
            _logger.LogError(e, "Failed to read the folder categories.");
            return [];
        }
    }

    private void Regroup()
    {
        Groups.Clear();
        if (_categories.Count == 0)
        {
            IsGrouped = false;
            return;
        }

        // Files too, should the root ever list any: they land in Other folders rather than vanishing.
        IReadOnlyList<FolderCategoryGrouping<StorageItemViewModel>> groupings =
            FolderCategories.Group(Items.ToList(), item => item.Path, _categories);
        int lastCategory = groupings.Count(g => g.Category is not null) - 1;
        for (int i = 0; i < groupings.Count; i++)
        {
            FolderCategoryDto? category = groupings[i].Category;
            Groups.Add(new FolderCategoryGroup(category, groupings[i].Folders,
                category?.IsCollapsed ?? IsOtherFoldersCollapsed,
                isFirst: i == 0, canMoveUp: category is not null && i > 0, canMoveDown: category is not null && i < lastCategory));
        }

        IsGrouped = true;
    }

    /// <summary>Whether this library's Other folders section is collapsed. Music and Videos each remember their own.</summary>
    private bool IsOtherFoldersCollapsed
    {
        get => Library is MediaPlaybackType.Music ? _librarySettings.MusicOtherFoldersCollapsed : _librarySettings.VideosOtherFoldersCollapsed;
        set
        {
            if (Library is MediaPlaybackType.Music) _librarySettings.MusicOtherFoldersCollapsed = value;
            else _librarySettings.VideosOtherFoldersCollapsed = value;
        }
    }

    /// <summary>Gets the id of the category a folder is in, or null.</summary>
    public string? GetCategoryId(StorageItemViewModel folder) =>
        Groups.FirstOrDefault(group => !group.IsOther && group.Folders.Contains(folder))?.Id;

    /// <summary>
    /// Creates a category, or updates the one with <paramref name="id"/>, holding exactly <paramref name="folderPaths"/>
    /// from the library. Members that are not in the library right now, such as folders on an unplugged drive, stay in it.
    /// </summary>
    public Task<bool> SaveCategoryAsync(string? id, string name, IReadOnlyList<string> folderPaths)
    {
        FolderCategoryDto? existing = _categories.FirstOrDefault(category => category.Id == id);
        var listed = new HashSet<string>(Items.Select(item => item.Path), StringComparer.OrdinalIgnoreCase);
        List<string> paths = [.. folderPaths, .. existing?.FolderPaths.Where(path => !listed.Contains(path)) ?? []];
        var category = new FolderCategoryDto(existing?.Id ?? Guid.NewGuid().ToString("N"), FolderCategories.CleanName(name),
            existing?.Position ?? (_categories.Count == 0 ? 0 : _categories.Max(c => c.Position) + 1),
            existing?.IsCollapsed ?? false, paths);
        return WriteAsync(() => _folderCategoryStore.SaveFolderCategoryAsync(Library, category));
    }

    /// <summary>Moves one folder into a category, or out of its category when <paramref name="categoryId"/> is null.</summary>
    public Task<bool> MoveFolderToCategoryAsync(StorageItemViewModel folder, string? categoryId) =>
        MoveFoldersToCategoryAsync([folder], categoryId);

    /// <summary>
    /// Moves several folders into a category at once, or out of their categories when <paramref name="categoryId"/> is
    /// null, then regroups once.
    /// </summary>
    public Task<bool> MoveFoldersToCategoryAsync(IReadOnlyList<StorageItemViewModel> folders, string? categoryId) =>
        WriteAsync(async () =>
        {
            foreach (StorageItemViewModel folder in folders)
            {
                await _folderCategoryStore.SetFolderCategoryAsync(Library, folder.Path, categoryId);
            }
        });

    public Task<bool> DeleteCategoryAsync(string id) => WriteAsync(() => _folderCategoryStore.DeleteFolderCategoryAsync(Library, id));

    /// <summary>Moves a category <paramref name="offset"/> places along the order.</summary>
    public Task<bool> MoveCategoryAsync(string id, int offset)
    {
        List<string> ids = _categories.Select(category => category.Id).ToList();
        int from = ids.IndexOf(id);
        int to = from + offset;
        if (from < 0 || to < 0 || to >= ids.Count) return Task.FromResult(false);
        ids.RemoveAt(from);
        ids.Insert(to, id);
        return WriteAsync(() => _folderCategoryStore.SetFolderCategoryOrderAsync(Library, ids));
    }

    /// <summary>Collapses or expands a section at once, then saves it. A failed save leaves it as shown for now.</summary>
    public async Task<bool> ToggleCollapsedAsync(FolderCategoryGroup group)
    {
        bool isCollapsed = !group.IsCollapsed;
        group.SetCollapsed(isCollapsed);
        try
        {
            if (group.Id is null)
            {
                IsOtherFoldersCollapsed = isCollapsed;
            }
            else
            {
                await _folderCategoryStore.SetFolderCategoryCollapsedAsync(Library, group.Id, isCollapsed);
                int index = _categories.FindIndex(category => category.Id == group.Id);
                if (index >= 0) _categories[index] = _categories[index] with { IsCollapsed = isCollapsed };
            }

            return true;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to save whether a folder category is collapsed.");
            return false;
        }
    }

    private async Task<bool> WriteAsync(Func<Task> write)
    {
        try
        {
            await write();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to save a change to the folder categories.");
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.None, message: e.Message));
            return false;
        }

        await LoadCategoriesAsync();
        return true;
    }

    protected virtual void Navigate(object? parameter = null)
    {
        // _navigationService.NavigateExisting(typeof(FolderViewPageViewModel), parameter);
        _navigationService.Navigate(typeof(FolderViewPageViewModel),
            new NavigationMetadata(NavData?.RootViewModelType ?? typeof(FolderViewPageViewModel), parameter));
    }

    /// <summary>The Resume button: like <see cref="Play"/>, but it starts at the saved position.</summary>
    [RelayCommand]
    private void Resume(StorageItemViewModel? item)
    {
        if (item?.Media is { IsMediaActive: false } media) media.IsResumeRequested = true;
        Play(item);
    }

    [RelayCommand]
    private void Play(StorageItemViewModel? item)
    {
        if (item?.Media == null) return;
        if (item.Media.Source is IExpandableMediaSource)
        {
            Messenger.Send(new PlayMediaMessage(item.Media, false));
        }
        else
        {
            Messenger.SendQueueAndPlay(item.Media, _playableItems, true);
        }
    }

    [RelayCommand]
    private void PlayNext(StorageItemViewModel? item)
    {
        if (item?.Media == null) return;
        Messenger.SendPlayNext(item.Media);
    }

    [RelayCommand]
    private void AddToQueue(StorageItemViewModel? item)
    {
        if (item?.Media == null) return;
        Messenger.SendAddToQueue(item.Media);
    }

    [RelayCommand]
    [DynamicWindowsRuntimeCast(typeof(StorageFolder))]
    private void Click(StorageItemViewModel? item)
    {
        if (item?.Media != null)
        {
            Play(item);
        }
        else if (item?.StorageItem is StorageFolder folder)
        {
            StorageFolder[] crumbs = BreadcrumbLocations.Append(folder).ToArray();
            Navigate(crumbs);
        }
    }

    private async Task FetchQueryItemAsync(StorageFileQueryResult query)
    {
        Items.Clear();
        _playableItems.Clear();

        uint fetchIndex = 0;
        while (_isActive)
        {
            ShowLoadingLineLater();
            IReadOnlyList<StorageFile> items = await query.GetFilesAsync(fetchIndex, 30);
            if (items.Count == 0) break;
            fetchIndex += (uint)items.Count;
            AddItems([.. items]);
        }

        IsEmpty = Items.Count == 0;
    }

    /// <summary>The line is for a list that is still growing. Until there is one, <see cref="IsWaiting"/> says so.</summary>
    private void ShowLoadingLineLater() =>
        _loadingTimer.Debounce(() => IsLoading = !IsWaiting, TimeSpan.FromMilliseconds(800));

    private void AddItems(IReadOnlyList<IStorageItem> items)
    {
        foreach (IStorageItem storageItem in items)
        {
            StorageItemViewModel item = _storageVmFactory.GetInstance(storageItem);
            item.IsInMusicLibrary = Library is MediaPlaybackType.Music;
            Items.Add(item);
            if (item.Media != null && item.Media.Source is not IExpandableMediaSource) _playableItems.Add(item.Media);
        }

        if (items.Count > 0) IsWaiting = false;
    }

    /// <summary>
    /// Lists a library's root. What it held last time shows at once and is only replaced if reading the disk again finds
    /// something different, so coming back to the page does not start from a blank one. With nothing to show from before,
    /// the category headings come first and the folders arrive together, already sorted into them.
    /// </summary>
    internal async Task FetchRootContentAsync(StorageFolder folder)
    {
        List<FolderCategoryDto> categories = await ReadCategoriesAsync();
        WaitingCategories = categories;
        _libraryContext.RootListings.TryGetValue(Library, out IReadOnlyList<IStorageItem>? known);
        if (known is { Count: > 0 }) ShowRoot(known, categories);
        else ClearItems();

        List<IStorageItem> found = [];
        ShowLoadingLineLater();
        await foreach (IReadOnlyList<IStorageItem> items in _filesService.GetSupportedItemsAsync(folder))
        {
            // Left early, so the list is short: neither shown nor kept.
            if (!_isActive) return;
            found.AddRange(items);
            ShowLoadingLineLater();
        }

        if (!_isActive) return;
        _libraryContext.RootListings[Library] = found;
        bool isUnchanged = known is { Count: > 0 } && known.Select(item => item.Path).SequenceEqual(found.Select(item => item.Path));

        // A category may have been edited while the disk was being read; those sections stay.
        if (!isUnchanged)
        {
            if (known is { Count: > 0 }) Relisting?.Invoke();
            ShowRoot(found, IsCategoryRoot ? _categories : categories);
        }

        FinishItems();
    }

    /// <summary>Raised just before tiles already on screen are replaced, so the page can keep its place.</summary>
    public event Action? Relisting;

    private void ShowRoot(IReadOnlyList<IStorageItem> items, List<FolderCategoryDto> categories)
    {
        ClearItems();
        AddItems(items);
        SortItems();
        _categories = categories;
        IsCategoryRoot = true;
        Regroup();
    }

    private void ClearItems()
    {
        Items.Clear();
        _playableItems.Clear();
        _categories = [];
        Regroup();
    }

    private async Task FetchFolderContentAsync(StorageFolder folder)
    {
        Items.Clear();
        IsWaiting = true;
        _playableItems.Clear();

        ShowLoadingLineLater();
        await foreach (IReadOnlyList<IStorageItem> items in _filesService.GetSupportedItemsAsync(folder))
        {
            AddItems(items);
            if (!_isActive) break;
            ShowLoadingLineLater();
        }

        SortItems();
        FinishItems();
    }

    private void SortItems()
    {
        // Separate folders (keep in original order) and files (sort by episode)
        List<StorageItemViewModel> folders = [];
        List<StorageItemViewModel> files = [];
        foreach (StorageItemViewModel item in Items)
        {
            if (item.IsFile)
                files.Add(item);
            else
                folders.Add(item);
        }

        // By file name: the item's own Name is made for display, and EpisodeComparer cannot read it.
        files.Sort((a, b) => EpisodeComparer.Instance.Compare(a.StorageItem.Name, b.StorageItem.Name));

        // Rebuild: folders first, then sorted files
        List<StorageItemViewModel> ordered = [..folders, ..files];

        // Only rebuild Items if order actually changed
        if (!ordered.SequenceEqual(Items))
        {
            Items.Clear();
            foreach (StorageItemViewModel item in ordered)
                Items.Add(item);
        }

        // Always rebuild _playableItems from the sorted order to match Items.
        // This ensures the queue follows the same ordering as the UI, so when a user
        // finishes playing one episode, the next one in the queue is the next one on screen.
        _playableItems.Clear();
        foreach (StorageItemViewModel item in ordered)
        {
            if (item.Media != null)
                _playableItems.Add(item.Media);
        }
    }

    private void FinishItems()
    {
        IsEmpty = Items.Count == 0;

        // Leaving the page stops the reading early, which leaves the list short.
        FolderCount = _isActive ? Items.Count(item => item.IsFolder) : null;
    }

    private async Task FetchFolderContentAsync(StorageLibrary library)
    {
        if (library.Folders.Count <= 0)
        {
            IsEmpty = true;
            return;
        }

        if (library.Folders.Count == 1)
        {
            // StorageLibrary is always the root
            // Fetch content of the only folder if applicable
            StorageFolder folder = library.Folders[0];
            BreadcrumbLocations = [folder];
            Breadcrumbs = [folder.DisplayName];
            await FetchFolderContentAsync(folder);
        }
        else
        {
            Items.Clear();
            foreach (StorageFolder folder in library.Folders)
            {
                StorageItemViewModel item = _storageVmFactory.GetInstance(folder);
                item.IsInMusicLibrary = Library is MediaPlaybackType.Music;
                Items.Add(item);
                _ = item.UpdateCaptionAsync(); // Handles its own errors, and a slow count must not hold up the list.
            }

            IsEmpty = Items.Count == 0;
            FolderCount = Items.Count;
        }
    }

    /// <summary>Reads the folder again, after it could not be opened.</summary>
    [RelayCommand]
    private void TryAgain() => RefreshFolderContent();

    private async void RefreshFolderContent()
    {
        // async void: an exception escaping here ends the process.
        try
        {
            await FetchContentAsync(NavData?.Parameter ?? _source);
        }
        catch (Exception e)
        {
            _logger.LogError("Failed to refresh the folder page ({ExceptionType}, 0x{HResult:X8}).", e.GetType().Name, e.HResult);
        }
    }
}
