using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.System;
using Windows.UI.Xaml.Navigation;

namespace Screenbox.Core.ViewModels;

public sealed partial class VideosPageViewModel : ObservableRecipient,
    IRecipient<PropertyChangedMessage<VideosLibrary>>,
    IRecipient<TenFootModeChangedMessage>
{
    public ObservableCollection<string> Breadcrumbs { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShouldCollapseLibraryTabs))]
    [NotifyPropertyChangedFor(nameof(ShowEmptyVideosOverlay))]
    [NotifyPropertyChangedFor(nameof(ShowBreadcrumbs))]
    public partial bool HasVideos { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowXboxOrTenFootActions))]
    [NotifyPropertyChangedFor(nameof(ShouldCollapseLibraryTabs))]
    [NotifyPropertyChangedFor(nameof(ShowEmptyVideosOverlay))]
    [NotifyPropertyChangedFor(nameof(ShowBreadcrumbs))]
    public partial bool IsTenFootEnabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyVideosOverlay))]
    [NotifyPropertyChangedFor(nameof(ShowBreadcrumbs))]
    public partial bool IsAllVideosTabSelected { get; set; }

    /// <summary>Gets a value indicating whether the Videos library is available, used to enable the add-folder command.</summary>
    public bool HasLibrary => !_platformInfo.IsXbox && _libraryContext.VideosStorageLibrary != null;

    /// <summary>Gets a value indicating whether Xbox/10-foot empty-state actions should be displayed.</summary>
    public bool ShowXboxOrTenFootActions => _platformInfo.IsXbox || IsTenFootEnabled;

    /// <summary>Gets a value indicating whether the Video Folders/All Videos tabs should collapse when the library is empty.</summary>
    public bool ShouldCollapseLibraryTabs => !HasVideos && !ShowXboxOrTenFootActions;

    /// <summary>Gets a value indicating whether the empty-videos overlay should be shown.</summary>
    public bool ShowEmptyVideosOverlay => !HasVideos && (!ShowXboxOrTenFootActions || IsAllVideosTabSelected);

    /// <summary>Gets a value indicating whether the folder breadcrumb bar should be visible.</summary>
    public bool ShowBreadcrumbs => !ShowEmptyVideosOverlay && !IsAllVideosTabSelected;

    private readonly List<StorageFolder> _breadcrumbLocations = new();
    private readonly LibraryContext _libraryContext;
    private readonly GeneralSettingsContext _generalSettings;
    private readonly IPlatformInfoService _platformInfo;
    private readonly INavigationService _navigationService;
    private readonly IRemovableStorageService _removableStorageService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILogger<VideosPageViewModel> _logger;

    public VideosPageViewModel(
        LibraryContext libraryContext,
        GeneralSettingsContext generalSettings,
        IPlatformInfoService platformInfo,
        INavigationService navigationService,
        IRemovableStorageService removableStorageService,
        ILogger<VideosPageViewModel> logger,
        IMessenger? messenger = null)
        : base(messenger ?? WeakReferenceMessenger.Default)
    {
        _libraryContext = libraryContext;
        _generalSettings = generalSettings;
        _platformInfo = platformInfo;
        _navigationService = navigationService;
        _removableStorageService = removableStorageService;
        _logger = logger;
        HasVideos = true;
        IsTenFootEnabled = _generalSettings.UseTenFootUi;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        Messenger.Register<PropertyChangedMessage<VideosLibrary>>(this);
        Messenger.Register<TenFootModeChangedMessage>(this);
    }

    public void Receive(PropertyChangedMessage<VideosLibrary> message)
    {
        _dispatcherQueue.TryEnqueue(UpdateVideos);
    }

    public void Receive(TenFootModeChangedMessage message)
    {
        _dispatcherQueue.TryExecuteOrEnqueue(() => IsTenFootEnabled = message.IsTenFootEnabled);
    }

    public void UpdateVideos()
    {
        if (Breadcrumbs.Count == 0 && TryGetFirstFolder(out StorageFolder firstFolder))
        {
            Breadcrumbs.Add(firstFolder.DisplayName);
            _breadcrumbLocations.Add(firstFolder);
        }

        HasVideos = _libraryContext.Videos.Videos.Count > 0;
        OnPropertyChanged(nameof(HasLibrary));
        AddFolderCommand.NotifyCanExecuteChanged();
    }

    public void OnContentFrameNavigated(object sender, NavigationEventArgs e)
    {
        IReadOnlyList<StorageFolder>? crumbs = e.Parameter as IReadOnlyList<StorageFolder>;
        UpdateBreadcrumbs(crumbs);
    }

    private bool TryGetFirstFolder(out StorageFolder folder)
    {
        try
        {
            folder = _platformInfo.IsXbox ? KnownFolders.RemovableDevices : KnownFolders.VideosLibrary;
            return true;
        }
        catch (Exception e)
        {
            folder = ApplicationData.Current.TemporaryFolder;
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.None, message: e.Message));
            _logger.LogError(e, "Failed to resolve the first videos folder.");
            return false;
        }
    }

    private void UpdateBreadcrumbs(IReadOnlyList<StorageFolder>? crumbs)
    {
        Breadcrumbs.Clear();
        _breadcrumbLocations.Clear();
        if (crumbs == null)
        {
            if (TryGetFirstFolder(out StorageFolder firstFolder))
            {
                Breadcrumbs.Add(firstFolder.DisplayName);
                _breadcrumbLocations.Add(firstFolder);
            }
        }
        else
        {
            foreach (StorageFolder storageFolder in crumbs)
            {
                Breadcrumbs.Add(storageFolder.DisplayName);
                _breadcrumbLocations.Add(storageFolder);
            }
        }
    }

    /// <summary>
    /// Requests adding a new folder to the Videos library.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasLibrary))]
    private async Task AddFolderAsync()
    {
        if (_platformInfo.IsXbox) return;

        try
        {
            if (_libraryContext.VideosStorageLibrary is { } library)
            {
                await library.RequestAddFolderAsync();
            }
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.FolderAddFailed, message: e.Message));
        }
    }

    /// <summary>
    /// Navigates to connected USB storage or the removable-devices folder view.
    /// </summary>
    [RelayCommand]
    private async Task BrowseUsbAsync()
    {
        IReadOnlyList<RemovableDriveInfo> drives = await _removableStorageService.GetDrivesAsync();
        RemovableDriveInfo? firstAccessible =
            drives.FirstOrDefault(d => d.Folder is not null && d.IsAccessible)
            ?? drives.FirstOrDefault(d => d.Folder is not null);
        if (firstAccessible?.Folder is not null)
        {
            _navigationService.Navigate(
                typeof(FolderViewPageViewModel),
                new NavigationMetadata(typeof(VideosPageViewModel), new[] { firstAccessible.Folder }));
            return;
        }

        _navigationService.Navigate(
            typeof(FolderViewPageViewModel),
            new NavigationMetadata(typeof(VideosPageViewModel), "VideosLibrary"));
    }

    /// <summary>
    /// Navigates to the unified Network Hub.
    /// </summary>
    [RelayCommand]
    private void OpenNetwork()
    {
        _navigationService.Navigate(typeof(NetworkPageViewModel));
    }
}
