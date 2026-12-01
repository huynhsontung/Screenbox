using System.Collections.Generic;
using System.Threading.Tasks;
using Screenbox.Core.Coordinators;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubRecentMediaCoordinator : IRecentMediaCoordinator
{
    public int LoadCount { get; private set; }
    public int LoadDetailsCount { get; private set; }
    public int ClearCount { get; private set; }
    public List<IRecentItem> RemovedItems { get; } = [];

    public Task LoadAsync(bool forceReload = false)
    {
        LoadCount++;
        return Task.CompletedTask;
    }

    public Task LoadDetailsAsync()
    {
        LoadDetailsCount++;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(IRecentItem item)
    {
        RemovedItems.Add(item);
        return Task.CompletedTask;
    }

    public Task ClearAsync()
    {
        ClearCount++;
        return Task.CompletedTask;
    }
}
