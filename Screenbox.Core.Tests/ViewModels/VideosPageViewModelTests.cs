using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class VideosPageViewModelTests
{
    private static MediaViewModel CreateVideo(string name) =>
        new(new UriMediaSource(new Uri($"https://example.com/{Uri.EscapeDataString(name)}.mp4"))) { Name = name };

    private static (
        VideosPageViewModel ViewModel,
        LibraryContext LibraryContext,
        GeneralSettingsContext GeneralSettings,
        RecordingNavigationService NavigationService,
        StubRemovableStorageService RemovableStorage) CreateViewModel(
        bool isXbox = false,
        bool useTenFoot = false,
        IMessenger? messenger = null)
    {
        var libraryContext = new LibraryContext();
        var platformInfo = new StubPlatformInfoService(isXbox);
        var settingsStorage = new MemorySettingsStorage();
        var generalSettings = new GeneralSettingsContext(settingsStorage, platformInfo, messenger)
        {
            UseTenFootUi = useTenFoot
        };
        var navigationService = new RecordingNavigationService();
        var removableStorage = new StubRemovableStorageService();
        var vm = new VideosPageViewModel(
            libraryContext,
            generalSettings,
            platformInfo,
            navigationService,
            removableStorage,
            NullLogger<VideosPageViewModel>.Instance,
            messenger);

        return (vm, libraryContext, generalSettings, navigationService, removableStorage);
    }

    [Test]
    public async Task InitialState_HasVideosTrueAndHasLibraryFalse()
    {
        (VideosPageViewModel vm, _, _, _, _) = CreateViewModel();

        try
        {
            await Assert.That(vm.HasVideos).IsTrue();
            await Assert.That(vm.HasLibrary).IsFalse();
            await Assert.That(vm.AddFolderCommand.CanExecute(null)).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task UpdateVideos_WithPopulatedBreadcrumbs_UpdatesHasVideosSafely()
    {
        (VideosPageViewModel vm, LibraryContext libraryContext, _, _, _) = CreateViewModel();
        vm.Breadcrumbs = (string[])["Videos"];

        try
        {
            libraryContext.Videos = VideosLibrary.Empty;
            vm.UpdateVideos();
            await Assert.That(vm.HasVideos).IsFalse();
            await Assert.That(vm.HasLibrary).IsFalse();
            await Assert.That(vm.ShouldCollapseLibraryTabs).IsTrue();
            await Assert.That(vm.AddFolderCommand.CanExecute(null)).IsFalse();

            libraryContext.Videos = new VideosLibrary((MediaViewModel[])[CreateVideo("Movie 1")]);
            vm.UpdateVideos();
            await Assert.That(vm.HasVideos).IsTrue();
            await Assert.That(vm.ShouldCollapseLibraryTabs).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task EmptyXboxOrTenFoot_KeepsTabsVisibleAndRoutesUsbAndNetworkActions()
    {
        (VideosPageViewModel vm, LibraryContext libraryContext, _, RecordingNavigationService nav, StubRemovableStorageService usb) =
            CreateViewModel(isXbox: true, useTenFoot: true);
        vm.Breadcrumbs = (string[])["RemovableDevices"];

        try
        {
            libraryContext.Videos = VideosLibrary.Empty;
            vm.UpdateVideos();

            await Assert.That(vm.HasVideos).IsFalse();
            await Assert.That(vm.HasLibrary).IsFalse();
            await Assert.That(vm.ShowXboxOrTenFootActions).IsTrue();
            await Assert.That(vm.ShouldCollapseLibraryTabs).IsFalse();
            await Assert.That(vm.ShowEmptyVideosOverlay).IsFalse();
            vm.IsAllVideosTabSelected = true;
            await Assert.That(vm.ShowEmptyVideosOverlay).IsTrue();
            await Assert.That(vm.AddFolderCommand.CanExecute(null)).IsFalse();

            using var fixture = new TestDirectoryFixture();
            StorageFolder driveFolder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
            usb.Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("USB Drive", driveFolder.Path, driveFolder, 2)];

            await vm.BrowseUsbCommand.ExecuteAsync(null);
            await Assert.That(nav.NavigateCalls).HasSingleItem();
            await Assert.That(nav.NavigateCalls[0].ViewModelType).IsEqualTo(typeof(FolderViewPageViewModel));
            NavigationMetadata? meta = nav.NavigateCalls[0].Parameter as NavigationMetadata;
            await Assert.That(meta).IsNotNull();
            await Assert.That(meta!.RootViewModelType).IsEqualTo(typeof(VideosPageViewModel));

            vm.OpenNetworkCommand.Execute(null);
            await Assert.That(nav.NavigateCalls.Count).IsEqualTo(2);
            await Assert.That(nav.NavigateCalls[1].ViewModelType).IsEqualTo(typeof(NetworkPageViewModel));
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task ShowBreadcrumbs_TracksTabAndEmptyStatesWithoutCollision()
    {
        var messenger = new StrongReferenceMessenger();
        (VideosPageViewModel vm, LibraryContext libraryContext, _, _, _) =
            CreateViewModel(isXbox: false, useTenFoot: false, messenger: messenger);
        (VideosPageViewModel xboxVm, LibraryContext xboxLib, _, _, _) =
            CreateViewModel(isXbox: true, useTenFoot: true, messenger: messenger);

        await Assert.That(vm.ShowBreadcrumbs).IsTrue();

        vm.IsAllVideosTabSelected = true;
        await Assert.That(vm.ShowBreadcrumbs).IsFalse();

        libraryContext.Videos = VideosLibrary.Empty;
        vm.UpdateVideos();
        await Assert.That(vm.ShowEmptyVideosOverlay).IsTrue();
        await Assert.That(vm.ShowBreadcrumbs).IsFalse();

        libraryContext.Videos = new VideosLibrary((MediaViewModel[])[CreateVideo("Movie 1")]);
        vm.UpdateVideos();
        await Assert.That(vm.ShowEmptyVideosOverlay).IsFalse();
        await Assert.That(vm.IsAllVideosTabSelected).IsTrue();
        await Assert.That(vm.ShowBreadcrumbs).IsFalse();

        vm.IsAllVideosTabSelected = false;
        await Assert.That(vm.ShowBreadcrumbs).IsTrue();

        xboxLib.Videos = VideosLibrary.Empty;
        xboxVm.UpdateVideos();
        await Assert.That(xboxVm.ShowEmptyVideosOverlay).IsFalse();
        await Assert.That(xboxVm.ShowBreadcrumbs).IsTrue();

        xboxVm.IsAllVideosTabSelected = true;
        await Assert.That(xboxVm.ShowEmptyVideosOverlay).IsTrue();
        await Assert.That(xboxVm.ShowBreadcrumbs).IsFalse();
    }

    [Test]
    public async Task BrowseUsbCommand_PrefersAccessibleDriveOverInaccessibleDrive()
    {
        var messenger = new StrongReferenceMessenger();
        (VideosPageViewModel vm, _, _, RecordingNavigationService nav, StubRemovableStorageService usb) =
            CreateViewModel(isXbox: true, useTenFoot: true, messenger: messenger);

        using var inaccessibleFixture = new TestDirectoryFixture();
        using var accessibleFixture = new TestDirectoryFixture();
        StorageFolder inaccessibleFolder = await StorageFolder.GetFolderFromPathAsync(inaccessibleFixture.DirectoryPath);
        StorageFolder accessibleFolder = await StorageFolder.GetFolderFromPathAsync(accessibleFixture.DirectoryPath);

        usb.Drives = (RemovableDriveInfo[])
        [
            new RemovableDriveInfo("Blocked USB", inaccessibleFolder.Path, inaccessibleFolder, null, IsAccessible: false),
            new RemovableDriveInfo("Movies USB", accessibleFolder.Path, accessibleFolder, 3, IsAccessible: true)
        ];

        await vm.BrowseUsbCommand.ExecuteAsync(null);
        await Assert.That(nav.NavigateCalls).HasSingleItem();
        NavigationMetadata? meta = nav.NavigateCalls[0].Parameter as NavigationMetadata;
        await Assert.That(meta).IsNotNull();
        var folders = (StorageFolder[])meta!.Parameter!;
        await Assert.That(folders[0].Path).IsEqualTo(accessibleFolder.Path);
    }

    [Test]
    public async Task VideosPageViewModel_DoesNotLeakOnGeneralSettings_AndReactsToTenFootToggle()
    {
        var messenger = new WeakReferenceMessenger();
        var libraryContext = new LibraryContext();
        var platformInfo = new StubPlatformInfoService(isXbox: false);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo, messenger);
        var navigationService = new RecordingNavigationService();
        var removableStorage = new StubRemovableStorageService();

        WeakReference<VideosPageViewModel> weakVm = CreateWeakVideosViewModel(
            libraryContext,
            generalSettings,
            platformInfo,
            navigationService,
            removableStorage,
            messenger);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        await Assert.That(weakVm.TryGetTarget(out _)).IsFalse();

        DispatcherQueueTestHelper.EnsureDispatcherQueue();
        var liveVm = new VideosPageViewModel(
            libraryContext,
            generalSettings,
            platformInfo,
            navigationService,
            removableStorage,
            NullLogger<VideosPageViewModel>.Instance,
            messenger);
        await Assert.That(liveVm.IsTenFootEnabled).IsFalse();

        generalSettings.UseTenFootUi = true;
        await Assert.That(liveVm.IsTenFootEnabled).IsTrue();

        generalSettings.UseTenFootUi = false;
        await Assert.That(liveVm.IsTenFootEnabled).IsFalse();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<VideosPageViewModel> CreateWeakVideosViewModel(
        LibraryContext libraryContext,
        GeneralSettingsContext generalSettings,
        IPlatformInfoService platformInfo,
        INavigationService navigationService,
        IRemovableStorageService removableStorage,
        IMessenger messenger)
    {
        var vm = new VideosPageViewModel(
            libraryContext,
            generalSettings,
            platformInfo,
            navigationService,
            removableStorage,
            NullLogger<VideosPageViewModel>.Instance,
            messenger);
        return new WeakReference<VideosPageViewModel>(vm);
    }
}
