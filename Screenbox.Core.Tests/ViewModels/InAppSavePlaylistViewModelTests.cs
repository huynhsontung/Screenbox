using System;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

public sealed class InAppSavePlaylistViewModelTests
{
    private static (InAppSavePlaylistViewModel ViewModel, StubRemovableStorageService UsbService) CreateViewModel(bool isXbox = false)
    {
        var usbService = new StubRemovableStorageService();
        var libraryContext = new LibraryContext();
        var platformInfo = new StubPlatformInfoService(isXbox);
        var vm = new InAppSavePlaylistViewModel(
            usbService,
            libraryContext,
            platformInfo,
            NullLogger<InAppSavePlaylistViewModel>.Instance,
            new StrongReferenceMessenger());
        return (vm, usbService);
    }

    [Test]
    public async Task NormalizeAndValidateFileName_ValidatesReservedInvalidAndAppendsExtension()
    {
        (SavePlaylistErrorKind emptyErr, _) = InAppSavePlaylistViewModel.NormalizeAndValidateFileName("   ");
        await Assert.That(emptyErr).IsEqualTo(SavePlaylistErrorKind.EmptyFileName);

        foreach (string badName in new[]
        {
            "bad:name",
            "wild*card",
            "sub/folder",
            "back\\slash",
            "CON",
            "nul.m3u8",
            "NUL.txt",
            "CON.mp4",
            "COM1.bak",
            "LPT9.anything",
            "NUL .txt",
            "trailing.",
            ".m3u8"
        })
        {
            (SavePlaylistErrorKind invalidErr, _) = InAppSavePlaylistViewModel.NormalizeAndValidateFileName(badName);
            await Assert.That(invalidErr).IsEqualTo(SavePlaylistErrorKind.InvalidFileName);
        }

        (SavePlaylistErrorKind ok1, string normalized1) = InAppSavePlaylistViewModel.NormalizeAndValidateFileName("  Road Trip  ");
        await Assert.That(ok1).IsEqualTo(SavePlaylistErrorKind.None);
        await Assert.That(normalized1).IsEqualTo("Road Trip.m3u8");

        (SavePlaylistErrorKind ok2, string normalized2) = InAppSavePlaylistViewModel.NormalizeAndValidateFileName("Classic.m3u");
        await Assert.That(ok2).IsEqualTo(SavePlaylistErrorKind.None);
        await Assert.That(normalized2).IsEqualTo("Classic.m3u");
    }

    [Test]
    public async Task SavePlaylist_DetectsCollisionsAndHandlesReadOnlyTargetGracefully()
    {
        using var fixture = new TestDirectoryFixture();
        string subDir = Path.Combine(fixture.DirectoryPath, "Playlists");
        Directory.CreateDirectory(subDir);
        string existingFilePath = Path.Combine(subDir, "LockedMix.m3u8");
        await File.WriteAllTextAsync(existingFilePath, "#EXTM3U");
        File.SetAttributes(existingFilePath, System.IO.FileAttributes.ReadOnly);

        try
        {
            await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
            StorageFolder rootFolder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
            (InAppSavePlaylistViewModel vm, StubRemovableStorageService usb) = await dispatcher.RunAsync(() => CreateViewModel());
            usb.Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("USB Drive", rootFolder.Path, rootFolder, 0, IsAccessible: true)];

            await vm.InitializeAsync(new InAppPickerRequest(
                InAppPickerMode.ExportPlaylist,
                (string[])[".m3u8"],
                SuggestedFileName: "LockedMix"));

            await Assert.That(vm.HasWritableTargets).IsTrue();
            await Assert.That(vm.Folders).HasSingleItem();
            await Assert.That(vm.FileAlreadyExists).IsFalse();

            await vm.OpenFolderCommand.ExecuteAsync(vm.Folders[0]);
            await Assert.That(vm.CurrentFolder?.Path).IsEqualTo(rootFolder.Path);
            await Assert.That(vm.Folders).HasSingleItem();
            await Assert.That(vm.Folders[0].Name).IsEqualTo("Playlists");

            await vm.OpenFolderCommand.ExecuteAsync(vm.Folders[0]);
            await Assert.That(vm.Breadcrumbs.Count).IsEqualTo(2);
            await Assert.That(vm.Breadcrumbs[0]).IsEqualTo("USB Drive");
            await Assert.That(vm.Breadcrumbs[1]).IsEqualTo("Playlists");
            await Assert.That(vm.FileAlreadyExists).IsTrue();

            InAppPickerResult? readOnlyResult = await vm.TryCreateSaveResultAsync();
            await Assert.That(readOnlyResult).IsNull();
            await Assert.That(vm.HasError).IsTrue();
            await Assert.That(vm.ErrorKind).IsEqualTo(SavePlaylistErrorKind.ReadOnlyOrAccessDenied);

            await dispatcher.RunAsync(() => vm.FileName = "FreshMix");
            await Assert.That(vm.HasError).IsFalse();
            await vm.CheckCollisionAsync();
            await Assert.That(vm.FileAlreadyExists).IsFalse();

            InAppPickerResult? validResult = await vm.TryCreateSaveResultAsync();
            await Assert.That(validResult).IsNotNull();
            await Assert.That(validResult!.ExportFileName).IsEqualTo("FreshMix.m3u8");
            await Assert.That(validResult.SaveFile).IsNotNull();
            await Assert.That(File.Exists(Path.Combine(subDir, "FreshMix.m3u8"))).IsTrue();
        }
        finally
        {
            if (File.Exists(existingFilePath))
            {
                File.SetAttributes(existingFilePath, System.IO.FileAttributes.Normal);
            }
        }
    }

    [Test]
    public async Task CheckCollisionAsync_ConcurrentProbes_LatestInputWins()
    {
        using var fixture = new TestDirectoryFixture();
        await File.WriteAllTextAsync(Path.Combine(fixture.DirectoryPath, "Existing.m3u8"), "#EXTM3U");

        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        StorageFolder rootFolder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
        (InAppSavePlaylistViewModel vm, StubRemovableStorageService usb) = await dispatcher.RunAsync(() => CreateViewModel(isXbox: true));
        usb.Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("USB", rootFolder.Path, rootFolder, 1, IsAccessible: true)];

        await vm.InitializeAsync(new InAppPickerRequest(
            InAppPickerMode.ExportPlaylist,
            (string[])[".m3u8"],
            SuggestedFileName: "Existing"));

        await dispatcher.RunAsync(() => vm.FileName = "Existing");
        Task firstProbe = vm.CheckCollisionAsync();
        await dispatcher.RunAsync(() => vm.FileName = "NonExisting");
        Task secondProbe = vm.CheckCollisionAsync();

        await Task.WhenAll(firstProbe, secondProbe);
        await Assert.That(vm.FileAlreadyExists).IsFalse();

        await dispatcher.RunAsync(() => vm.FileName = "NonExisting");
        Task staleClearProbe = vm.CheckCollisionAsync();
        await dispatcher.RunAsync(() => vm.FileName = "Existing");
        Task latestExistProbe = vm.CheckCollisionAsync();

        await Task.WhenAll(staleClearProbe, latestExistProbe);
        await Assert.That(vm.FileAlreadyExists).IsTrue();
    }

    [Test]
    public async Task InitializeAsync_OnXbox_DoesNotThrowWithInjectedPlatformInfo()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (InAppSavePlaylistViewModel xboxVm, _) = await dispatcher.RunAsync(() => CreateViewModel(isXbox: true));
        await xboxVm.InitializeAsync(new InAppPickerRequest(InAppPickerMode.ExportPlaylist, (string[])[".m3u8"]));
        await Assert.That(xboxVm.HasWritableTargets).IsFalse();
        await Assert.That(xboxVm.Folders).IsEmpty();
    }
}
