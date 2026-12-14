using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Media;
using Windows.Media.Playback;
using Windows.System;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed partial class PlayerElementViewModelTests
{
    private sealed class RecordingDisplayRequestService : IDisplayRequestService
    {
        public int ActiveCount { get; private set; }
        public bool IsActive => ActiveCount > 0;
        public int ReleaseAllCalls { get; private set; }

        public void RequestActive() => ActiveCount++;

        public void RequestRelease()
        {
            if (ActiveCount > 0)
            {
                ActiveCount--;
            }
        }

        public void ReleaseAll()
        {
            ReleaseAllCalls++;
            ActiveCount = 0;
        }
    }

    private sealed partial class StubSmtcService : ISystemMediaTransportControlsService, IDisposable
    {
        private readonly MediaPlayer _winRtPlayer = new();
        public SystemMediaTransportControls TransportControls => _winRtPlayer.SystemMediaTransportControls;
        public Task UpdateTransportControlsDisplayAsync(MediaViewModel? item) => Task.CompletedTask;
        public void UpdatePlaybackPosition(TimeSpan position, TimeSpan startTime, TimeSpan endTime) { }
        public void UpdatePlaybackStatus(MediaPlaybackState state) { }
        public void ClosePlayback() { }
        public void Dispose() => _winRtPlayer.Dispose();
    }

    private static Task RunOnDispatcherAsync(DispatcherQueue queue, Action action)
    {
        var tcs = new TaskCompletionSource();
        if (!queue.TryEnqueue(() =>
            {
                try
                {
                    action();
                    tcs.SetResult();
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }))
        {
            tcs.SetException(new InvalidOperationException("Failed to enqueue onto DispatcherQueue."));
        }

        return tcs.Task;
    }

    private static Task FlushDispatcherAsync(DispatcherQueue queue)
    {
        var tcs = new TaskCompletionSource();
        if (!queue.TryEnqueue(DispatcherQueuePriority.Low, () => tcs.SetResult()))
        {
            tcs.SetException(new InvalidOperationException("Failed to flush DispatcherQueue."));
        }

        return tcs.Task;
    }

    private static async Task InitializeMediaPlayerAsync(
        PlayerElementViewModel vm,
        PlayerContext playerContext,
        TestMediaPlayer expectedPlayer)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(PlayerContext.MediaPlayer) &&
                ReferenceEquals(playerContext.MediaPlayer, expectedPlayer))
            {
                tcs.TrySetResult();
            }
        }

        playerContext.PropertyChanged += OnPropertyChanged;
        try
        {
            vm.Initialize([]);
            if (ReferenceEquals(playerContext.MediaPlayer, expectedPlayer))
            {
                tcs.TrySetResult();
            }

            await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            playerContext.PropertyChanged -= OnPropertyChanged;
        }
    }

    [Test]
    public async Task SwitchFromVideoToAudioBeforeNaturalVideoSizeReset_ReleasesWakeLockImmediately()
    {
        var controller = DispatcherQueueController.CreateOnDedicatedThread();
        var displayRequestService = new RecordingDisplayRequestService();
        using var smtc = new StubSmtcService();
        var playerContext = new PlayerContext();
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var mediaPlayer = new TestMediaPlayer();
        PlayerElementViewModel? vm = null;

        try
        {
            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                vm = new PlayerElementViewModel(
                    playerContext,
                    new TestPlayerService(mediaPlayer),
                    playerSettings,
                    smtc,
                    displayRequestService,
                    NullLogger<PlayerElementViewModel>.Instance);
            });
            await InitializeMediaPlayerAsync(vm!, playerContext, mediaPlayer);

            var videoItem = new TestPlaybackItem(new UriMediaSource(new Uri("https://example.com/video.mp4")));
            var audioItem = new TestPlaybackItem(new UriMediaSource(new Uri("https://example.com/audio.mp3")));

            mediaPlayer.RaisePlaybackItemChanged(videoItem);
            mediaPlayer.NaturalVideoWidth = 1920;
            mediaPlayer.NaturalVideoHeight = 1080;
            mediaPlayer.RaiseNaturalVideoSizeChanged();
            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Playing);
            await FlushDispatcherAsync(controller.DispatcherQueue);

            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            // Switch to audio item while stale NaturalVideoHeight == 1080 has not yet been reset
            mediaPlayer.RaisePlaybackItemChanged(audioItem, videoItem);
            await FlushDispatcherAsync(controller.DispatcherQueue);

            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(0);
        }
        finally
        {
            if (vm is not null)
            {
                WeakReferenceMessenger.Default.UnregisterAll(vm);
            }

            await controller.ShutdownQueueAsync();
        }
    }

    private sealed partial class RecordingPlayerService : IPlayerService
    {
        private readonly TaskCompletionSource<string[]> _initializeArgsTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<string[]> WaitForInitializeArgsAsync() => _initializeArgsTcs.Task;

        public IMediaPlayer Initialize(string[] swapChainOptions)
        {
            _initializeArgsTcs.TrySetResult(swapChainOptions);
            return new TestMediaPlayer();
        }

        public IPlaybackItem CreatePlaybackItem(IMediaPlayer player, IMediaSource source, params string[] options) =>
            new TestPlaybackItem(source);

        public void DisposePlayer(IMediaPlayer player) { }
    }

    [Test]
    public async Task SuspendingMessage_ReleasesActiveDisplayRequest()
    {
        var controller = DispatcherQueueController.CreateOnDedicatedThread();
        var displayRequestService = new RecordingDisplayRequestService();
        using var smtc = new StubSmtcService();
        var playerContext = new PlayerContext();
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var mediaPlayer = new TestMediaPlayer();
        PlayerElementViewModel? vm = null;

        try
        {
            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                vm = new PlayerElementViewModel(
                    playerContext,
                    new TestPlayerService(mediaPlayer),
                    playerSettings,
                    smtc,
                    displayRequestService,
                    NullLogger<PlayerElementViewModel>.Instance);
            });
            await InitializeMediaPlayerAsync(vm!, playerContext, mediaPlayer);

            var videoItem = new TestPlaybackItem(new UriMediaSource(new Uri("https://example.com/video.mp4")));
            videoItem.VideoTrackList.AddTrack(new VideoTrack("1", "H264"));
            mediaPlayer.RaisePlaybackItemChanged(videoItem);
            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Playing);
            await FlushDispatcherAsync(controller.DispatcherQueue);

            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            WeakReferenceMessenger.Default.Send(new SuspendingMessage());
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(0);
            await Assert.That(displayRequestService.ReleaseAllCalls).IsEqualTo(1);
        }
        finally
        {
            if (vm is not null)
            {
                WeakReferenceMessenger.Default.UnregisterAll(vm);
            }

            await controller.ShutdownQueueAsync();
        }
    }

    [Test]
    public async Task Initialize_NonLinearVideoUpscale_PassesUpscaleModeArgumentToPlayerService()
    {
        var controller = DispatcherQueueController.CreateOnDedicatedThread();
        var displayRequestService = new RecordingDisplayRequestService();
        using var smtc = new StubSmtcService();
        var playerContext = new PlayerContext();
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage())
        {
            VideoUpscale = Screenbox.Core.Enums.VideoUpscaleOption.Super
        };
        var playerService = new RecordingPlayerService();
        PlayerElementViewModel? vm = null;

        try
        {
            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                vm = new PlayerElementViewModel(
                    playerContext,
                    playerService,
                    playerSettings,
                    smtc,
                    displayRequestService,
                    NullLogger<PlayerElementViewModel>.Instance);
            });

            vm!.Initialize(["--swapchain-option=1"]);
            string[] capturedArgs = await playerService.WaitForInitializeArgsAsync().WaitAsync(TimeSpan.FromSeconds(5));

            await Assert.That(capturedArgs).Contains("--d3d11-upscale-mode=super");
            await Assert.That(capturedArgs).Contains("--swapchain-option=1");
        }
        finally
        {
            if (vm is not null)
            {
                WeakReferenceMessenger.Default.UnregisterAll(vm);
            }

            await controller.ShutdownQueueAsync();
        }
    }

    [Test]
    public async Task Initialize_LinearVideoUpscale_OmitsUpscaleModeArgument()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        var displayRequestService = new RecordingDisplayRequestService();
        using var smtc = new StubSmtcService();
        var playerContext = new PlayerContext();
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage())
        {
            VideoUpscale = Screenbox.Core.Enums.VideoUpscaleOption.Linear
        };
        var playerService = new RecordingPlayerService();
        PlayerElementViewModel? vm = null;

        try
        {
            await dispatcher.RunAsync(() =>
            {
                vm = new PlayerElementViewModel(
                    playerContext,
                    playerService,
                    playerSettings,
                    smtc,
                    displayRequestService,
                    NullLogger<PlayerElementViewModel>.Instance);
            });

            vm!.Initialize(["--swapchain-option=1"]);
            string[] capturedArgs = await playerService.WaitForInitializeArgsAsync().WaitAsync(TimeSpan.FromSeconds(5));

            bool hasUpscaleArg = Array.Exists(
                capturedArgs,
                arg => arg.StartsWith("--d3d11-upscale-mode", StringComparison.OrdinalIgnoreCase));
            await Assert.That(hasUpscaleArg).IsFalse();
            await Assert.That(capturedArgs).Contains("--swapchain-option=1");
        }
        finally
        {
            if (vm is not null)
            {
                WeakReferenceMessenger.Default.UnregisterAll(vm);
            }
        }
    }

    [Test]
    public async Task PlaySuspendResumeAndEnd_MaintainsBalancedDisplayRequest()
    {
        var controller = DispatcherQueueController.CreateOnDedicatedThread();
        var displayRequestService = new RecordingDisplayRequestService();
        using var smtc = new StubSmtcService();
        var playerContext = new PlayerContext();
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var mediaPlayer = new TestMediaPlayer();
        PlayerElementViewModel? vm = null;

        try
        {
            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                vm = new PlayerElementViewModel(
                    playerContext,
                    new TestPlayerService(mediaPlayer),
                    playerSettings,
                    smtc,
                    displayRequestService,
                    NullLogger<PlayerElementViewModel>.Instance);
            });
            await InitializeMediaPlayerAsync(vm!, playerContext, mediaPlayer);

            var videoItem = new TestPlaybackItem(new UriMediaSource(new Uri("https://example.com/movie.mp4")));
            videoItem.VideoTrackList.AddTrack(new VideoTrack("1", "HEVC"));

            mediaPlayer.RaisePlaybackItemChanged(videoItem);
            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Playing);
            await FlushDispatcherAsync(controller.DispatcherQueue);
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            WeakReferenceMessenger.Default.Send(new SuspendingMessage());
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(0);

            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Playing);
            await FlushDispatcherAsync(controller.DispatcherQueue);
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            mediaPlayer.RaisePlaybackItemChanged(null, videoItem);
            await FlushDispatcherAsync(controller.DispatcherQueue);
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(0);
        }
        finally
        {
            if (vm is not null)
            {
                WeakReferenceMessenger.Default.UnregisterAll(vm);
            }

            await controller.ShutdownQueueAsync();
        }
    }

    [Test]
    public async Task OsdHideShow_KeepsDisplayRequestActive_AndPauseEndReleaseToZero()
    {
        var controller = DispatcherQueueController.CreateOnDedicatedThread();
        var displayRequestService = new RecordingDisplayRequestService();
        using var smtc = new StubSmtcService();
        var playerContext = new PlayerContext();
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var mediaPlayer = new TestMediaPlayer();
        PlayerElementViewModel? vm = null;

        try
        {
            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                vm = new PlayerElementViewModel(
                    playerContext,
                    new TestPlayerService(mediaPlayer),
                    playerSettings,
                    smtc,
                    displayRequestService,
                    NullLogger<PlayerElementViewModel>.Instance);
            });
            await InitializeMediaPlayerAsync(vm!, playerContext, mediaPlayer);

            var videoItem = new TestPlaybackItem(new UriMediaSource(new Uri("https://example.com/movie.mkv")));
            videoItem.VideoTrackList.AddTrack(new VideoTrack("1", "H264"));

            mediaPlayer.RaisePlaybackItemChanged(videoItem);
            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Playing);
            await FlushDispatcherAsync(controller.DispatcherQueue);
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            WeakReferenceMessenger.Default.Send(new PlayerControlsVisibilityChangedMessage(false));
            WeakReferenceMessenger.Default.Send(new PlayerControlsVisibilityChangedMessage(true));
            await FlushDispatcherAsync(controller.DispatcherQueue);
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Paused, MediaPlaybackState.Playing);
            await FlushDispatcherAsync(controller.DispatcherQueue);
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(0);

            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Playing, MediaPlaybackState.Paused);
            await FlushDispatcherAsync(controller.DispatcherQueue);
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.None, MediaPlaybackState.Playing);
            await FlushDispatcherAsync(controller.DispatcherQueue);
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(0);
        }
        finally
        {
            if (vm is not null)
            {
                WeakReferenceMessenger.Default.UnregisterAll(vm);
            }

            await controller.ShutdownQueueAsync();
        }
    }
}
