using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class MusicPageViewModelTests
{
    private static MediaViewModel CreateSong(string name) =>
        new(new UriMediaSource(new Uri($"https://example.com/{Uri.EscapeDataString(name)}.mp3"))) { Name = name };

    private static (
        MusicPageViewModel ViewModel,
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
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo, messenger)
        {
            UseTenFootUi = useTenFoot
        };
        var navigationService = new RecordingNavigationService();
        var removableStorage = new StubRemovableStorageService();
        var vm = new MusicPageViewModel(
            libraryContext,
            generalSettings,
            platformInfo,
            navigationService,
            removableStorage,
            messenger);

        return (vm, libraryContext, generalSettings, navigationService, removableStorage);
    }

    [Test]
    public async Task InitialState_HasContentTrueAndLibraryNotLoaded()
    {
        (MusicPageViewModel vm, _, _, _, _) = CreateViewModel();

        try
        {
            await Assert.That(vm.HasContent).IsTrue();
            await Assert.That(vm.LibraryLoaded).IsFalse();
            await Assert.That(vm.AddFolderCommand.CanExecute(null)).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task UpdateSongs_ReflectsSongCountAndIsLoadingMusic()
    {
        (MusicPageViewModel vm, LibraryContext libraryContext, _, _, _) = CreateViewModel();

        try
        {
            libraryContext.IsLoadingMusic = false;
            libraryContext.Music = MusicLibrary.Empty;
            vm.UpdateSongs();
            await Assert.That(vm.HasContent).IsFalse();

            libraryContext.IsLoadingMusic = true;
            vm.UpdateSongs();
            await Assert.That(vm.HasContent).IsTrue();

            var isolatedMessenger = new StrongReferenceMessenger();
            libraryContext.IsLoadingMusic = false;
            libraryContext.Music = new MusicLibrary(
                (MediaViewModel[])[CreateSong("Track 1")],
                new Dictionary<string, AlbumViewModel>(),
                new Dictionary<string, ArtistViewModel>(),
                [],
                new AlbumViewModel(string.Empty, string.Empty, isolatedMessenger),
                new ArtistViewModel(string.Empty, isolatedMessenger));
            vm.UpdateSongs();
            await Assert.That(vm.HasContent).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task EmptyXboxOrTenFoot_ExposesUsbAndNetworkActionsAndRoutesSafely()
    {
        (MusicPageViewModel vm, LibraryContext libraryContext, _, RecordingNavigationService nav, StubRemovableStorageService usb) =
            CreateViewModel(isXbox: true, useTenFoot: true);

        try
        {
            libraryContext.IsLoadingMusic = false;
            libraryContext.Music = MusicLibrary.Empty;
            vm.UpdateSongs();

            await Assert.That(vm.HasContent).IsFalse();
            await Assert.That(vm.LibraryLoaded).IsFalse();
            await Assert.That(vm.ShowXboxOrTenFootActions).IsTrue();
            await Assert.That(vm.AddFolderCommand.CanExecute(null)).IsFalse();

            await vm.BrowseUsbCommand.ExecuteAsync(null);
            await Assert.That(nav.NavigateCalls).HasSingleItem();
            await Assert.That(nav.NavigateCalls[0].ViewModelType).IsEqualTo(typeof(HomePageViewModel));

            using var fixture = new TestDirectoryFixture();
            StorageFolder driveFolder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
            usb.Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("USB Music", driveFolder.Path, driveFolder, 5)];

            await vm.BrowseUsbCommand.ExecuteAsync(null);
            await Assert.That(nav.NavigateCalls.Count).IsEqualTo(2);
            await Assert.That(nav.NavigateCalls[1].ViewModelType).IsEqualTo(typeof(FolderViewPageViewModel));
            NavigationMetadata? meta = nav.NavigateCalls[1].Parameter as NavigationMetadata;
            await Assert.That(meta).IsNotNull();
            await Assert.That(meta!.RootViewModelType).IsEqualTo(typeof(MusicPageViewModel));

            vm.OpenNetworkCommand.Execute(null);
            await Assert.That(nav.NavigateCalls.Count).IsEqualTo(3);
            await Assert.That(nav.NavigateCalls[2].ViewModelType).IsEqualTo(typeof(NetworkPageViewModel));
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task BrowseUsbCommand_PrefersAccessibleDriveOverInaccessibleDrive()
    {
        var messenger = new StrongReferenceMessenger();
        (MusicPageViewModel vm, _, _, RecordingNavigationService nav, StubRemovableStorageService usb) =
            CreateViewModel(isXbox: true, useTenFoot: true, messenger: messenger);

        using var inaccessibleFixture = new TestDirectoryFixture();
        using var accessibleFixture = new TestDirectoryFixture();
        StorageFolder inaccessibleFolder = await StorageFolder.GetFolderFromPathAsync(inaccessibleFixture.DirectoryPath);
        StorageFolder accessibleFolder = await StorageFolder.GetFolderFromPathAsync(accessibleFixture.DirectoryPath);

        usb.Drives = (RemovableDriveInfo[])
        [
            new RemovableDriveInfo("Blocked USB", inaccessibleFolder.Path, inaccessibleFolder, null, IsAccessible: false),
            new RemovableDriveInfo("Music USB", accessibleFolder.Path, accessibleFolder, 6, IsAccessible: true)
        ];

        await vm.BrowseUsbCommand.ExecuteAsync(null);
        await Assert.That(nav.NavigateCalls).HasSingleItem();
        NavigationMetadata? meta = nav.NavigateCalls[0].Parameter as NavigationMetadata;
        await Assert.That(meta).IsNotNull();
        var folders = (StorageFolder[])meta!.Parameter!;
        await Assert.That(folders[0].Path).IsEqualTo(accessibleFolder.Path);
    }

    [Test]
    public async Task MusicPageViewModel_DoesNotLeakOnGeneralSettings_AndReactsToTenFootToggle()
    {
        var messenger = new WeakReferenceMessenger();
        var libraryContext = new LibraryContext();
        var platformInfo = new StubPlatformInfoService(isXbox: false);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo, messenger);
        var navigationService = new RecordingNavigationService();
        var removableStorage = new StubRemovableStorageService();

        WeakReference<MusicPageViewModel> weakVm = CreateWeakMusicViewModel(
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
        var liveVm = new MusicPageViewModel(
            libraryContext,
            generalSettings,
            platformInfo,
            navigationService,
            removableStorage,
            messenger);
        await Assert.That(liveVm.IsTenFootEnabled).IsFalse();

        generalSettings.UseTenFootUi = true;
        await Assert.That(liveVm.IsTenFootEnabled).IsTrue();

        generalSettings.UseTenFootUi = false;
        await Assert.That(liveVm.IsTenFootEnabled).IsFalse();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<MusicPageViewModel> CreateWeakMusicViewModel(
        LibraryContext libraryContext,
        GeneralSettingsContext generalSettings,
        IPlatformInfoService platformInfo,
        INavigationService navigationService,
        IRemovableStorageService removableStorage,
        IMessenger messenger)
    {
        var vm = new MusicPageViewModel(
            libraryContext,
            generalSettings,
            platformInfo,
            navigationService,
            removableStorage,
            messenger);
        return new WeakReference<MusicPageViewModel>(vm);
    }
}
