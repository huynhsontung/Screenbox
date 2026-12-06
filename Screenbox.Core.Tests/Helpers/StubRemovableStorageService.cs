using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Models;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubRemovableStorageService : IRemovableStorageService
{
    public event EventHandler? DrivesChanged;

    public IReadOnlyList<RemovableDriveInfo> Drives { get; set; } = Array.Empty<RemovableDriveInfo>();

    public int GetDrivesCallCount { get; private set; }

    public int StartWatchingCallCount { get; private set; }

    public int StopWatchingCallCount { get; private set; }

    public Task<IReadOnlyList<RemovableDriveInfo>> GetDrivesAsync(CancellationToken cancellationToken = default)
    {
        GetDrivesCallCount++;
        return Task.FromResult(Drives);
    }

    public void StartWatching()
    {
        StartWatchingCallCount++;
    }

    public void StopWatching()
    {
        StopWatchingCallCount++;
    }

    public void RaiseDrivesChanged() => DrivesChanged?.Invoke(this, EventArgs.Empty);
}
