using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Windows.Storage;

namespace Screenbox.Core.Tests.Services;

public sealed class InAppPickerServiceTests
{
    [Test]
    public async Task OnXbox_AllPickerMethodsRouteViaMessengerWithZeroSystemPickerCalls()
    {
        var messenger = new StrongReferenceMessenger();
        var filesService = new RecordingFilesService();
        var platformInfo = new StubPlatformInfoService(isXbox: true);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo, messenger);
        var service = new InAppPickerService(filesService, platformInfo, generalSettings, messenger);

        using var fixture = new TestDirectoryFixture();
        string mediaPath = Path.Combine(fixture.DirectoryPath, "movie.mp4");
        await File.WriteAllBytesAsync(mediaPath, [0x01, 0x02]);
        StorageFile mediaFile = await StorageFile.GetFileFromPathAsync(mediaPath);
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);

        int pickerRequests = 0;
        int saveRequests = 0;
        InAppPickerRequest? lastPickerRequest = null;
        InAppPickerRequest? lastSaveRequest = null;

        var recipient = new object();
        messenger.Register<object, InAppPickerRequestMessage>(recipient, (_, msg) =>
        {
            pickerRequests++;
            lastPickerRequest = msg.Request;
            msg.Reply(msg.Request.Mode == InAppPickerMode.OpenFolder
                ? InAppPickerResult.FromFolder(folder)
                : InAppPickerResult.FromFiles((StorageFile[])[mediaFile]));
        });
        messenger.Register<object, InAppSavePlaylistRequestMessage>(recipient, (_, msg) =>
        {
            saveRequests++;
            lastSaveRequest = msg.Request;
            msg.Reply(InAppPickerResult.FromExportTarget(folder, "mix.m3u8"));
        });

        await Assert.That(service.ShouldUseInAppPicker).IsTrue();

        InAppPickerResult? singleFile = await service.PickFileAsync(
            FilesHelpers.SupportedSubtitleFormats,
            InAppPickerMode.PickSubtitle,
            desktopFormats: (string[])[.. FilesHelpers.SupportedSubtitleFormats, "*"]);
        await Assert.That(singleFile?.Files).HasSingleItem();
        await Assert.That(lastPickerRequest!.Mode).IsEqualTo(InAppPickerMode.PickSubtitle);
        await Assert.That(lastPickerRequest.AllowedExtensions).IsSameReferenceAs(FilesHelpers.SupportedSubtitleFormats);
        await Assert.That(lastPickerRequest.AllowMultiple).IsFalse();

        InAppPickerResult? multiFiles = await service.PickMultipleFilesAsync();
        await Assert.That(multiFiles?.Files).HasSingleItem();
        await Assert.That(lastPickerRequest.Mode).IsEqualTo(InAppPickerMode.OpenFiles);
        await Assert.That(lastPickerRequest.AllowMultiple).IsTrue();

        InAppPickerResult? pickedFolder = await service.PickFolderAsync();
        await Assert.That(pickedFolder?.Folder).IsSameReferenceAs(folder);
        await Assert.That(lastPickerRequest.Mode).IsEqualTo(InAppPickerMode.OpenFolder);

        InAppPickerResult? savedPlaylist = await service.PickSavePlaylistAsync("Road Trip");
        await Assert.That(savedPlaylist?.ExportTargetFolder).IsSameReferenceAs(folder);
        await Assert.That(savedPlaylist?.ExportFileName).IsEqualTo("mix.m3u8");
        await Assert.That(lastSaveRequest?.Mode).IsEqualTo(InAppPickerMode.ExportPlaylist);
        await Assert.That(lastSaveRequest?.SuggestedFileName).IsEqualTo("Road Trip");

        await Assert.That(pickerRequests).IsEqualTo(3);
        await Assert.That(saveRequests).IsEqualTo(1);
        await Assert.That(filesService.PickFileCalls).IsEmpty();
        await Assert.That(filesService.PickMultipleFilesCalls).IsEmpty();
        await Assert.That(filesService.PickFolderCount).IsEqualTo(0);
        await Assert.That(filesService.PickSaveFileCalls).IsEmpty();
    }

    [Test]
    public async Task OnDesktop_TenFootToggleSwitchesBetweenInAppAndSystemPickers()
    {
        var messenger = new StrongReferenceMessenger();
        var filesService = new RecordingFilesService();
        var platformInfo = new StubPlatformInfoService(isXbox: false);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo, messenger);
        var service = new InAppPickerService(filesService, platformInfo, generalSettings, messenger);

        using var fixture = new TestDirectoryFixture();
        string srtPath = Path.Combine(fixture.DirectoryPath, "sub.srt");
        await File.WriteAllTextAsync(srtPath, "1\n00:00:00,000 --> 00:00:01,000\nHi");
        StorageFile srtFile = await StorageFile.GetFileFromPathAsync(srtPath);
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);

        filesService.PickFileResult = srtFile;
        filesService.PickMultipleFilesResult = (StorageFile[])[srtFile];
        filesService.PickFolderResult = folder;
        filesService.PickSaveFileResult = srtFile;

        int messengerCalls = 0;
        var recipient = new object();
        messenger.Register<object, InAppPickerRequestMessage>(recipient, (_, msg) =>
        {
            messengerCalls++;
            msg.Reply((InAppPickerResult?)null);
        });
        messenger.Register<object, InAppSavePlaylistRequestMessage>(recipient, (_, msg) =>
        {
            messengerCalls++;
            msg.Reply((InAppPickerResult?)null);
        });

        await Assert.That(service.ShouldUseInAppPicker).IsFalse();
        InAppPickerResult? desktopFile = await service.PickFileAsync(
            FilesHelpers.SupportedSubtitleFormats,
            InAppPickerMode.PickSubtitle,
            desktopFormats: (string[])[.. FilesHelpers.SupportedSubtitleFormats, "*"]);
        await Assert.That(desktopFile?.Files).HasSingleItem();
        await service.PickMultipleFilesAsync();
        await service.PickFolderAsync();
        await service.PickSavePlaylistAsync("DesktopMix");

        await Assert.That(messengerCalls).IsEqualTo(0);
        await Assert.That(filesService.PickFileCalls).HasSingleItem();
        await Assert.That(filesService.PickFileCalls[0]).Contains("*");
        await Assert.That(filesService.PickMultipleFilesCalls).HasSingleItem();
        await Assert.That(filesService.PickFolderCount).IsEqualTo(1);
        await Assert.That(filesService.PickSaveFileCalls).HasSingleItem();

        generalSettings.UseTenFootUi = true;
        await Assert.That(service.ShouldUseInAppPicker).IsTrue();

        await service.PickFolderAsync();
        await Assert.That(messengerCalls).IsEqualTo(1);
        await Assert.That(filesService.PickFolderCount).IsEqualTo(1);
    }

    [Test]
    public async Task WhenNoMessengerRecipientRegistered_ReturnsNullSafely()
    {
        var messenger = new StrongReferenceMessenger();
        var filesService = new RecordingFilesService();
        var platformInfo = new StubPlatformInfoService(isXbox: true);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo, messenger);
        var service = new InAppPickerService(filesService, platformInfo, generalSettings, messenger);

        InAppPickerResult? fileResult = await service.PickFileAsync(FilesHelpers.SupportedFormats);
        InAppPickerResult? multiResult = await service.PickMultipleFilesAsync();
        InAppPickerResult? folderResult = await service.PickFolderAsync();
        InAppPickerResult? saveResult = await service.PickSavePlaylistAsync("Playlist");

        await Assert.That(fileResult).IsNull();
        await Assert.That(multiResult).IsNull();
        await Assert.That(folderResult).IsNull();
        await Assert.That(saveResult).IsNull();
    }

    [Test]
    public async Task WhenRecipientRepliesWithCanceledTask_ReturnsNullWithoutThrowing()
    {
        var messenger = new StrongReferenceMessenger();
        var filesService = new RecordingFilesService();
        var platformInfo = new StubPlatformInfoService(isXbox: true);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo, messenger);
        var service = new InAppPickerService(filesService, platformInfo, generalSettings, messenger);

        var recipient = new object();
        using var canceledCts = new CancellationTokenSource();
        canceledCts.Cancel();
        messenger.Register<object, InAppPickerRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(Task.FromCanceled<InAppPickerResult?>(canceledCts.Token)));

        InAppPickerResult? folderResult = await service.PickFolderAsync(CancellationToken.None);
        await Assert.That(folderResult).IsNull();
    }
}
