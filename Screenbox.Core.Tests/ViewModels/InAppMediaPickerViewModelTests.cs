using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

public sealed class InAppMediaPickerViewModelTests
{
    private static (
        InAppMediaPickerViewModel ViewModel,
        StubRemovableStorageService UsbService,
        StubNetworkSourceService NetworkService,
        LibraryContext LibraryContext) CreateViewModel()
    {
        var messenger = new StrongReferenceMessenger();
        var usbService = new StubRemovableStorageService();
        var networkService = new StubNetworkSourceService(messenger);
        var libraryContext = new LibraryContext();
        var playerContext = new PlayerContext();
        var filesService = new RecordingFilesService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), libraryContext);

        var vm = new InAppMediaPickerViewModel(
            usbService,
            networkService,
            libraryContext,
            playerContext,
            mediaFactory,
            NullLogger<InAppMediaPickerViewModel>.Instance,
            messenger);

        return (vm, usbService, networkService, libraryContext);
    }

    [Test]
    public async Task UsbBrowsing_DrillsIntoSubdirectories_SupportsNavigationAndMultiSelectAndOpenFolder()
    {
        using var fixture = new TestDirectoryFixture();
        string moviesDir = Path.Combine(fixture.DirectoryPath, "Movies");
        Directory.CreateDirectory(moviesDir);
        string video1 = Path.Combine(moviesDir, "alpha.mkv");
        string video2 = Path.Combine(moviesDir, "beta.mp4");
        string ignoredTxt = Path.Combine(moviesDir, "notes.txt");
        await File.WriteAllBytesAsync(video1, [0x01]);
        await File.WriteAllBytesAsync(video2, [0x02]);
        await File.WriteAllTextAsync(ignoredTxt, "ignore");

        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        StorageFolder rootFolder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);

        (InAppMediaPickerViewModel vm, StubRemovableStorageService usb, _, _) = await dispatcher.RunAsync(CreateViewModel);
        usb.Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("USB Media", rootFolder.Path, rootFolder, 2, IsAccessible: true)];

        await vm.InitializeAsync(new InAppPickerRequest(InAppPickerMode.OpenFiles, FilesHelpers.SupportedFormats, AllowMultiple: true));

        await Assert.That(vm.SelectedTab).IsEqualTo(InAppPickerSourceTab.UsbDevices);
        await Assert.That(vm.Entries).HasSingleItem();
        await Assert.That(vm.Entries[0].Name).IsEqualTo("USB Media");
        await Assert.That(vm.CanGoBack).IsFalse();

        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await Assert.That(vm.CanGoBack).IsTrue();
        await Assert.That(vm.Breadcrumbs).HasSingleItem();
        await Assert.That(vm.Breadcrumbs[0]).IsEqualTo("USB Media");
        await Assert.That(vm.Entries).HasSingleItem();
        await Assert.That(vm.Entries[0].Name).IsEqualTo("Movies");

        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await Assert.That(vm.Breadcrumbs.Count).IsEqualTo(2);
        await Assert.That(vm.Breadcrumbs[0]).IsEqualTo("USB Media");
        await Assert.That(vm.Breadcrumbs[1]).IsEqualTo("Movies");
        await Assert.That(vm.Entries.Count).IsEqualTo(2);
        await Assert.That(vm.Entries.Select(e => e.Name)).DoesNotContain("notes.txt");

        vm.SelectAllCommand.Execute(null);
        await Assert.That(vm.SelectedCount).IsEqualTo(2);
        await Assert.That(vm.CanConfirm).IsTrue();

        InAppPickerResult? multiResult = await vm.BuildResultAsync();
        await Assert.That(multiResult).IsNotNull();
        await Assert.That(multiResult!.Files.Count).IsEqualTo(2);

        await vm.GoToBreadcrumbCommand.ExecuteAsync(0);
        await Assert.That(vm.Breadcrumbs).HasSingleItem();
        await Assert.That(vm.Breadcrumbs[0]).IsEqualTo("USB Media");
        await Assert.That(vm.Entries).HasSingleItem();

        bool wentBack = await vm.GoBackAsync();
        await Assert.That(wentBack).IsTrue();
        await Assert.That(vm.CanGoBack).IsFalse();
        await Assert.That(vm.Entries[0].Name).IsEqualTo("USB Media");

        await vm.InitializeAsync(new InAppPickerRequest(InAppPickerMode.OpenFolder, Array.Empty<string>()));
        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await Assert.That(vm.CanSelectCurrentFolder).IsTrue();
        InAppPickerResult? folderResult = await vm.BuildResultAsync();
        await Assert.That(folderResult?.Folder?.Path).IsEqualTo(rootFolder.Path);
    }

    [Test]
    public async Task NetworkTab_SurfacesSavedPinnedAndDiscoveredSourcesAndBrowsesSubdirectories()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (InAppMediaPickerViewModel vm, _, StubNetworkSourceService network, _) = await dispatcher.RunAsync(CreateViewModel);
        NetworkSource pinnedNas = await network.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "nas-1",
            "Living Room NAS",
            NetworkProtocol.Smb,
            "192.168.1.50",
            "movies",
            null,
            null,
            null,
            IsPinned: true));

        network.DiscoveredServers =
        [
            new BrowseEntry(
                "Plex DLNA",
                "UPnP",
                BrowseEntryKind.Server,
                NetworkProtocol.Upnp,
                new Uri("http://192.168.1.60:32469/"),
                null,
                null,
                null,
                MediaPlaybackType.Unknown,
                IsPlayable: false,
                IsBrowsable: true)
        ];

        network.BrowseHandler = _ => NetworkBrowseResult.Success(
        (BrowseEntry[])[
            new BrowseEntry(
                "Feature.mkv",
                ".mkv",
                BrowseEntryKind.MediaFile,
                NetworkProtocol.Smb,
                new Uri("smb://192.168.1.50/movies/Feature.mkv"),
                null,
                null,
                pinnedNas.Id,
                MediaPlaybackType.Video,
                IsPlayable: true,
                IsBrowsable: false)
        ]);

        await vm.InitializeAsync(new InAppPickerRequest(
            InAppPickerMode.OpenFiles,
            FilesHelpers.SupportedFormats,
            AllowMultiple: false,
            InitialTab: InAppPickerSourceTab.Network));

        await Assert.That(vm.Entries.Count).IsEqualTo(2);
        await Assert.That(vm.Entries[0].Name).IsEqualTo("Living Room NAS");
        await Assert.That(vm.Entries[1].Name).IsEqualTo("Plex DLNA");

        bool confirmRaised = false;
        vm.ConfirmRequested += (_, _) => confirmRaised = true;

        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await Assert.That(network.BrowseCalls).HasSingleItem();
        await Assert.That(vm.Entries).HasSingleItem();
        await Assert.That(vm.Entries[0].Name).IsEqualTo("Feature.mkv");

        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await Assert.That(confirmRaised).IsTrue();

        InAppPickerResult? result = await vm.BuildResultAsync();
        await Assert.That(result?.NetworkEntries).HasSingleItem();
        await Assert.That(result!.NetworkEntries[0].Uri).IsEqualTo(new Uri("smb://192.168.1.50/movies/Feature.mkv"));
    }

    [Test]
    public async Task PickSubtitleAndImportPlaylist_FilterStrictlyToAllowedExtensions()
    {
        using var fixture = new TestDirectoryFixture();
        await File.WriteAllTextAsync(Path.Combine(fixture.DirectoryPath, "dialog.srt"), "1");
        await File.WriteAllTextAsync(Path.Combine(fixture.DirectoryPath, "styles.ass"), "1");
        await File.WriteAllBytesAsync(Path.Combine(fixture.DirectoryPath, "movie.mp4"), [0x01]);
        await File.WriteAllBytesAsync(Path.Combine(fixture.DirectoryPath, "song.mp3"), [0x02]);
        await File.WriteAllTextAsync(Path.Combine(fixture.DirectoryPath, "readme.txt"), "text");
        await File.WriteAllTextAsync(Path.Combine(fixture.DirectoryPath, "mix.m3u8"), "#EXTM3U");

        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        StorageFolder rootFolder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);

        (InAppMediaPickerViewModel vm, StubRemovableStorageService usb, StubNetworkSourceService network, _) = await dispatcher.RunAsync(CreateViewModel);
        usb.Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("USB", rootFolder.Path, rootFolder, 3, IsAccessible: true)];

        await vm.InitializeAsync(new InAppPickerRequest(
            InAppPickerMode.PickSubtitle,
            FilesHelpers.SupportedSubtitleFormats,
            AllowMultiple: false));
        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);

        string[] usbSubNames = vm.Entries.Select(e => e.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        await Assert.That(usbSubNames.Length).IsEqualTo(2);
        await Assert.That(usbSubNames[0]).IsEqualTo("dialog.srt");
        await Assert.That(usbSubNames[1]).IsEqualTo("styles.ass");

        await network.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "nas-sub",
            "NAS",
            NetworkProtocol.Smb,
            "192.168.1.20",
            "subs",
            null,
            null,
            null,
            IsPinned: false));

        network.BrowseHandler = _ => NetworkBrowseResult.Success(
        (BrowseEntry[])[
            new BrowseEntry("sub.vtt", ".vtt", BrowseEntryKind.MediaFile, NetworkProtocol.Smb, new Uri("smb://192.168.1.20/subs/sub.vtt"), null, null, "nas-sub", MediaPlaybackType.Unknown, false, false),
            new BrowseEntry("video.mkv", ".mkv", BrowseEntryKind.MediaFile, NetworkProtocol.Smb, new Uri("smb://192.168.1.20/subs/video.mkv"), null, null, "nas-sub", MediaPlaybackType.Video, true, false),
            new BrowseEntry("remote.m3u8", ".m3u8", BrowseEntryKind.Playlist, NetworkProtocol.Smb, new Uri("smb://192.168.1.20/subs/remote.m3u8"), null, null, "nas-sub", MediaPlaybackType.Playlist, true, false)
        ]);

        await vm.SelectTabCommand.ExecuteAsync(InAppPickerSourceTab.Network);
        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await Assert.That(vm.Entries).HasSingleItem();
        await Assert.That(vm.Entries[0].Name).IsEqualTo("sub.vtt");
        await Assert.That(network.BrowseExtensionCalls[^1]).IsSameReferenceAs(FilesHelpers.SupportedSubtitleFormats);

        await vm.InitializeAsync(new InAppPickerRequest(
            InAppPickerMode.ImportPlaylist,
            FilesHelpers.SupportedPlaylistFormats,
            AllowMultiple: false,
            InitialTab: InAppPickerSourceTab.UsbDevices));
        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await Assert.That(vm.Entries).HasSingleItem();
        await Assert.That(vm.Entries[0].Name).IsEqualTo("mix.m3u8");

        await vm.SelectTabCommand.ExecuteAsync(InAppPickerSourceTab.Network);
        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await Assert.That(vm.Entries).HasSingleItem();
        await Assert.That(vm.Entries[0].Name).IsEqualTo("remote.m3u8");
        await Assert.That(vm.Entries[0].IsEnabled).IsFalse();
        await Assert.That(vm.Entries[0].IsSelectable).IsFalse();
    }

    [Test]
    public async Task OpenFolderMode_WhenFocusedEntryIsChildSubfolder_BuildResultPrefersCurrentFolderAndRespectsExplicitOverride()
    {
        using var fixture = new TestDirectoryFixture();
        string childDir = Path.Combine(fixture.DirectoryPath, "ChildSubfolder");
        Directory.CreateDirectory(childDir);

        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        StorageFolder rootFolder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);

        (InAppMediaPickerViewModel vm, StubRemovableStorageService usb, StubNetworkSourceService network, _) = await dispatcher.RunAsync(CreateViewModel);
        usb.Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("USB Media", rootFolder.Path, rootFolder, 0, IsAccessible: true)];

        await vm.InitializeAsync(new InAppPickerRequest(InAppPickerMode.OpenFolder, Array.Empty<string>()));
        await dispatcher.RunAsync(() => vm.FocusedEntry = vm.Entries[0]);
        await Assert.That(vm.CanSelectCurrentFolder).IsFalse();
        await Assert.That(vm.CanConfirm).IsFalse();

        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await Assert.That(vm.CanSelectCurrentFolder).IsTrue();
        await Assert.That(vm.CanConfirm).IsTrue();
        await Assert.That(vm.Entries).HasSingleItem();
        InAppPickerEntry childEntry = vm.Entries[0];
        await Assert.That(childEntry.Name).IsEqualTo("ChildSubfolder");

        await dispatcher.RunAsync(() => vm.FocusedEntry = childEntry);

        InAppPickerResult? defaultResult = await vm.BuildResultAsync();
        await Assert.That(defaultResult?.Folder?.Path).IsEqualTo(rootFolder.Path);

        InAppPickerResult? preferCurrentResult = await vm.BuildResultAsync(preferCurrentFolder: true);
        await Assert.That(preferCurrentResult?.Folder?.Path).IsEqualTo(rootFolder.Path);

        InAppPickerResult? explicitOverrideResult = await vm.BuildResultAsync(overrideFolderEntry: childEntry);
        await Assert.That(explicitOverrideResult?.Folder?.Path).IsEqualTo(childDir);

        NetworkSource nas = await network.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "nas-folder",
            "NAS",
            NetworkProtocol.Smb,
            "192.168.1.90",
            "media",
            null,
            null,
            null,
            IsPinned: false));

        var childNetFolder = new BrowseEntry(
            "Series",
            null,
            BrowseEntryKind.Folder,
            NetworkProtocol.Smb,
            new Uri("smb://192.168.1.90/media/Series/"),
            null,
            null,
            nas.Id,
            MediaPlaybackType.Unknown,
            IsPlayable: false,
            IsBrowsable: true);
        var rootVideo = new BrowseEntry(
            "Pilot.mkv",
            ".mkv",
            BrowseEntryKind.MediaFile,
            NetworkProtocol.Smb,
            new Uri("smb://192.168.1.90/media/Pilot.mkv"),
            null,
            null,
            nas.Id,
            MediaPlaybackType.Video,
            IsPlayable: true,
            IsBrowsable: false);

        network.BrowseHandler = target =>
        {
            if (target.Uri?.AbsolutePath.EndsWith("/Series/", StringComparison.OrdinalIgnoreCase) == true)
            {
                return NetworkBrowseResult.Success((BrowseEntry[])[]);
            }

            return NetworkBrowseResult.Success((BrowseEntry[])[childNetFolder, rootVideo]);
        };

        await vm.SelectTabCommand.ExecuteAsync(InAppPickerSourceTab.Network);
        await Assert.That(vm.CanConfirm).IsFalse();
        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await Assert.That(vm.CanSelectCurrentFolder).IsTrue();
        await Assert.That(vm.Entries).HasSingleItem();
        InAppPickerEntry netChildEntry = vm.Entries[0];
        await dispatcher.RunAsync(() => vm.FocusedEntry = netChildEntry);

        InAppPickerResult? netDefaultResult = await vm.BuildResultAsync();
        await Assert.That(netDefaultResult?.NetworkFolder?.Uri).IsEqualTo(new Uri("smb://192.168.1.90/media"));

        InAppPickerResult? netPreferCurrentResult = await vm.BuildResultAsync(preferCurrentFolder: true);
        await Assert.That(netPreferCurrentResult?.NetworkFolder?.Uri).IsEqualTo(new Uri("smb://192.168.1.90/media"));

        InAppPickerResult? netOverrideResult = await vm.BuildResultAsync(overrideFolderEntry: netChildEntry);
        await Assert.That(netOverrideResult?.NetworkFolder?.Uri).IsEqualTo(new Uri("smb://192.168.1.90/media/Series/"));
    }

    [Test]
    public async Task LibraryTab_OpenFilesMode_ExposesCategoryEnumWithoutHardcodedEnglishName()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (InAppMediaPickerViewModel vm, _, _, LibraryContext libraryContext) = await dispatcher.RunAsync(CreateViewModel);
        var media = new MediaViewModel(new UriMediaSource(new Uri("https://example.com/clip.mp4"))) { Name = "Clip" };
        libraryContext.Videos = new VideosLibrary((MediaViewModel[])[media]);

        await vm.InitializeAsync(new InAppPickerRequest(
            InAppPickerMode.OpenFiles,
            FilesHelpers.SupportedFormats,
            AllowMultiple: false,
            InitialTab: InAppPickerSourceTab.Library));

        await Assert.That(vm.Entries).HasSingleItem();
        await Assert.That(vm.Entries[0].LibraryCategory).IsEqualTo(InAppPickerLibraryCategory.Videos);
        await Assert.That(vm.Entries[0].Name).IsEqualTo(string.Empty);

        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await Assert.That(vm.BreadcrumbCategories).HasSingleItem();
        await Assert.That(vm.BreadcrumbCategories[0]).IsEqualTo(InAppPickerLibraryCategory.Videos);
        await Assert.That(vm.Entries).HasSingleItem();
        await Assert.That(vm.Entries[0].MediaItem).IsSameReferenceAs(media);
    }

    [Test]
    public async Task NetworkError_TabSwitchCancellation_AndInaccessibleOpenFolder_HandleSafely()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (InAppMediaPickerViewModel vm, StubRemovableStorageService usb, StubNetworkSourceService network, LibraryContext libraryContext) =
            await dispatcher.RunAsync(CreateViewModel);

        usb.Drives = (RemovableDriveInfo[])
        [
            new RemovableDriveInfo("Locked USB", @"E:\", Folder: null, SupportedItemCount: 0, IsAccessible: false)
        ];

        await vm.InitializeAsync(new InAppPickerRequest(
            InAppPickerMode.OpenFolder,
            Array.Empty<string>(),
            AllowMultiple: false,
            InitialTab: InAppPickerSourceTab.UsbDevices));

        await Assert.That(vm.ShowUsbPermissionGuidance).IsTrue();
        await Assert.That(vm.Entries).IsEmpty();
        await Assert.That(vm.CanSelectCurrentFolder).IsFalse();
        await Assert.That(vm.CanConfirm).IsFalse();
        await Assert.That(await vm.BuildResultAsync()).IsNull();

        NetworkSource failingSource = await network.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "nas-fail",
            "Unreachable NAS",
            NetworkProtocol.Smb,
            "192.168.1.99",
            "videos",
            null,
            null,
            null,
            IsPinned: false));

        network.BrowseHandler = _ => NetworkBrowseResult.Failure(NetworkBrowseErrorKind.Unreachable, "Host unreachable");

        await vm.InitializeAsync(new InAppPickerRequest(
            InAppPickerMode.OpenFiles,
            FilesHelpers.SupportedFormats,
            AllowMultiple: false,
            InitialTab: InAppPickerSourceTab.Network));

        await Assert.That(vm.Entries).HasSingleItem();
        await vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);

        await Assert.That(vm.HasError).IsTrue();
        await Assert.That(vm.ErrorMessage).IsEqualTo("Host unreachable");
        await Assert.That(vm.IsEmpty).IsFalse();

        var browseStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var browseCanceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        network.AsyncBrowseHandler = async (_, token) =>
        {
            browseStarted.TrySetResult();
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10), token);
            }
            catch (OperationCanceledException)
            {
                browseCanceled.TrySetResult();
                throw;
            }

            return NetworkBrowseResult.Success(
            (BrowseEntry[])[
                new BrowseEntry("stale.mkv", ".mkv", BrowseEntryKind.MediaFile, NetworkProtocol.Smb, new Uri("smb://192.168.1.99/videos/stale.mkv"), null, null, failingSource.Id, MediaPlaybackType.Video, true, false)
            ]);
        };

        var libraryMedia = new MediaViewModel(new UriMediaSource(new Uri("https://example.com/lib.mp4"))) { Name = "Library Clip" };
        libraryContext.Videos = new VideosLibrary((MediaViewModel[])[libraryMedia]);

        await vm.SelectTabCommand.ExecuteAsync(InAppPickerSourceTab.Network);
        Task inFlightBrowse = vm.ActivateEntryCommand.ExecuteAsync(vm.Entries[0]);
        await browseStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await vm.SelectTabCommand.ExecuteAsync(InAppPickerSourceTab.Library);
        await browseCanceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await inFlightBrowse;

        await Assert.That(vm.SelectedTab).IsEqualTo(InAppPickerSourceTab.Library);
        await Assert.That(vm.IsLoading).IsFalse();
        await Assert.That(vm.HasError).IsFalse();
        await Assert.That(vm.Entries).HasSingleItem();
        await Assert.That(vm.Entries[0].LibraryCategory).IsEqualTo(InAppPickerLibraryCategory.Videos);
    }
}
