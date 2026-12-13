using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class PlayQueuePanelViewModelTests
{
    private static (PlayQueuePanelViewModel ViewModel, RecordingFilesService FilesService, StubPlayQueueCoordinator Coordinator, StubQueueService QueueService) CreateViewModel(bool isXbox = false)
    {
        var filesService = new RecordingFilesService();
        var platformInfo = new StubPlatformInfoService(isXbox);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var pickerService = new InAppPickerService(filesService, platformInfo, generalSettings);
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());
        var coordinator = new StubPlayQueueCoordinator();
        var queueService = new StubQueueService();
        var vm = new PlayQueuePanelViewModel(
            new PlayQueueContext(),
            coordinator,
            new SelectionViewModel(),
            pickerService,
            queueService,
            mediaFactory);
        return (vm, filesService, coordinator, queueService);
    }

    [Test]
    public async Task AddFilesCommand_WhenCancelledOrEmpty_DoesNotEnqueue()
    {
        (PlayQueuePanelViewModel vm, RecordingFilesService filesService, StubPlayQueueCoordinator coordinator, StubQueueService queueService) = CreateViewModel();

        try
        {
            filesService.PickMultipleFilesResult = null;
            await vm.AddFilesCommand.ExecuteAsync(null);

            filesService.PickMultipleFilesResult = Array.Empty<StorageFile>();
            await vm.AddFilesCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickMultipleFilesCalls.Count).IsEqualTo(2);
            await Assert.That(queueService.TryParseQueueCalls).IsEmpty();
            await Assert.That(coordinator.EnqueuedCalls).IsEmpty();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task AddFilesCommand_WhenFilesPicked_ParsesAndEnqueues()
    {
        using var fixture = new TestDirectoryFixture();
        string filePath = Path.Combine(fixture.DirectoryPath, "track.mp3");
        await File.WriteAllBytesAsync(filePath, [0x01]);
        StorageFile file = await StorageFile.GetFileFromPathAsync(filePath);

        (PlayQueuePanelViewModel vm, RecordingFilesService filesService, StubPlayQueueCoordinator coordinator, StubQueueService queueService) = CreateViewModel();
        var media = new MediaViewModel(new FileMediaSource(file));
        queueService.ParseQueueResult = new QueueSession(media);
        filesService.PickMultipleFilesResult = (StorageFile[])[file];

        try
        {
            await vm.AddFilesCommand.ExecuteAsync(null);

            await Assert.That(queueService.TryParseQueueCalls).HasSingleItem();
            await Assert.That(coordinator.EnqueuedCalls).HasSingleItem();
            await Assert.That(coordinator.EnqueuedCalls[0].Items[0].Media).IsSameReferenceAs(media);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task AddFilesCommand_WhenPickerThrows_SendsErrorNotification()
    {
        (PlayQueuePanelViewModel vm, RecordingFilesService filesService, _, _) = CreateViewModel();
        filesService.ExceptionToThrowOnPick = new IOException("Read error");

        List<NotificationMessage> notifications = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<NotificationMessage>(recipient, (_, msg) => notifications.Add(msg));

        try
        {
            await vm.AddFilesCommand.ExecuteAsync(null);

            await Assert.That(notifications).HasSingleItem();
            await Assert.That(notifications[0].Level).IsEqualTo(NotificationLevel.Error);
            await Assert.That(notifications[0].Kind).IsEqualTo(NotificationKind.FileOpenFailed);
            await Assert.That(notifications[0].Message).IsEqualTo("Read error");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task AddFilesCommand_OnXbox_UsesInAppPickerWithZeroSystemPickersAndEnqueuesNetworkEntries()
    {
        (PlayQueuePanelViewModel vm, RecordingFilesService filesService, StubPlayQueueCoordinator coordinator, _) = CreateViewModel(isXbox: true);
        var networkEntry = new BrowseEntry(
            "Episode 1.mkv",
            ".mkv",
            BrowseEntryKind.MediaFile,
            NetworkProtocol.Smb,
            new Uri("smb://nas/series/ep1.mkv"),
            null,
            null,
            "src1",
            MediaPlaybackType.Video,
            IsPlayable: true,
            IsBrowsable: false);

        object recipient = new();
        WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(InAppPickerResult.FromFiles((StorageFile[])[], (BrowseEntry[])[networkEntry])));

        try
        {
            await vm.AddFilesCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickMultipleFilesCalls).IsEmpty();
            await Assert.That(coordinator.EnqueuedCalls).HasSingleItem();
            await Assert.That(coordinator.EnqueuedCalls[0].Items).HasSingleItem();
            await Assert.That(coordinator.EnqueuedCalls[0].Items[0].Media.Name).IsEqualTo("Episode 1.mkv");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }
}
