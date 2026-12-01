using System;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Helpers;
using Screenbox.Core.Services;
using Windows.Media.Playback;

namespace Screenbox.Core.Tests.Helpers;

public sealed class DisplayRequestTrackerTests
{
    private sealed class FakeDisplayRequestService : IDisplayRequestService
    {
        private readonly object _lock = new();
        private int _activeCount;
        private int _underflowCount;
        private int _requestActiveCalls;
        private int _requestReleaseCalls;
        private int _releaseAllCalls;

        public int ActiveCount
        {
            get
            {
                lock (_lock)
                {
                    return _activeCount;
                }
            }
        }

        public int UnderflowCount
        {
            get
            {
                lock (_lock)
                {
                    return _underflowCount;
                }
            }
        }

        public bool IsActive => ActiveCount > 0;

        public int RequestActiveCalls
        {
            get
            {
                lock (_lock)
                {
                    return _requestActiveCalls;
                }
            }
        }

        public int RequestReleaseCalls
        {
            get
            {
                lock (_lock)
                {
                    return _requestReleaseCalls;
                }
            }
        }

        public int ReleaseAllCalls
        {
            get
            {
                lock (_lock)
                {
                    return _releaseAllCalls;
                }
            }
        }

        public void RequestActive()
        {
            lock (_lock)
            {
                _requestActiveCalls++;
                _activeCount++;
            }
        }

        public void RequestRelease()
        {
            lock (_lock)
            {
                _requestReleaseCalls++;
                if (_activeCount > 0)
                {
                    _activeCount--;
                }
                else
                {
                    _underflowCount++;
                }
            }
        }

        public void ReleaseAll()
        {
            lock (_lock)
            {
                _releaseAllCalls++;
                _activeCount = 0;
            }
        }
    }

    [Test]
    public async Task VideoPlaybackTransitions_AcquireSingleHoldAndReleaseOnPauseOrStop()
    {
        var service = new FakeDisplayRequestService();
        var tracker = new DisplayRequestTracker(service);

        tracker.UpdatePlaybackState(MediaPlaybackState.Opening, hasVideo: true);
        tracker.UpdatePlaybackState(MediaPlaybackState.Buffering, hasVideo: true);
        tracker.UpdatePlaybackState(MediaPlaybackState.Playing, hasVideo: true);

        await Assert.That(tracker.IsActive).IsTrue();
        await Assert.That(service.ActiveCount).IsEqualTo(1);
        await Assert.That(service.RequestActiveCalls).IsEqualTo(1);

        tracker.UpdatePlaybackState(MediaPlaybackState.Paused, hasVideo: true);

        await Assert.That(tracker.IsActive).IsFalse();
        await Assert.That(service.ActiveCount).IsEqualTo(0);
        await Assert.That(service.RequestReleaseCalls).IsEqualTo(1);

        tracker.UpdatePlaybackState(MediaPlaybackState.Playing, hasVideo: true);
        await Assert.That(service.ActiveCount).IsEqualTo(1);

        tracker.UpdatePlaybackState(MediaPlaybackState.None, hasVideo: true);
        await Assert.That(tracker.IsActive).IsFalse();
        await Assert.That(service.ActiveCount).IsEqualTo(0);
    }

    [Test]
    public async Task AudioOnlyPlayback_DoesNotAcquireDisplayRequest()
    {
        var service = new FakeDisplayRequestService();
        var tracker = new DisplayRequestTracker(service);

        tracker.UpdatePlaybackState(MediaPlaybackState.Opening, hasVideo: false);
        tracker.UpdatePlaybackState(MediaPlaybackState.Buffering, hasVideo: false);
        tracker.UpdatePlaybackState(MediaPlaybackState.Playing, hasVideo: false);

        await Assert.That(tracker.IsActive).IsFalse();
        await Assert.That(service.ActiveCount).IsEqualTo(0);
        await Assert.That(service.RequestActiveCalls).IsEqualTo(0);
    }

    [Test]
    public async Task LateVideoMetadataArrival_AcquiresOnceNaturalVideoSizeAvailable()
    {
        var service = new FakeDisplayRequestService();
        var tracker = new DisplayRequestTracker(service);

        tracker.UpdatePlaybackState(MediaPlaybackState.Playing, hasVideo: false);
        await Assert.That(service.ActiveCount).IsEqualTo(0);

        tracker.UpdatePlaybackState(MediaPlaybackState.Playing, hasVideo: true);
        await Assert.That(service.ActiveCount).IsEqualTo(1);

        tracker.UpdatePlaybackState(MediaPlaybackState.Playing, hasVideo: false);
        await Assert.That(service.ActiveCount).IsEqualTo(0);
    }

    [Test]
    public async Task ResetAndSuspend_ReleaseActiveHoldsWithoutUnderflow()
    {
        var service = new FakeDisplayRequestService();
        var tracker = new DisplayRequestTracker(service);

        tracker.Reset();
        await Assert.That(service.ActiveCount).IsEqualTo(0);
        await Assert.That(service.RequestReleaseCalls).IsEqualTo(0);

        tracker.UpdatePlaybackState(MediaPlaybackState.Playing, hasVideo: true);
        await Assert.That(service.ActiveCount).IsEqualTo(1);

        tracker.OnSuspending();
        await Assert.That(tracker.IsActive).IsFalse();
        await Assert.That(service.ActiveCount).IsEqualTo(0);
        await Assert.That(service.ReleaseAllCalls).IsEqualTo(1);

        tracker.Reset();
        await Assert.That(service.ActiveCount).IsEqualTo(0);
    }

    [Test]
    public async Task PlaySuspendResumeAndEnd_MaintainsBalancedRefCountWithoutUnderflow()
    {
        var service = new FakeDisplayRequestService();
        var tracker = new DisplayRequestTracker(service);

        tracker.UpdatePlaybackState(MediaPlaybackState.Playing, hasVideo: true);
        await Assert.That(tracker.IsActive).IsTrue();
        await Assert.That(service.ActiveCount).IsEqualTo(1);

        tracker.OnSuspending();
        await Assert.That(tracker.IsActive).IsFalse();
        await Assert.That(service.ActiveCount).IsEqualTo(0);

        tracker.UpdatePlaybackState(MediaPlaybackState.Playing, hasVideo: true);
        await Assert.That(tracker.IsActive).IsTrue();
        await Assert.That(service.ActiveCount).IsEqualTo(1);

        tracker.UpdatePlaybackState(MediaPlaybackState.None, hasVideo: false);
        tracker.Reset();
        await Assert.That(tracker.IsActive).IsFalse();
        await Assert.That(service.ActiveCount).IsEqualTo(0);
        await Assert.That(service.UnderflowCount).IsEqualTo(0);
    }

    [Test]
    public async Task ConcurrentPlaybackUpdatesResetAndSuspend_MaintainBalancedRefCountWithoutUnderflow()
    {
        var service = new FakeDisplayRequestService();
        var tracker = new DisplayRequestTracker(service);
        const int threadCount = 8;
        const int iterationsPerThread = 250;
        using var startGate = new ManualResetEventSlim(false);
        var tasks = new Task[threadCount];

        for (int t = 0; t < threadCount; t++)
        {
            int threadId = t;
            tasks[t] = Task.Run(() =>
            {
                var rng = new Random(1000 + threadId);
                startGate.Wait();
                for (int i = 0; i < iterationsPerThread; i++)
                {
                    int op = rng.Next(6);
                    switch (op)
                    {
                        case 0:
                            tracker.UpdatePlaybackState(MediaPlaybackState.Playing, hasVideo: true);
                            break;
                        case 1:
                            tracker.UpdatePlaybackState(MediaPlaybackState.Buffering, hasVideo: true);
                            break;
                        case 2:
                            tracker.UpdatePlaybackState(MediaPlaybackState.Paused, hasVideo: true);
                            break;
                        case 3:
                            tracker.UpdatePlaybackState(MediaPlaybackState.Playing, hasVideo: false);
                            break;
                        case 4:
                            tracker.Reset();
                            break;
                        case 5:
                            tracker.OnSuspending();
                            break;
                    }
                }
            });
        }

        startGate.Set();
        await Task.WhenAll(tasks);
        tracker.Reset();

        await Assert.That(service.UnderflowCount).IsEqualTo(0);
        await Assert.That(tracker.IsActive).IsFalse();
        await Assert.That(service.ActiveCount).IsEqualTo(0);
    }
}
