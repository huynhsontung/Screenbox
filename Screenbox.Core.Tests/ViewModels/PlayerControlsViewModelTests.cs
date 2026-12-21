using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Enums;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.Media.Playback;
using Windows.System;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class PlayerControlsViewModelTests
{
    private static (PlayerControlsViewModel ViewModel, PlayQueueContext PlayQueue, TestMediaPlayer MediaPlayer, TestPlaybackItem PlaybackItem, RecordingFilesService FilesService, StubWindowService WindowService, WindowContext WindowContext) CreateViewModel(bool isXbox = false)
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
        var platformInfo = new StubPlatformInfoService(isXbox);

        var vm = new PlayerControlsViewModel(
            playQueue,
            filesService,
            coordinator,
            playerSettings,
            windowService,
            playerContext,
            platformInfo);

        return (vm, playQueue, mediaPlayer, playbackItem, filesService, windowService, windowContext);
    }

    [Test]
    public async Task HandlePlaybackStateToggleKey_RequiresHasActiveItem()
    {
        (PlayerControlsViewModel vm, _, _, _, _, _, _) = CreateViewModel();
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
        (PlayerControlsViewModel vm, _, _, _, _, _, _) = CreateViewModel();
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
        (PlayerControlsViewModel vm, _, _, TestPlaybackItem playbackItem, _, _, _) = CreateViewModel();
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
        (PlayerControlsViewModel vm, _, _, _, _, _, _) = CreateViewModel();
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
        (PlayerControlsViewModel vm, _, TestMediaPlayer mediaPlayer, _, _, StubWindowService windowService, WindowContext windowContext) = CreateViewModel();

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

    [Test]
    public async Task XboxPlatform_DisablesShouldBeAdaptiveSaveSnapshotCompactAndFullscreen()
    {
        (PlayerControlsViewModel vm, _, TestMediaPlayer mediaPlayer, _, RecordingFilesService filesService, StubWindowService windowService, WindowContext windowContext) = CreateViewModel(isXbox: true);

        try
        {
            vm.HasVideo = true;
            vm.HasActiveItem = true;
            mediaPlayer.PlaybackState = MediaPlaybackState.Playing;

            await Assert.That(vm.ShouldBeAdaptive).IsFalse();
            await Assert.That(vm.SaveSnapshotCommand.CanExecute(null)).IsFalse();
            await Assert.That(vm.ToggleCompactLayoutCommand.CanExecute(null)).IsFalse();
            await Assert.That(vm.ToggleFullscreenCommand.CanExecute(null)).IsFalse();

            await vm.SaveSnapshotCommand.ExecuteAsync(null);
            await vm.ToggleCompactLayoutCommand.ExecuteAsync(null);
            vm.ToggleFullscreenCommand.Execute(null);

            await Assert.That(filesService.SaveSnapshotCalls).IsEmpty();
            await Assert.That(windowService.EnterCompactSizes).IsEmpty();
            await Assert.That(windowService.ExitCompactCount).IsEqualTo(0);
            await Assert.That(windowService.EnterFullScreenCount).IsEqualTo(0);
            await Assert.That(windowService.ExitFullScreenCount).IsEqualTo(0);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(windowContext);
        }
    }

    [Test]
    public async Task DesktopPlatform_EnablesShouldBeAdaptiveAndCompactAndSnapshotGuards()
    {
        (PlayerControlsViewModel vm, _, _, _, _, StubWindowService windowService, WindowContext windowContext) = CreateViewModel(isXbox: false);

        try
        {
            await Assert.That(vm.ShouldBeAdaptive).IsTrue();

            vm.IsCompact = true;
            await Assert.That(vm.ShouldBeAdaptive).IsFalse();

            vm.IsCompact = false;
            vm.HasVideo = true;
            await Assert.That(vm.SaveSnapshotCommand.CanExecute(null)).IsTrue();
            await Assert.That(vm.ToggleCompactLayoutCommand.CanExecute(null)).IsTrue();

            await vm.ToggleCompactLayoutCommand.ExecuteAsync(null);
            await Assert.That(windowService.EnterCompactSizes).HasSingleItem();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(windowContext);
        }
    }

    [Test]
    public async Task PopulateCoreServices_WithXboxPlatformInfo_GatesPlayerControlsBehavior()
    {
        var filesService = new RecordingFilesService();
        var windowService = new StubWindowService();
        var mediaPlayer = new TestMediaPlayer { PlaybackState = MediaPlaybackState.Playing };

        var services = new ServiceCollection();
        ServiceHelpers.PopulateCoreServices(services);
        services.AddLogging();
        services.AddSingleton<ISettingsStorage>(new SettingsStorage(new PropertySet()));
        services.AddSingleton<IPlatformInfoService>(new StubPlatformInfoService(isXbox: true));
        services.AddSingleton<IFilesService>(filesService);
        services.AddSingleton<IWindowService>(windowService);
        services.AddSingleton<IPlayQueueCoordinator>(new StubPlayQueueCoordinator());

        using ServiceProvider provider = services.BuildServiceProvider();
        provider.GetRequiredService<PlayerContext>().MediaPlayer = mediaPlayer;

        PlayerControlsViewModel? vm = null;
        try
        {
            vm = provider.GetRequiredService<PlayerControlsViewModel>();
            vm.HasVideo = true;
            vm.HasActiveItem = true;

            await Assert.That(vm.ShouldBeAdaptive).IsFalse();
            await Assert.That(vm.SaveSnapshotCommand.CanExecute(null)).IsFalse();
            await Assert.That(vm.ToggleCompactLayoutCommand.CanExecute(null)).IsFalse();
            await Assert.That(vm.ToggleFullscreenCommand.CanExecute(null)).IsFalse();

            await vm.SaveSnapshotCommand.ExecuteAsync(null);
            await vm.ToggleCompactLayoutCommand.ExecuteAsync(null);
            vm.ToggleFullscreenCommand.Execute(null);

            await Assert.That(filesService.SaveSnapshotCalls).IsEmpty();
            await Assert.That(windowService.EnterCompactSizes).IsEmpty();
            await Assert.That(windowService.EnterFullScreenCount).IsEqualTo(0);
        }
        finally
        {
            if (vm is not null) WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }
}
