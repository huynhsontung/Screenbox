using System;
using System.IO;
using System.Threading.Tasks;
using Screenbox.Core.Tests.Helpers;
using Windows.Storage;
using Windows.System;

namespace Screenbox.Core.Tests;

public class DispatcherQueueTests
{
    [Test]
    public async Task DispatcherQueue_ShouldNotBeNull_WhenInitializedByGlobalHook()
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        await Assert.That(queue).IsNotNull();

        var timer = queue!.CreateTimer();
        await Assert.That(timer).IsNotNull();
    }

    [Test]
    public async Task EnsureDispatcherQueue_AfterThreadHop_RestoresQueueWithoutHangingAwaitOrWinRtCalls()
    {
        using var fixture = new TestDirectoryFixture();
        string filePath = Path.Combine(fixture.DirectoryPath, "probe.txt");
        await File.WriteAllTextAsync(filePath, "ok");

        await Task.Run(() =>
        {
            DispatcherQueueTestHelper.EnsureDispatcherQueue();
            var queue = DispatcherQueue.GetForCurrentThread();
            if (queue is null)
            {
                throw new InvalidOperationException("DispatcherQueue was null after EnsureDispatcherQueue().");
            }

            var timer = queue.CreateTimer();
            if (timer is null)
            {
                throw new InvalidOperationException("DispatcherQueue.CreateTimer() returned null.");
            }
        }).WaitAsync(TimeSpan.FromSeconds(5));

        DispatcherQueueTestHelper.EnsureDispatcherQueue();
        await Task.Delay(10).WaitAsync(TimeSpan.FromSeconds(5));

        StorageFile file = await StorageFile.GetFileFromPathAsync(filePath).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.That(file.Path).IsEqualTo(filePath);
    }

    [Test]
    public async Task CreateDedicatedDispatcher_ExecutesTryEnqueueCallbacksAndShutsDownCleanly()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        int executed = 0;

        await dispatcher.RunAsync(() => executed++);
        bool queued = dispatcher.DispatcherQueue.TryEnqueue(() => executed++);
        await dispatcher.FlushAsync();

        await Assert.That(queued).IsTrue();
        await Assert.That(executed).IsEqualTo(2);
    }
}
