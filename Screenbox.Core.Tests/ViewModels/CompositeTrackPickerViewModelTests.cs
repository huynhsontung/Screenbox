using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class CompositeTrackPickerViewModelTests
{
    private static (CompositeTrackPickerViewModel ViewModel, PlayerContext PlayerContext, RecordingFilesService FilesService, InAppPickerService PickerService, GeneralSettingsContext GeneralSettings, TestMediaPlayer MediaPlayer, TestPlaybackItem PlaybackItem) CreateViewModel(
        bool attachPlaybackItem = true,
        bool isXbox = false)
    {
        var filesService = new RecordingFilesService();
        var platformInfo = new StubPlatformInfoService(isXbox);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var pickerService = new InAppPickerService(filesService, platformInfo, generalSettings);
        var subtitleService = new StubSubtitleService();
        var playbackSettings = new PlaybackSettingsContext(new MemorySettingsStorage());
        var mediaPlayer = new TestMediaPlayer();
        var playbackItem = new TestPlaybackItem(new UriMediaSource(new Uri("https://example.com/movie.mkv")));
        if (attachPlaybackItem)
        {
            mediaPlayer.PlaybackItem = playbackItem;
        }

        var playerContext = new PlayerContext { MediaPlayer = mediaPlayer };
        var vm = new CompositeTrackPickerViewModel(playerContext, filesService, pickerService, subtitleService, playbackSettings);
        return (vm, playerContext, filesService, pickerService, generalSettings, mediaPlayer, playbackItem);
    }

    [Test]
    public async Task AddSubtitleCommand_WhenNoPlaybackItem_DoesNotInvokePicker()
    {
        (CompositeTrackPickerViewModel vm, _, RecordingFilesService filesService, _, _, _, _) = CreateViewModel(attachPlaybackItem: false);

        try
        {
            await vm.AddSubtitleCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickFileCalls).IsEmpty();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task AddSubtitleCommand_WhenCancelled_DoesNotAddSubtitle()
    {
        (CompositeTrackPickerViewModel vm, _, RecordingFilesService filesService, _, _, _, TestPlaybackItem playbackItem) = CreateViewModel();
        filesService.PickFileResult = null;

        try
        {
            await vm.AddSubtitleCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickFileCalls).HasSingleItem();
            await Assert.That(filesService.PickFileCalls[0]).Contains(".srt");
            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleCalls).IsEmpty();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task AddSubtitleCommand_WhenFilePicked_AddsSubtitleAndSendsSuccessNotification()
    {
        using var fixture = new TestDirectoryFixture();
        string srtPath = Path.Combine(fixture.DirectoryPath, "subtitles.srt");
        await File.WriteAllTextAsync(srtPath, "1\n00:00:00,000 --> 00:00:01,000\nHello");
        StorageFile srtFile = await StorageFile.GetFileFromPathAsync(srtPath);

        (CompositeTrackPickerViewModel vm, _, RecordingFilesService filesService, _, _, _, TestPlaybackItem playbackItem) = CreateViewModel();
        filesService.PickFileResult = srtFile;

        List<NotificationMessage> notifications = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<NotificationMessage>(recipient, (_, msg) => notifications.Add(msg));

        try
        {
            await vm.AddSubtitleCommand.ExecuteAsync(null);

            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleCalls).HasSingleItem();
            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleCalls[0].File).IsSameReferenceAs(srtFile);
            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleCalls[0].Select).IsTrue();
            await Assert.That(notifications).HasSingleItem();
            await Assert.That(notifications[0].Level).IsEqualTo(NotificationLevel.Success);
            await Assert.That(notifications[0].Kind).IsEqualTo(NotificationKind.SubtitleAdded);
            await Assert.That(notifications[0].Message).IsEqualTo("subtitles.srt");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task AddSubtitleCommand_WhenPickerThrows_SendsSubtitleLoadFailedNotification()
    {
        (CompositeTrackPickerViewModel vm, _, RecordingFilesService filesService, _, _, _, _) = CreateViewModel();
        filesService.ExceptionToThrowOnPick = new UnauthorizedAccessException("Subtitle denied");

        List<NotificationMessage> notifications = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<NotificationMessage>(recipient, (_, msg) => notifications.Add(msg));

        try
        {
            await vm.AddSubtitleCommand.ExecuteAsync(null);

            await Assert.That(notifications).HasSingleItem();
            await Assert.That(notifications[0].Level).IsEqualTo(NotificationLevel.Error);
            await Assert.That(notifications[0].Kind).IsEqualTo(NotificationKind.SubtitleLoadFailed);
            await Assert.That(notifications[0].Message).IsEqualTo("Subtitle denied");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task AddSubtitleCommand_OnXbox_UsesInAppPickerWithSubtitleFormatsAndSupportsNetworkUriSubtitle()
    {
        (CompositeTrackPickerViewModel vm, _, RecordingFilesService filesService, _, _, _, TestPlaybackItem playbackItem) = CreateViewModel(isXbox: true);
        var subtitleUri = new Uri("smb://nas/movies/movie.ass");
        var entry = new BrowseEntry(
            "movie.ass",
            ".ass",
            BrowseEntryKind.MediaFile,
            NetworkProtocol.Smb,
            subtitleUri,
            null,
            null,
            "src1",
            MediaPlaybackType.Unknown,
            IsPlayable: false,
            IsBrowsable: false);

        InAppPickerRequest? capturedRequest = null;
        List<NotificationMessage> notifications = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(recipient, (_, msg) =>
        {
            capturedRequest = msg.Request;
            msg.Reply(InAppPickerResult.FromFiles((StorageFile[])[], (BrowseEntry[])[entry]));
        });
        WeakReferenceMessenger.Default.Register<NotificationMessage>(recipient, (_, msg) => notifications.Add(msg));

        try
        {
            await vm.AddSubtitleCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickFileCalls).IsEmpty();
            await Assert.That(capturedRequest).IsNotNull();
            await Assert.That(capturedRequest!.Mode).IsEqualTo(InAppPickerMode.PickSubtitle);
            await Assert.That(capturedRequest.AllowedExtensions).IsSameReferenceAs(FilesHelpers.SupportedSubtitleFormats);
            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleUriCalls).HasSingleItem();
            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleUriCalls[0].Uri).IsEqualTo(subtitleUri);
            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleUriCalls[0].DisplayName).IsEqualTo("movie.ass");
            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleUriCalls[0].Select).IsTrue();
            await Assert.That(notifications).HasSingleItem();
            await Assert.That(notifications[0].Level).IsEqualTo(NotificationLevel.Success);
            await Assert.That(notifications[0].Kind).IsEqualTo(NotificationKind.SubtitleAdded);
            await Assert.That(notifications[0].Message).IsEqualTo("movie.ass");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task AddSubtitleCommand_WhenNetworkEntryHasRelativeUri_DoesNotAddOrNotifySuccess()
    {
        (CompositeTrackPickerViewModel vm, _, _, _, _, _, TestPlaybackItem playbackItem) = CreateViewModel(isXbox: true);
        var relativeEntry = new BrowseEntry(
            "relative.srt",
            ".srt",
            BrowseEntryKind.MediaFile,
            NetworkProtocol.Http,
            new Uri("relative/sub.srt", UriKind.Relative),
            null,
            null,
            "src1",
            MediaPlaybackType.Unknown,
            IsPlayable: false,
            IsBrowsable: false);

        List<NotificationMessage> notifications = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(InAppPickerResult.FromFiles((StorageFile[])[], (BrowseEntry[])[relativeEntry])));
        WeakReferenceMessenger.Default.Register<NotificationMessage>(recipient, (_, msg) => notifications.Add(msg));

        try
        {
            await vm.AddSubtitleCommand.ExecuteAsync(null);

            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleUriCalls).IsEmpty();
            await Assert.That(notifications).IsEmpty();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task AddSubtitleCommand_WhenFlyoutOpen_RefreshesSubtitleTracksAndIndex()
    {
        using var fixture = new TestDirectoryFixture();
        string srtPath = Path.Combine(fixture.DirectoryPath, "dialog.srt");
        await File.WriteAllTextAsync(srtPath, "1\n00:00:00,000 --> 00:00:01,000\nHi");
        StorageFile srtFile = await StorageFile.GetFileFromPathAsync(srtPath);

        (CompositeTrackPickerViewModel vm, _, RecordingFilesService filesService, _, _, _, TestPlaybackItem playbackItem) = CreateViewModel(isXbox: false);
        filesService.PickFileResult = srtFile;

        try
        {
            vm.OnFlyoutOpening();
            await Assert.That(vm.SubtitleTracks).IsEmpty();
            await Assert.That(vm.SubtitleTrackIndex).IsEqualTo(0);

            await vm.AddSubtitleCommand.ExecuteAsync(null);

            await Assert.That(vm.SubtitleTracks).HasSingleItem();
            await Assert.That(vm.SubtitleTracks[0]).IsEqualTo("dialog.srt");
            await Assert.That(vm.SubtitleTrackIndex).IsEqualTo(1);
            await Assert.That(playbackItem.SubtitleTrackList.SelectedIndex).IsEqualTo(0);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task AddSubtitleCommand_OnXboxWhenFlyoutOpen_RefreshesSubtitleTracksAndIndex()
    {
        (CompositeTrackPickerViewModel vm, _, _, _, _, _, TestPlaybackItem playbackItem) = CreateViewModel(isXbox: true);
        var entry = new BrowseEntry(
            "episode.ass",
            ".ass",
            BrowseEntryKind.MediaFile,
            NetworkProtocol.Smb,
            new Uri("smb://nas/shows/episode.ass"),
            null,
            null,
            "src1",
            MediaPlaybackType.Unknown,
            IsPlayable: false,
            IsBrowsable: false);

        object recipient = new();
        WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(InAppPickerResult.FromFiles((StorageFile[])[], (BrowseEntry[])[entry])));

        try
        {
            vm.OnFlyoutOpening();
            await vm.AddSubtitleCommand.ExecuteAsync(null);

            await Assert.That(vm.SubtitleTracks).HasSingleItem();
            await Assert.That(vm.SubtitleTracks[0]).IsEqualTo("episode.ass");
            await Assert.That(vm.SubtitleTrackIndex).IsEqualTo(1);
            await Assert.That(playbackItem.SubtitleTrackList.SelectedIndex).IsEqualTo(0);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task AddSubtitleCommand_WhenNetworkEntryHasNullUriOrNonSubtitleFilter_IgnoresCleanly()
    {
        (CompositeTrackPickerViewModel vm, _, _, _, _, _, TestPlaybackItem playbackItem) = CreateViewModel(isXbox: true);
        var nullUriEntry = new BrowseEntry(
            "missing.srt",
            ".srt",
            BrowseEntryKind.MediaFile,
            NetworkProtocol.Smb,
            null,
            null,
            null,
            "src1",
            MediaPlaybackType.Unknown,
            false,
            false);

        List<NotificationMessage> notifications = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(InAppPickerResult.FromFiles((StorageFile[])[], (BrowseEntry[])[nullUriEntry])));
        WeakReferenceMessenger.Default.Register<NotificationMessage>(recipient, (_, msg) => notifications.Add(msg));

        try
        {
            await vm.AddSubtitleCommand.ExecuteAsync(null);

            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleCalls).IsEmpty();
            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleUriCalls).IsEmpty();
            await Assert.That(notifications).IsEmpty();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }

        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        var pickerMessenger = new StrongReferenceMessenger();
        var usbService = new StubRemovableStorageService();
        var networkService = new StubNetworkSourceService(pickerMessenger);
        var libraryContext = new LibraryContext();
        var playerContext = new PlayerContext();
        var filesService = new RecordingFilesService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), libraryContext);
        InAppMediaPickerViewModel pickerVm = await dispatcher.RunAsync(() => new InAppMediaPickerViewModel(
            usbService,
            networkService,
            libraryContext,
            playerContext,
            mediaFactory,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<InAppMediaPickerViewModel>.Instance,
            pickerMessenger));

        await networkService.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "src-filter",
            "NAS",
            NetworkProtocol.Smb,
            "192.168.1.40",
            "media",
            null,
            null,
            null,
            IsPinned: false));
        networkService.BrowseHandler = _ => NetworkBrowseResult.Success(
        (BrowseEntry[])[
            new BrowseEntry("movie.mkv", ".mkv", BrowseEntryKind.MediaFile, NetworkProtocol.Smb, new Uri("smb://192.168.1.40/media/movie.mkv"), null, null, "src-filter", MediaPlaybackType.Video, true, false),
            new BrowseEntry("notes.txt", ".txt", BrowseEntryKind.MediaFile, NetworkProtocol.Smb, new Uri("smb://192.168.1.40/media/notes.txt"), null, null, "src-filter", MediaPlaybackType.Unknown, false, false)
        ]);

        await pickerVm.InitializeAsync(new InAppPickerRequest(
            InAppPickerMode.PickSubtitle,
            FilesHelpers.SupportedSubtitleFormats,
            AllowMultiple: false,
            InitialTab: InAppPickerSourceTab.Network));
        await pickerVm.ActivateEntryCommand.ExecuteAsync(pickerVm.Entries[0]);

        await Assert.That(pickerVm.Entries).IsEmpty();
        await Assert.That(pickerVm.CanConfirm).IsFalse();
        await Assert.That(await pickerVm.BuildResultAsync()).IsNull();
    }
}
