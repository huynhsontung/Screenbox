using System.Collections.Generic;
using System.Threading.Tasks;
using Screenbox.Core.Coordinators;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubPlayQueueCoordinator : IPlayQueueCoordinator
{
    public bool CanNextValue { get; set; }
    public bool CanPreviousValue { get; set; }

    public int NextCount { get; private set; }
    public int PreviousCount { get; private set; }
    public int ClearCount { get; private set; }
    public int ResetCurrentItemCount { get; private set; }
    public List<QueueItemViewModel> PlayCalls { get; } = [];
    public List<(IReadOnlyList<QueueItemViewModel> Items, int InsertIndex)> EnqueuedCalls { get; } = [];
    public List<QueueItemViewModel> RemovedItems { get; } = [];
    public List<MediaViewModel> InsertedNextItems { get; } = [];

    public bool CanNext() => CanNextValue;

    public bool CanPrevious() => CanPreviousValue;

    public Task NextAsync()
    {
        NextCount++;
        return Task.CompletedTask;
    }

    public Task PreviousAsync()
    {
        PreviousCount++;
        return Task.CompletedTask;
    }

    public void Clear() => ClearCount++;

    public Task PlayAsync(QueueItemViewModel item)
    {
        PlayCalls.Add(item);
        return Task.CompletedTask;
    }

    public void Enqueue(IReadOnlyList<QueueItemViewModel> items, int insertIndex = -1)
    {
        EnqueuedCalls.Add((items, insertIndex));
    }

    public void Remove(QueueItemViewModel item) => RemovedItems.Add(item);

    public void InsertNext(MediaViewModel item) => InsertedNextItems.Add(item);

    public void ResetCurrentItem() => ResetCurrentItemCount++;
}
