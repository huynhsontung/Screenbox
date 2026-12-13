using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class SettingsPageViewModelTests
{
    private static (SettingsPageViewModel ViewModel, PlayerSettingsContext PlayerSettings, RecordingFilesService FilesService) CreateViewModel(bool isXbox = false)
    {
        var storage = new MemorySettingsStorage();
        var platformInfo = new StubPlatformInfoService(isXbox);
        var playerSettings = new PlayerSettingsContext(storage);
        var librarySettings = new LibrarySettingsContext(storage);
        var playbackSettings = new PlaybackSettingsContext(storage);
        var generalSettings = new GeneralSettingsContext(storage, platformInfo);
        var filesService = new RecordingFilesService();
        var vm = new SettingsPageViewModel(
            playerSettings,
            librarySettings,
            playbackSettings,
            generalSettings,
            filesService,
            platformInfo,
            new LibraryContext(),
            new StubLibraryCoordinator(),
            new StubRecentMediaCoordinator(),
            new StubPlaybackProgressTracker(),
            NullLogger<SettingsPageViewModel>.Instance);

        return (vm, playerSettings, filesService);
    }

    [Test]
    public async Task VideoUpscaling_UpdatesPlayerSettingsAndSetsIsRelaunchRequired()
    {
        (SettingsPageViewModel vm, PlayerSettingsContext playerSettings, _) = CreateViewModel();

        try
        {
            await Assert.That(vm.IsRelaunchRequired).IsFalse();

            vm.VideoUpscaling = (int)VideoUpscaleOption.Super;

            await Assert.That(playerSettings.VideoUpscale).IsEqualTo(VideoUpscaleOption.Super);
            await Assert.That(vm.IsRelaunchRequired).IsTrue();

            vm.VideoUpscaling = (int)VideoUpscaleOption.Linear;
            await Assert.That(playerSettings.VideoUpscale).IsEqualTo(VideoUpscaleOption.Linear);
            await Assert.That(vm.IsRelaunchRequired).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task GlobalArguments_SanitizesInvalidTokensAndPersists()
    {
        (SettingsPageViewModel vm, PlayerSettingsContext playerSettings, _) = CreateViewModel();

        try
        {
            vm.GlobalArguments = "invalid -v --network-caching=1000 -- trailing";

            await Assert.That(vm.GlobalArguments).IsEqualTo("-v --network-caching=1000");
            await Assert.That(playerSettings.GlobalArguments).IsEqualTo("-v --network-caching=1000");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task ChangeFrameCaptureLocationCommand_CancelNoOps_ValidFolderUpdatesToken()
    {
        (SettingsPageViewModel vm, PlayerSettingsContext playerSettings, RecordingFilesService filesService) = CreateViewModel();
        filesService.SetFrameCaptureFolderToken = "new-capture-token";

        using var fixture = new TestDirectoryFixture();
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);

        try
        {
            filesService.PickFolderResult = null;
            await vm.ChangeFrameCaptureLocationCommand.ExecuteAsync(null);
            await Assert.That(playerSettings.FrameCaptureFolderToken).IsEqualTo(string.Empty);
            await Assert.That(vm.FrameCaptureFolder).IsNull();

            filesService.PickFolderResult = folder;
            await vm.ChangeFrameCaptureLocationCommand.ExecuteAsync(null);

            await Assert.That(filesService.SetFrameCaptureFolderCalls).HasSingleItem();
            await Assert.That(playerSettings.FrameCaptureFolderToken).IsEqualTo("new-capture-token");
            await Assert.That(vm.FrameCaptureFolder).IsSameReferenceAs(folder);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task FrameCaptureCommands_OnXbox_NoOpWithZeroSystemPickerOrLauncherCalls()
    {
        (SettingsPageViewModel vm, PlayerSettingsContext playerSettings, RecordingFilesService filesService) = CreateViewModel(isXbox: true);
        using var fixture = new TestDirectoryFixture();
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
        filesService.PickFolderResult = folder;
        filesService.FrameCaptureFolderResult = folder;

        try
        {
            await vm.ChangeFrameCaptureLocationCommand.ExecuteAsync(null);
            await vm.OpenFrameCaptureFolderCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickFolderCount).IsEqualTo(0);
            await Assert.That(filesService.OpenFolderCalls).IsEmpty();
            await Assert.That(filesService.SetFrameCaptureFolderCalls).IsEmpty();
            await Assert.That(playerSettings.FrameCaptureFolderToken).IsEqualTo(string.Empty);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }
}
