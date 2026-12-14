using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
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
public sealed class PlayQueuePageViewModelTests
{
    private static (PlayQueuePageViewModel ViewModel, RecordingFilesService FilesService, StubPlayQueueCoordinator Coordinator, StubQueueService QueueService) CreateViewModel(bool isXbox = false)
    {
        var filesService = new RecordingFilesService();
        var platformInfo = new StubPlatformInfoService(isXbox);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var pickerService = new InAppPickerService(filesService, platformInfo, generalSettings);
        var coordinator = new StubPlayQueueCoordinator();
        var queueService = new StubQueueService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());
        var vm = new PlayQueuePageViewModel(filesService, pickerService, coordinator, mediaFactory, queueService);
        return (vm, filesService, coordinator, queueService);
    }

    [Test]
    public async Task AddFolderCommand_WhenCancelled_DoesNotEnqueue()
    {
        (PlayQueuePageViewModel vm, RecordingFilesService filesService, StubPlayQueueCoordinator coordinator, StubQueueService queueService) = CreateViewModel();
        filesService.PickFolderResult = null;

        try
        {
            await vm.AddFolderCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickFolderCount).IsEqualTo(1);
            await Assert.That(queueService.TryParseQueueCalls).IsEmpty();
            await Assert.That(coordinator.EnqueuedCalls).IsEmpty();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task AddFolderCommand_WhenFolderSelected_ParsesAndEnqueuesItems()
    {
        using var fixture = new TestDirectoryFixture();
        await File.WriteAllBytesAsync(Path.Combine(fixture.DirectoryPath, "clip.mp4"), [0x01]);
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);

        (PlayQueuePageViewModel vm, RecordingFilesService filesService, StubPlayQueueCoordinator coordinator, StubQueueService queueService) = CreateViewModel();
        var parsedMedia = new MediaViewModel(new UriMediaSource(new Uri("https://example.com/clip.mp4")));
        queueService.ParseQueueResult = new QueueSession(parsedMedia);
        filesService.PickFolderResult = folder;

        try
        {
            await vm.AddFolderCommand.ExecuteAsync(null);

            await Assert.That(queueService.TryParseQueueCalls).HasSingleItem();
            await Assert.That(coordinator.EnqueuedCalls).HasSingleItem();
            await Assert.That(coordinator.EnqueuedCalls[0].Items).HasSingleItem();
            await Assert.That(coordinator.EnqueuedCalls[0].Items[0].Media).IsSameReferenceAs(parsedMedia);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task AddFolderCommand_WhenPickerThrows_SendsErrorNotification()
    {
        (PlayQueuePageViewModel vm, RecordingFilesService filesService, _, _) = CreateViewModel();
        filesService.ExceptionToThrowOnPick = new UnauthorizedAccessException("Folder access denied");

        List<NotificationMessage> notifications = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<NotificationMessage>(recipient, (_, msg) => notifications.Add(msg));

        try
        {
            await vm.AddFolderCommand.ExecuteAsync(null);

            await Assert.That(notifications).HasSingleItem();
            await Assert.That(notifications[0].Level).IsEqualTo(NotificationLevel.Error);
            await Assert.That(notifications[0].Kind).IsEqualTo(NotificationKind.FileOpenFailed);
            await Assert.That(notifications[0].Message).IsEqualTo("Folder access denied");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task AddUrlCommand_NullIsNoOp_ValidUriSendsPlayMediaMessage()
    {
        (PlayQueuePageViewModel vm, _, _, _) = CreateViewModel();
        List<MediaViewModel> played = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<PlayMediaMessage>(recipient, (_, msg) => played.Add(msg.Value));

        try
        {
            vm.AddUrlCommand.Execute(null);
            await Assert.That(played).IsEmpty();

            var uri = new Uri("https://example.com/live.mp4");
            vm.AddUrlCommand.Execute(uri);

            await Assert.That(played).HasSingleItem();
            await Assert.That(played[0].Location).IsEqualTo(uri.OriginalString);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task AddFolderCommand_OnXbox_UsesInAppPickerAndEnqueuesNetworkFolderEntries()
    {
        (PlayQueuePageViewModel vm, RecordingFilesService filesService, StubPlayQueueCoordinator coordinator, _) = CreateViewModel(isXbox: true);
        var networkTarget = BrowseTarget.FromUri(new Uri("smb://nas/music/"), NetworkProtocol.Smb, "music", "src1");
        var networkEntry = new BrowseEntry(
            "Song.flac",
            ".flac",
            BrowseEntryKind.MediaFile,
            NetworkProtocol.Smb,
            new Uri("smb://nas/music/Song.flac"),
            null,
            null,
            "src1",
            MediaPlaybackType.Music,
            IsPlayable: true,
            IsBrowsable: false);

        object recipient = new();
        WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(InAppPickerResult.FromNetworkFolder(networkTarget, (BrowseEntry[])[networkEntry])));

        try
        {
            await vm.AddFolderCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickFolderCount).IsEqualTo(0);
            await Assert.That(coordinator.EnqueuedCalls).HasSingleItem();
            await Assert.That(coordinator.EnqueuedCalls[0].Items).HasSingleItem();
            await Assert.That(coordinator.EnqueuedCalls[0].Items[0].Media.Name).IsEqualTo("Song.flac");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }
}
