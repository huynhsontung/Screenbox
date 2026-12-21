using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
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
using Windows.Foundation;
using Windows.Media.Playback;
using Windows.System;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class PlayerPageViewModelTests
{
    private static (PlayerPageViewModel ViewModel, StubWindowService WindowService, PlayerSettingsContext PlayerSettings, StubPlayerFocusService FocusService, TestMediaPlayer MediaPlayer, object Recipient) CreateViewModel(bool isXbox = true)
    {
        object recipient = new();
        WeakReferenceMessenger.Default.Register<NavigationViewDisplayModeRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(NavigationViewDisplayMode.Expanded));

        var windowService = new StubWindowService();
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var platformInfo = new StubPlatformInfoService(isXbox);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var queueService = new StubQueueService();
        var metadataService = new TestMetadataService();
        var filesService = new RecordingFilesService();
        var thumbnailService = new MediaThumbnailService(filesService, NullLogger<MediaThumbnailService>.Instance);
        var mediaPlayer = new TestMediaPlayer();
        var playerContext = new PlayerContext { MediaPlayer = mediaPlayer };
        var navigationService = new RecordingNavigationService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());
        var focusService = new StubPlayerFocusService();

        var vm = new PlayerPageViewModel(
            windowService,
            playerSettings,
            generalSettings,
            queueService,
            metadataService,
            metadataService,
            thumbnailService,
            playerContext,
            navigationService,
            mediaFactory,
            focusService,
            platformInfo);

        return (vm, windowService, playerSettings, focusService, mediaPlayer, recipient);
    }

    [Test]
    public async Task GoBack_TransitionsPlayerVisibilityBasedOnQueueAndViewMode()
    {
        (PlayerPageViewModel vm, StubWindowService windowService, _, _, _, object recipient) = CreateViewModel();
        QueueSession activeQueue = new(new MediaViewModel(new UriMediaSource(new Uri("https://example.com/movie.mkv"))));
        bool useEmptyQueue = false;
        WeakReferenceMessenger.Default.Register<QueueRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(useEmptyQueue ? new QueueSession() : activeQueue));

        try
        {
            vm.PlayerVisibility = PlayerVisibilityState.Visible;
            vm.GoBack();
            await Assert.That(vm.PlayerVisibility).IsEqualTo(PlayerVisibilityState.Minimal);

            vm.PlayerVisibility = PlayerVisibilityState.Visible;
            useEmptyQueue = true;
            vm.GoBack();
            await Assert.That(vm.PlayerVisibility).IsEqualTo(PlayerVisibilityState.Hidden);

            windowService.ViewMode = WindowViewMode.FullScreen;
            vm.GoBack();
            await Assert.That(windowService.ExitFullScreenCount).IsEqualTo(1);

            windowService.ViewMode = WindowViewMode.Compact;
            vm.GoBack();
            await Assert.That(windowService.ExitCompactCount).IsEqualTo(1);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task TryHideControls_RespectsUserInitiatedPauseOverridePopupAndQuickOptionsGuards()
    {
        (PlayerPageViewModel vm, _, PlayerSettingsContext playerSettings, StubPlayerFocusService focusService, _, object recipient) = CreateViewModel();

        try
        {
            playerSettings.ShowControls = true;
            vm.PlayerVisibility = PlayerVisibilityState.Visible;
            vm.AudioOnly = false;
            vm.IsPlaying = false;
            vm.ControlsHidden = false;

            await Assert.That(vm.TryHideControls(skipFocusCheck: true, userInitiated: false)).IsFalse();
            await Assert.That(vm.ControlsHidden).IsFalse();

            await Assert.That(vm.TryHideControls(skipFocusCheck: true, userInitiated: true)).IsTrue();
            await Assert.That(vm.ControlsHidden).IsTrue();

            vm.ControlsHidden = false;
            vm.IsPlaying = true;
            focusService.HasBlockingPopupOrEngagedSlider = true;
            await Assert.That(vm.TryHideControls(skipFocusCheck: false, userInitiated: false)).IsFalse();
            await Assert.That(vm.TryHideControls(skipFocusCheck: true, userInitiated: false)).IsTrue();

            vm.ControlsHidden = false;
            WeakReferenceMessenger.Default.Send(new PlayerQuickOptionsVisibilityChangedMessage(true));
            await Assert.That(vm.IsQuickOptionsOpen).IsTrue();
            await Assert.That(vm.TryHideControls(skipFocusCheck: true, userInitiated: true)).IsFalse();

            WeakReferenceMessenger.Default.Send(new PlayerQuickOptionsVisibilityChangedMessage(false));
            await Assert.That(vm.IsQuickOptionsOpen).IsFalse();

            focusService.SetInputPaneOpen(true);
            await Assert.That(vm.TryHideControls(skipFocusCheck: true, userInitiated: true)).IsFalse();

            focusService.SetInputPaneOpen(false);
            await Assert.That(vm.TryHideControls(skipFocusCheck: true, userInitiated: true)).IsTrue();
            await Assert.That(vm.ControlsHidden).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task QuickOptionsAndPlayerVisibilityTransitions_SyncOpenStateAndControlsVisibility()
    {
        (PlayerPageViewModel vm, _, _, _, _, object recipient) = CreateViewModel();
        List<bool> quickOptionsMessages = [];
        WeakReferenceMessenger.Default.Register<PlayerQuickOptionsVisibilityChangedMessage>(
            recipient,
            (_, msg) => quickOptionsMessages.Add(msg.IsOpen));

        try
        {
            vm.PlayerVisibility = PlayerVisibilityState.Visible;
            vm.ControlsHidden = true;

            WeakReferenceMessenger.Default.Send(new PlayerQuickOptionsVisibilityChangedMessage(true));
            await Assert.That(vm.IsQuickOptionsOpen).IsTrue();
            await Assert.That(vm.ControlsHidden).IsFalse();

            vm.PlayerVisibility = PlayerVisibilityState.Minimal;
            await Assert.That(vm.IsQuickOptionsOpen).IsFalse();
            await Assert.That(quickOptionsMessages.Count).IsEqualTo(2);
            await Assert.That(quickOptionsMessages[1]).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task QuickOptionsVisibilityMessage_WhenNotVisible_IgnoresOpenRequest()
    {
        (PlayerPageViewModel vm, _, _, _, _, object recipient) = CreateViewModel();

        try
        {
            vm.PlayerVisibility = PlayerVisibilityState.Hidden;
            WeakReferenceMessenger.Default.Send(new PlayerQuickOptionsVisibilityChangedMessage(true));
            await Assert.That(vm.IsQuickOptionsOpen).IsFalse();

            vm.PlayerVisibility = PlayerVisibilityState.Minimal;
            WeakReferenceMessenger.Default.Send(new PlayerQuickOptionsVisibilityChangedMessage(true));
            await Assert.That(vm.IsQuickOptionsOpen).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task FocusChanged_WhenOnHiddenTargetOrWithinOverride_DoesNotShowControls()
    {
        (PlayerPageViewModel vm, _, PlayerSettingsContext playerSettings, StubPlayerFocusService focusService, _, object recipient) = CreateViewModel();

        try
        {
            playerSettings.ShowControls = true;
            vm.PlayerVisibility = PlayerVisibilityState.Visible;
            vm.AudioOnly = false;
            vm.IsPlaying = true;
            vm.ControlsHidden = false;

            await Assert.That(vm.TryHideControls(skipFocusCheck: true, userInitiated: true)).IsTrue();
            await Assert.That(vm.ControlsHidden).IsTrue();

            focusService.RaiseFocusChanged();
            await Assert.That(vm.ControlsHidden).IsTrue();

            await Task.Delay(450);

            focusService.IsFocusOnHiddenTarget = true;
            focusService.RaiseFocusChanged();
            await Assert.That(vm.ControlsHidden).IsTrue();

            focusService.IsFocusOnHiddenTarget = false;
            focusService.RaiseFocusChanged();
            await Assert.That(vm.ControlsHidden).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task TryHideControls_AudioOnlyShowVisualizerAndQuickOptionsInteractionGuards_BehaveCorrectly()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        PlayerPageViewModel? vm = null;
        PlayerSettingsContext? playerSettings = null;
        object? recipient = null;

        try
        {
            (vm, _, playerSettings, _, _, recipient) = await dispatcher.RunAsync(() => CreateViewModel(isXbox: false));
            playerSettings.ShowControls = true;
            playerSettings.ControlsHideDelay = 1;
            playerSettings.LivelyActivePath = string.Empty;

            var audioSource = new UriMediaSource(new Uri("https://example.com/song.mp3"));
            var audioItem = new MediaViewModel(audioSource, new MediaInfo(Screenbox.Core.Enums.MediaPlaybackType.Music));
            WeakReferenceMessenger.Default.Send(new QueueCurrentItemChangedMessage(audioItem));
            await dispatcher.FlushAsync();

            await Assert.That(vm.AudioOnly).IsTrue();
            await Assert.That(vm.ShowVisualizer).IsFalse();

            await dispatcher.RunAsync(() =>
            {
                vm.PlayerVisibility = PlayerVisibilityState.Visible;
                vm.IsPlaying = true;
                vm.ControlsHidden = false;
            });
            await Assert.That(vm.TryHideControls(skipFocusCheck: true, userInitiated: true)).IsFalse();
            await Assert.That(vm.ControlsHidden).IsFalse();

            var videoItem = new MediaViewModel(
                new UriMediaSource(new Uri("https://example.com/video.mp4")),
                new MediaInfo(Screenbox.Core.Enums.MediaPlaybackType.Video));
            WeakReferenceMessenger.Default.Send(new QueueCurrentItemChangedMessage(videoItem));
            await dispatcher.FlushAsync();
            await Assert.That(vm.AudioOnly).IsFalse();

            WeakReferenceMessenger.Default.Send(new PlayerQuickOptionsVisibilityChangedMessage(true));
            await Assert.That(vm.IsQuickOptionsOpen).IsTrue();

            await dispatcher.RunAsync(() => vm.NotifyControlsInteraction());
            await Task.Delay(1200);
            await dispatcher.FlushAsync();
            await Assert.That(vm.ControlsHidden).IsFalse();
        }
        finally
        {
            if (vm is not null)
            {
                WeakReferenceMessenger.Default.UnregisterAll(vm);
            }

            if (recipient is not null)
            {
                WeakReferenceMessenger.Default.UnregisterAll(recipient);
            }
        }
    }

    [Test]
    public async Task XboxPlatform_DisablesVisualizerWithLivelyPathAndIgnoresResizeKey()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        PlayerPageViewModel? xboxVm = null;
        object? xboxRecipient = null;

        try
        {
            (xboxVm, StubWindowService xboxWindow, PlayerSettingsContext xboxPlayerSettings, _, TestMediaPlayer xboxPlayer, xboxRecipient) =
                await dispatcher.RunAsync(() => CreateViewModel(isXbox: true));
            xboxPlayer.NaturalVideoWidth = 1920;
            xboxPlayer.NaturalVideoHeight = 1080;
            xboxPlayerSettings.LivelyActivePath = @"C:\viz\preset";

            await dispatcher.RunAsync(() => xboxVm.AudioOnly = true);
            WeakReferenceMessenger.Default.Send(new VisualizerChangedMessage(@"C:\viz\preset"));
            await Assert.That(xboxVm.ShowVisualizer).IsFalse();

            var audioItem = new MediaViewModel(
                new UriMediaSource(new Uri("https://example.com/song.mp3")),
                new MediaInfo(Screenbox.Core.Enums.MediaPlaybackType.Music));
            WeakReferenceMessenger.Default.Send(new QueueCurrentItemChangedMessage(audioItem));
            await dispatcher.FlushAsync();
            await Assert.That(xboxVm.AudioOnly).IsTrue();
            await Assert.That(xboxVm.ShowVisualizer).IsFalse();

            await dispatcher.RunAsync(() => xboxVm.HandleResizeKey(VirtualKey.Number1, VirtualKeyModifiers.None, new Size(1280, 720)));
            await Assert.That(xboxWindow.ResizeCalls).IsEmpty();
        }
        finally
        {
            if (xboxVm is not null) WeakReferenceMessenger.Default.UnregisterAll(xboxVm);
            if (xboxRecipient is not null) WeakReferenceMessenger.Default.UnregisterAll(xboxRecipient);
        }

        PlayerPageViewModel? desktopVm = null;
        object? desktopRecipient = null;

        try
        {
            (desktopVm, _, PlayerSettingsContext desktopPlayerSettings, _, _, desktopRecipient) =
                await dispatcher.RunAsync(() => CreateViewModel(isXbox: false));
            desktopPlayerSettings.LivelyActivePath = @"C:\viz\preset";
            await dispatcher.RunAsync(() => desktopVm.AudioOnly = true);
            WeakReferenceMessenger.Default.Send(new VisualizerChangedMessage(@"C:\viz\preset"));
            await Assert.That(desktopVm.ShowVisualizer).IsTrue();
        }
        finally
        {
            if (desktopVm is not null) WeakReferenceMessenger.Default.UnregisterAll(desktopVm);
            if (desktopRecipient is not null) WeakReferenceMessenger.Default.UnregisterAll(desktopRecipient);
        }
    }
}
