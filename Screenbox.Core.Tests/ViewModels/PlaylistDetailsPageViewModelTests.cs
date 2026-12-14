using System;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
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

public sealed class PlaylistDetailsPageViewModelTests
{
    private static MediaViewModel CreateDummyMedia(string name = "Track 1") =>
        new(new UriMediaSource(new Uri($"https://example.com/{Uri.EscapeDataString(name)}.mp3"))) { Name = name };

    private static (PlaylistDetailsPageViewModel ViewModel, RecordingFilesService FilesService, StubPlaylistService PlaylistService, StrongReferenceMessenger Messenger) CreateViewModel(bool isXbox = false)
    {
        var messenger = new StrongReferenceMessenger();
        var filesService = new RecordingFilesService();
        var platformInfo = new StubPlatformInfoService(isXbox);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo, messenger);
        var pickerService = new InAppPickerService(filesService, platformInfo, generalSettings, messenger);
        var playlistService = new StubPlaylistService();
        var queueService = new StubQueueService();
        var metadataService = new TestMetadataService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());

        var vm = new PlaylistDetailsPageViewModel(
            pickerService,
            metadataService,
            playlistService,
            queueService,
            mediaFactory,
            messenger);

        return (vm, filesService, playlistService, messenger);
    }

    private static PlaylistViewModel CreatePlaylist(
        StubPlaylistService playlistService,
        RecordingFilesService filesService,
        IMessenger messenger,
        string name = "Favorites")
    {
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());
        return new PlaylistViewModel(
            playlistService,
            null!,
            mediaFactory,
            NullLogger<PlaylistViewModel>.Instance,
            messenger)
        {
            Name = name
        };
    }

    [Test]
    public async Task AddFilesCommand_WhenCancelled_DoesNotModifyPlaylist()
    {
        (PlaylistDetailsPageViewModel vm, RecordingFilesService filesService, StubPlaylistService playlistService, StrongReferenceMessenger messenger) = CreateViewModel();
        PlaylistViewModel playlist = CreatePlaylist(playlistService, filesService, messenger);
        vm.Source = playlist;
        filesService.PickMultipleFilesResult = null;

        await vm.AddFilesCommand.ExecuteAsync(null);

        await Assert.That(filesService.PickMultipleFilesCalls).HasSingleItem();
        await Assert.That(playlist.Items).IsEmpty();
    }

    [Test]
    public async Task AddFilesCommand_FiltersUnsupportedAndAddsSupportedFiles()
    {
        (PlaylistDetailsPageViewModel vm, RecordingFilesService filesService, StubPlaylistService playlistService, StrongReferenceMessenger messenger) = CreateViewModel();
        PlaylistViewModel playlist = CreatePlaylist(playlistService, filesService, messenger);

        using var fixture = new TestDirectoryFixture();
        string mp3Path = Path.Combine(fixture.DirectoryPath, "song.mp3");
        string txtPath = Path.Combine(fixture.DirectoryPath, "readme.txt");
        await File.WriteAllBytesAsync(mp3Path, [0x01, 0x02]);
        await File.WriteAllTextAsync(txtPath, "text");
        StorageFile mp3File = await StorageFile.GetFileFromPathAsync(mp3Path);
        StorageFile txtFile = await StorageFile.GetFileFromPathAsync(txtPath);

        vm.Source = playlist;
        filesService.PickMultipleFilesResult = (StorageFile[])[mp3File, txtFile];

        int addedNotificationCount = 0;
        messenger.Register<NotificationMessage>(this, (_, msg) =>
        {
            if (msg.Kind == NotificationKind.PlaylistItemsAdded)
            {
                addedNotificationCount++;
            }
        });

        await vm.AddFilesCommand.ExecuteAsync(null);

        await Assert.That(playlist.Items).HasSingleItem();
        await Assert.That(playlist.Items[0].Media.Location).IsEqualTo(mp3Path);
        await Assert.That(addedNotificationCount).IsEqualTo(1);
    }

    [Test]
    public async Task ExportPlaylistAsync_WhenCancelledOrConfirmed_DelegatesCorrectly()
    {
        (PlaylistDetailsPageViewModel vm, RecordingFilesService filesService, StubPlaylistService playlistService, StrongReferenceMessenger messenger) = CreateViewModel();
        PlaylistViewModel playlist = CreatePlaylist(playlistService, filesService, messenger, "Chill");

        using var fixture = new TestDirectoryFixture();
        string exportPath = Path.Combine(fixture.DirectoryPath, "details_export.m3u8");
        await File.WriteAllTextAsync(exportPath, string.Empty);
        StorageFile exportFile = await StorageFile.GetFileFromPathAsync(exportPath);

        var track = CreateDummyMedia("Track 1");
        await playlist.AddItemsAsync((MediaViewModel[])[track]);
        vm.Source = playlist;

        filesService.PickSaveFileResult = null;
        await vm.ExportPlaylistAsync();
        await Assert.That(playlistService.ExportCalls).IsEmpty();

        filesService.PickSaveFileResult = exportFile;
        await vm.ExportPlaylistAsync();

        await Assert.That(filesService.PickSaveFileCalls.Count).IsEqualTo(2);
        await Assert.That(filesService.PickSaveFileCalls[1].SuggestedFileName).IsEqualTo("Chill");
        await Assert.That(playlistService.ExportCalls).HasSingleItem();
        await Assert.That(playlistService.ExportCalls[0].Items).HasSingleItem();
        await Assert.That(playlistService.ExportCalls[0].Items[0]).IsSameReferenceAs(track);
        await Assert.That(playlistService.ExportCalls[0].File).IsSameReferenceAs(exportFile);
    }

    [Test]
    public async Task AddFilesAndExport_OnXbox_UseInAppPickersWithZeroSystemPickers()
    {
        (PlaylistDetailsPageViewModel vm, RecordingFilesService filesService, StubPlaylistService playlistService, StrongReferenceMessenger messenger) = CreateViewModel(isXbox: true);
        PlaylistViewModel playlist = CreatePlaylist(playlistService, filesService, messenger, "XboxMix");
        vm.Source = playlist;

        using var fixture = new TestDirectoryFixture();
        StorageFolder exportFolder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
        var netEntry = new BrowseEntry(
            "RemoteSong.mp3",
            ".mp3",
            BrowseEntryKind.MediaFile,
            NetworkProtocol.Smb,
            new Uri("smb://nas/music/RemoteSong.mp3"),
            null,
            null,
            "src1",
            MediaPlaybackType.Music,
            IsPlayable: true,
            IsBrowsable: false);

        messenger.Register<InAppPickerRequestMessage>(
            this,
            (_, msg) => msg.Reply(InAppPickerResult.FromFiles((StorageFile[])[], (BrowseEntry[])[netEntry])));
        messenger.Register<InAppSavePlaylistRequestMessage>(
            this,
            (_, msg) => msg.Reply(InAppPickerResult.FromExportTarget(exportFolder, "xbox_mix.m3u8")));

        await vm.AddFilesCommand.ExecuteAsync(null);
        await vm.ExportPlaylistAsync();

        await Assert.That(filesService.PickMultipleFilesCalls).IsEmpty();
        await Assert.That(filesService.PickSaveFileCalls).IsEmpty();
        await Assert.That(playlist.Items).HasSingleItem();
        await Assert.That(playlist.Items[0].Media.Name).IsEqualTo("RemoteSong.mp3");
        await Assert.That(playlistService.ExportCalls).HasSingleItem();
        await Assert.That(playlistService.ExportCalls[0].File.Name).IsEqualTo("xbox_mix.m3u8");
    }

    [Test]
    public async Task AddFilesCommand_WhenPickerThrowsUnauthorizedOrCanceled_EmitsErrorNotificationWithoutThrowing()
    {
        var messenger = new StrongReferenceMessenger();
        var filesService = new RecordingFilesService();
        var pickerService = new RecordingInAppPickerService();
        var playlistService = new StubPlaylistService();
        var queueService = new StubQueueService();
        var metadataService = new TestMetadataService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());

        var vm = new PlaylistDetailsPageViewModel(
            pickerService,
            metadataService,
            playlistService,
            queueService,
            mediaFactory,
            messenger)
        {
            Source = CreatePlaylist(playlistService, filesService, messenger)
        };

        var notifications = new System.Collections.Generic.List<NotificationMessage>();
        messenger.Register<NotificationMessage>(this, (_, msg) => notifications.Add(msg));

        pickerService.ExceptionToThrow = new UnauthorizedAccessException("Access denied");
        await vm.AddFilesCommand.ExecuteAsync(null);

        pickerService.ExceptionToThrow = new OperationCanceledException("Picker aborted");
        await vm.AddFilesCommand.ExecuteAsync(null);

        await Assert.That(notifications.Count).IsEqualTo(2);
        await Assert.That(notifications[0].Level).IsEqualTo(NotificationLevel.Error);
        await Assert.That(notifications[0].Kind).IsEqualTo(NotificationKind.FileOpenFailed);
        await Assert.That(notifications[0].Message).IsEqualTo("Access denied");
        await Assert.That(notifications[1].Level).IsEqualTo(NotificationLevel.Error);
        await Assert.That(notifications[1].Kind).IsEqualTo(NotificationKind.FileOpenFailed);
        await Assert.That(notifications[1].Message).IsEqualTo("Picker aborted");
    }
}
