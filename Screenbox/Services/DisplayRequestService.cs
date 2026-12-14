using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;
using System;
using Windows.System;
using Windows.System.Display;

namespace Screenbox.Services;

/// <summary>
/// UWP implementation of <see cref="IDisplayRequestService"/> that wraps <see cref="DisplayRequest"/>
/// with thread-safe reference counting and automatic release on application suspension.
/// </summary>
public sealed class DisplayRequestService : IDisplayRequestService, IRecipient<SuspendingMessage>
{
    private readonly object _lock = new();
    private readonly DispatcherQueue? _dispatcherQueue;
    private DisplayRequest? _displayRequest;
    private int _activeCount;
    private int _desiredCount;
    private long _suspendEpoch;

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

    public bool IsActive => ActiveCount > 0;

    public DisplayRequestService()
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        WeakReferenceMessenger.Default.Register(this);
    }

    public void RequestActive()
    {
        long epoch;
        lock (_lock)
        {
            _desiredCount++;
            epoch = _suspendEpoch;
        }

        RunOnUiThread(() => ReconcileOnUiThread(epoch));
    }

    public void RequestRelease()
    {
        long epoch;
        lock (_lock)
        {
            if (_desiredCount > 0)
            {
                _desiredCount--;
            }

            epoch = _suspendEpoch;
        }

        RunOnUiThread(() => ReconcileOnUiThread(epoch));
    }

    public void ReleaseAll()
    {
        long epoch;
        lock (_lock)
        {
            _desiredCount = 0;
            _suspendEpoch++;
            epoch = _suspendEpoch;
        }

        RunOnUiThread(() => ReconcileOnUiThread(epoch));
    }

    public void Receive(SuspendingMessage message)
    {
        ReleaseAll();
    }

    private void ReconcileOnUiThread(long epoch)
    {
        lock (_lock)
        {
            // Skip queued pre-suspend callbacks if ReleaseAll() advanced the epoch in between.
            if (epoch != _suspendEpoch)
            {
                return;
            }

            while (_activeCount < _desiredCount)
            {
                try
                {
                    _displayRequest ??= new DisplayRequest();
                    _displayRequest.RequestActive();
                    _activeCount++;
                }
                catch (Exception)
                {
                    _desiredCount = _activeCount;
                    break;
                }
            }

            while (_activeCount > _desiredCount)
            {
                try
                {
                    _displayRequest?.RequestRelease();
                }
                catch (Exception)
                {
                    // Ignore platform failures when releasing
                }
                finally
                {
                    _activeCount--;
                }
            }
        }
    }

    private void RunOnUiThread(Action action)
    {
        if (_dispatcherQueue is null || _dispatcherQueue.HasThreadAccess)
        {
            action();
            return;
        }

        _dispatcherQueue.TryEnqueue(() => action());
    }
}
