using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.System;

namespace Screenbox.Core.ViewModels;

public sealed partial class MusicPageViewModel : ObservableRecipient,
    IRecipient<PropertyChangedMessage<MusicLibrary>>,
    IRecipient<TenFootModeChangedMessage>
{
    [ObservableProperty] public partial bool HasContent { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowXboxOrTenFootActions))]
    public partial bool IsTenFootEnabled { get; set; }

    /// <summary>Gets a value indicating whether the Music library is available, used to enable the add-folder command.</summary>
    public bool LibraryLoaded => !_platformInfo.IsXbox && _libraryContext.MusicStorageLibrary != null;

    /// <summary>Gets a value indicating whether Xbox/10-foot empty-state actions should be displayed.</summary>
    public bool ShowXboxOrTenFootActions => _platformInfo.IsXbox || IsTenFootEnabled;

    private readonly LibraryContext _libraryContext;
    private readonly GeneralSettingsContext _generalSettings;
    private readonly IPlatformInfoService _platformInfo;
    private readonly INavigationService _navigationService;
    private readonly IRemovableStorageService _removableStorageService;
    private readonly DispatcherQueue _dispatcherQueue;

    public MusicPageViewModel(
        LibraryContext libraryContext,
        GeneralSettingsContext generalSettings,
        IPlatformInfoService platformInfo,
        INavigationService navigationService,
        IRemovableStorageService removableStorageService,
        IMessenger? messenger = null)
        : base(messenger ?? WeakReferenceMessenger.Default)
    {
        _libraryContext = libraryContext;
        _generalSettings = generalSettings;
        _platformInfo = platformInfo;
        _navigationService = navigationService;
        _removableStorageService = removableStorageService;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        HasContent = true;
        IsTenFootEnabled = _generalSettings.UseTenFootUi;

        Messenger.Register<PropertyChangedMessage<MusicLibrary>>(this);
        Messenger.Register<TenFootModeChangedMessage>(this);
    }

    public void Receive(PropertyChangedMessage<MusicLibrary> message)
    {
        _dispatcherQueue.TryEnqueue(UpdateSongs);
    }

    public void Receive(TenFootModeChangedMessage message)
    {
        _dispatcherQueue.TryExecuteOrEnqueue(() => IsTenFootEnabled = message.IsTenFootEnabled);
    }

    public void UpdateSongs()
    {
        HasContent = _libraryContext.Music.Songs.Count > 0 || _libraryContext.IsLoadingMusic;
        OnPropertyChanged(nameof(LibraryLoaded));
        AddFolderCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Requests adding a new folder to the Music library.
    /// </summary>
    [RelayCommand(CanExecute = nameof(LibraryLoaded))]
    private async Task AddFolderAsync()
    {
        if (_platformInfo.IsXbox) return;

        try
        {
            if (_libraryContext.MusicStorageLibrary is { } library)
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
    /// Navigates to connected USB storage or back to the Home media hub when no drives are present.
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
                new NavigationMetadata(typeof(MusicPageViewModel), new[] { firstAccessible.Folder }));
            return;
        }

        _navigationService.Navigate(typeof(HomePageViewModel));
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
