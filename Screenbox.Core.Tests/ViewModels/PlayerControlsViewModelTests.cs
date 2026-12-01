using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Playback;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Foundation;
using Windows.Media.Playback;
using Windows.System;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class PlayerControlsViewModelTests
{
    private static (PlayerControlsViewModel ViewModel, PlayQueueContext PlayQueue, TestMediaPlayer MediaPlayer, TestPlaybackItem PlaybackItem, StubWindowService WindowService, WindowContext WindowContext) CreateViewModel()
    {
        var playQueue = new PlayQueueContext();
        var filesService = new RecordingFilesService();
        var coordinator = new StubPlayQueueCoordinator();
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var windowService = new StubWindowService();
        var windowContext = new WindowContext();
        var mediaPlayer = new TestMediaPlayer();
        var playbackItem = new TestPlaybackItem(new UriMediaSource(new Uri("https://example.com/movie.mp4")));
        mediaPlayer.PlaybackItem = playbackItem;
        var playerContext = new PlayerContext { MediaPlayer = mediaPlayer };

        var vm = new PlayerControlsViewModel(
            playQueue,
            filesService,
            coordinator,
            playerSettings,
            windowService,
            playerContext);

        return (vm, playQueue, mediaPlayer, playbackItem, windowService, windowContext);
    }

    [Test]
    public async Task HandlePlaybackStateToggleKey_RequiresHasActiveItem()
    {
        (PlayerControlsViewModel vm, _, _, _, _, _) = CreateViewModel();
        List<TogglePlayPauseMessage> messages = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<TogglePlayPauseMessage>(recipient, (_, msg) => messages.Add(msg));

        try
        {
            vm.HasActiveItem = false;
            vm.HandlePlaybackStateToggleKey();
            await Assert.That(messages).IsEmpty();

            vm.HasActiveItem = true;
            vm.HandlePlaybackStateToggleKey();
            await Assert.That(messages).HasSingleItem();
            await Assert.That(messages[0].ShowBadge).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task HandleTrackNavigationKey_RoutesPreviousAndNextWithOsdBadge()
    {
        (PlayerControlsViewModel vm, _, _, _, _, _) = CreateViewModel();
        List<TrackNavigationMessage> navMessages = [];
        List<PlayerOsdUpdateMessage> osdMessages = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<TrackNavigationMessage>(recipient, (_, msg) => navMessages.Add(msg));
        WeakReferenceMessenger.Default.Register<PlayerOsdUpdateMessage>(recipient, (_, msg) => osdMessages.Add(msg));

        try
        {
            vm.HasActiveItem = false;
            vm.HandleTrackNavigationKey(VirtualKey.PageUp, VirtualKeyModifiers.None);
            await Assert.That(navMessages).IsEmpty();

            vm.HasActiveItem = true;
            vm.HandleTrackNavigationKey(VirtualKey.PageUp, VirtualKeyModifiers.None);
            vm.HandleTrackNavigationKey(VirtualKey.P, VirtualKeyModifiers.Shift);
            vm.HandleTrackNavigationKey(VirtualKey.PageDown, VirtualKeyModifiers.None);
            vm.HandleTrackNavigationKey(VirtualKey.N, VirtualKeyModifiers.Shift);

            await Assert.That(navMessages.Count).IsEqualTo(4);
            await Assert.That(navMessages[0].Direction).IsEqualTo(TrackNavigationDirection.Previous);
            await Assert.That(navMessages[1].Direction).IsEqualTo(TrackNavigationDirection.Previous);
            await Assert.That(navMessages[2].Direction).IsEqualTo(TrackNavigationDirection.Next);
            await Assert.That(navMessages[3].Direction).IsEqualTo(TrackNavigationDirection.Next);

            await Assert.That(osdMessages.Count).IsEqualTo(4);
            await Assert.That(osdMessages[0].Kind).IsEqualTo(PlaybackCommandKind.Previous);
            await Assert.That(osdMessages[2].Kind).IsEqualTo(PlaybackCommandKind.Next);
            await Assert.That(osdMessages[0].HasBadge).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task HandleSubtitleToggleKey_SingleAndMultipleTracks_TogglesAndCycles()
    {
        (PlayerControlsViewModel vm, _, _, TestPlaybackItem playbackItem, _, _) = CreateViewModel();
        List<PlayerOsdUpdateMessage> osdMessages = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<PlayerOsdUpdateMessage>(recipient, (_, msg) => osdMessages.Add(msg));

        try
        {
            playbackItem.SubtitleTrackList.AddTrack(new SubtitleTrack("1", "English", "en"));

            vm.HandleSubtitleToggleKey(VirtualKeyModifiers.None);
            await Assert.That(playbackItem.SubtitleTrackList.SelectedIndex).IsEqualTo(0);
            await Assert.That(osdMessages[^1].Kind).IsEqualTo(PlaybackCommandKind.Subtitle);

            vm.HandleSubtitleToggleKey(VirtualKeyModifiers.None);
            await Assert.That(playbackItem.SubtitleTrackList.SelectedIndex).IsEqualTo(-1);
            await Assert.That(osdMessages[^1].Kind).IsEqualTo(PlaybackCommandKind.SubtitleOff);

            playbackItem.SubtitleTrackList.AddTrack(new SubtitleTrack("2", "French", "fr"));
            int countBefore = osdMessages.Count;
            vm.HandleSubtitleToggleKey(VirtualKeyModifiers.None);
            await Assert.That(osdMessages.Count).IsEqualTo(countBefore);

            vm.HandleSubtitleToggleKey(VirtualKeyModifiers.Control);
            await Assert.That(playbackItem.SubtitleTrackList.SelectedIndex).IsEqualTo(0);

            vm.HandleSubtitleToggleKey(VirtualKeyModifiers.Control);
            await Assert.That(playbackItem.SubtitleTrackList.SelectedIndex).IsEqualTo(1);

            vm.HandleSubtitleToggleKey(VirtualKeyModifiers.Control);
            await Assert.That(playbackItem.SubtitleTrackList.SelectedIndex).IsEqualTo(-1);

            vm.HandleSubtitleToggleKey(VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift);
            await Assert.That(playbackItem.SubtitleTrackList.SelectedIndex).IsEqualTo(1);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task SetAspectRatioCommand_ValidAndInvalidInputs_SendsExpectedMessages()
    {
        (PlayerControlsViewModel vm, _, _, _, _, _) = CreateViewModel();
        List<Size> aspectRatios = [];
        List<PlayerOsdUpdateMessage> osdMessages = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<ChangeAspectRatioMessage>(recipient, (_, msg) => aspectRatios.Add(msg.Value));
        WeakReferenceMessenger.Default.Register<PlayerOsdUpdateMessage>(recipient, (_, msg) => osdMessages.Add(msg));

        try
        {
            vm.SetAspectRatioCommand.Execute("Fit");
            vm.SetAspectRatioCommand.Execute("Fill");
            vm.SetAspectRatioCommand.Execute("16:9");
            vm.SetAspectRatioCommand.Execute("invalid");
            vm.SetAspectRatioCommand.Execute("16:abc");

            await Assert.That(aspectRatios.Count).IsEqualTo(3);
            await Assert.That(aspectRatios[0]).IsEqualTo(new Size(0, 0));
            await Assert.That(double.IsNaN(aspectRatios[1].Width)).IsTrue();
            await Assert.That(double.IsNaN(aspectRatios[1].Height)).IsTrue();
            await Assert.That(aspectRatios[2]).IsEqualTo(new Size(16, 9));

            await Assert.That(osdMessages.Count).IsEqualTo(3);
            await Assert.That(osdMessages[2].Kind).IsEqualTo(PlaybackCommandKind.AspectRatio);
            await Assert.That(osdMessages[2].Value).IsEqualTo("16:9");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task ToggleFullscreenAndPlayPauseCommands_RespectStateGuards()
    {
        (PlayerControlsViewModel vm, _, TestMediaPlayer mediaPlayer, _, StubWindowService windowService, WindowContext windowContext) = CreateViewModel();

        try
        {
            await Assert.That(vm.PlayPauseCommand.CanExecute(null)).IsFalse();

            vm.HasActiveItem = true;
            await Assert.That(vm.PlayPauseCommand.CanExecute(null)).IsTrue();

            vm.IsPlaying = false;
            vm.PlayPauseCommand.Execute(null);
            await Assert.That(mediaPlayer.PlaybackState).IsEqualTo(MediaPlaybackState.Playing);

            vm.IsPlaying = true;
            vm.PlayPauseCommand.Execute(null);
            await Assert.That(mediaPlayer.PlaybackState).IsEqualTo(MediaPlaybackState.Paused);

            vm.ToggleFullscreenCommand.Execute(null);
            await Assert.That(windowService.EnterFullScreenCount).IsEqualTo(1);

            windowContext.ViewMode = WindowViewMode.FullScreen;
            await Assert.That(vm.IsFullscreen).IsTrue();
            vm.ToggleFullscreenCommand.Execute(null);
            await Assert.That(windowService.ExitFullScreenCount).IsEqualTo(1);

            windowContext.ViewMode = WindowViewMode.Compact;
            await Assert.That(vm.IsCompact).IsTrue();
            vm.ToggleFullscreenCommand.Execute(null);
            await Assert.That(windowService.EnterFullScreenCount).IsEqualTo(1);
            await Assert.That(windowService.ExitFullScreenCount).IsEqualTo(1);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(windowContext);
        }
    }
}
