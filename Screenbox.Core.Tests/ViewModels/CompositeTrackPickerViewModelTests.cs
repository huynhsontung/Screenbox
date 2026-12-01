using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Playback;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class CompositeTrackPickerViewModelTests
{
    private static (CompositeTrackPickerViewModel ViewModel, PlayerContext PlayerContext, RecordingFilesService FilesService, TestMediaPlayer MediaPlayer, TestPlaybackItem PlaybackItem) CreateViewModel(bool attachPlaybackItem = true)
    {
        var filesService = new RecordingFilesService();
        var subtitleService = new StubSubtitleService();
        var playbackSettings = new PlaybackSettingsContext(new MemorySettingsStorage());
        var mediaPlayer = new TestMediaPlayer();
        var playbackItem = new TestPlaybackItem(new UriMediaSource(new Uri("https://example.com/movie.mkv")));
        if (attachPlaybackItem)
        {
            mediaPlayer.PlaybackItem = playbackItem;
        }

        var playerContext = new PlayerContext { MediaPlayer = mediaPlayer };
        var vm = new CompositeTrackPickerViewModel(playerContext, filesService, subtitleService, playbackSettings);
        return (vm, playerContext, filesService, mediaPlayer, playbackItem);
    }

    [Test]
    public async Task AddSubtitleCommand_WhenNoPlaybackItem_DoesNotInvokePicker()
    {
        (CompositeTrackPickerViewModel vm, _, RecordingFilesService filesService, _, _) = CreateViewModel(attachPlaybackItem: false);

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
        (CompositeTrackPickerViewModel vm, _, RecordingFilesService filesService, _, TestPlaybackItem playbackItem) = CreateViewModel();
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

        (CompositeTrackPickerViewModel vm, _, RecordingFilesService filesService, _, TestPlaybackItem playbackItem) = CreateViewModel();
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
        (CompositeTrackPickerViewModel vm, _, RecordingFilesService filesService, _, _) = CreateViewModel();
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
}
