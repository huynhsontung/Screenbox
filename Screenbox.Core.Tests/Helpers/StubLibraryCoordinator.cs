using System.Threading.Tasks;
using Screenbox.Core.Coordinators;

namespace Screenbox.Core.Tests.Helpers;

public sealed partial class StubLibraryCoordinator : ILibraryCoordinator
{
    public int EnsureWatchingCount { get; private set; }
    public int RefreshWatchersCount { get; private set; }
    public int FetchMusicCount { get; private set; }
    public int FetchVideosCount { get; private set; }
    public int DisposeCount { get; private set; }

    public Task EnsureWatchingAsync()
    {
        EnsureWatchingCount++;
        return Task.CompletedTask;
    }

    public Task RefreshWatchersAsync()
    {
        RefreshWatchersCount++;
        return Task.CompletedTask;
    }

    public Task FetchMusicAsync(bool useCache = true)
    {
        FetchMusicCount++;
        return Task.CompletedTask;
    }

    public Task FetchVideosAsync(bool useCache = true)
    {
        FetchVideosCount++;
        return Task.CompletedTask;
    }

    public void Dispose() => DisposeCount++;
}
