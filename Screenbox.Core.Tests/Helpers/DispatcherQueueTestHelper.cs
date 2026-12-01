using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.System;

namespace Screenbox.Core.Tests.Helpers;

public static partial class DispatcherQueueTestHelper
{
    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int dwSize;
        public int threadType;
        public int apartmentType;
    }

    [LibraryImport("CoreMessaging.dll")]
    private static partial int CreateDispatcherQueueController(
        DispatcherQueueOptions options,
        out nint dispatcherQueueController);

    public static void EnsureDispatcherQueue()
    {
        if (DispatcherQueue.GetForCurrentThread() is not null)
        {
            return;
        }

        var options = new DispatcherQueueOptions
        {
            dwSize = Marshal.SizeOf<DispatcherQueueOptions>(),
            threadType = 2, // DQTYPE_THREAD_CURRENT
            apartmentType = 2 // DQTAT_COM_STA
        };

        var hr = CreateDispatcherQueueController(options, out _);
        Marshal.ThrowExceptionForHR(hr);
    }

    public static DedicatedDispatcherScope CreateDedicatedDispatcher()
    {
        return new DedicatedDispatcherScope(DispatcherQueueController.CreateOnDedicatedThread());
    }

    public sealed class DedicatedDispatcherScope : IAsyncDisposable
    {
        private readonly DispatcherQueueController _controller;

        internal DedicatedDispatcherScope(DispatcherQueueController controller)
        {
            _controller = controller;
        }

        public DispatcherQueue DispatcherQueue => _controller.DispatcherQueue;

        public Task RunAsync(Action action)
        {
            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!DispatcherQueue.TryEnqueue(() =>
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

        public Task<T> RunAsync<T>(Func<T> func)
        {
            var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!DispatcherQueue.TryEnqueue(() =>
                {
                    try
                    {
                        tcs.SetResult(func());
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

        public Task FlushAsync()
        {
            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => tcs.SetResult()))
            {
                tcs.SetException(new InvalidOperationException("Failed to flush DispatcherQueue."));
            }

            return tcs.Task;
        }

        public async ValueTask DisposeAsync()
        {
            await _controller.ShutdownQueueAsync();
        }
    }
}
