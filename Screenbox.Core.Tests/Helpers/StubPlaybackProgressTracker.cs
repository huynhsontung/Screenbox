using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubPlaybackProgressTracker : IPlaybackProgressTracker
{
    private readonly Dictionary<string, TimeSpan> _positions = new(StringComparer.OrdinalIgnoreCase);

    public bool IsLoaded { get; set; } = true;
    public DateTimeOffset LastUpdated { get; set; } = DateTimeOffset.MinValue;
    public int SaveCount { get; private set; }
    public int LoadCount { get; private set; }
    public int ClearAllCount { get; private set; }

    public void UpdateProgress(string location, TimeSpan position)
    {
        _positions[location] = position;
        LastUpdated = DateTimeOffset.Now;
    }

    public TimeSpan GetPosition(string location) =>
        _positions.TryGetValue(location, out TimeSpan position) ? position : TimeSpan.Zero;

    public void RemovePosition(string location)
    {
        _positions.Remove(location);
        LastUpdated = DateTimeOffset.Now;
    }

    public void ClearAll()
    {
        _positions.Clear();
        ClearAllCount++;
        LastUpdated = DateTimeOffset.Now;
    }

    public Task SaveToDiskAsync()
    {
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task LoadFromDiskAsync()
    {
        LoadCount++;
        IsLoaded = true;
        return Task.CompletedTask;
    }
}
