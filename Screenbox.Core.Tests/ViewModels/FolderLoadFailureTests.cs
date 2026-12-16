using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

/// <summary>Covers what a folder's tile and page say when Windows will not list the folder.</summary>
public sealed class FolderLoadFailureTests
{
    /// <summary>An <see cref="IFilesService"/> whose every call runs <see cref="Answer"/>.</summary>
    public class FakeFilesService : DispatchProxy
    {
        public Func<object?> Answer { get; set; } = () => throw new IOException("offline");

        public static IFilesService Create(Func<object?> answer)
        {
            IFilesService service = Create<IFilesService, FakeFilesService>();
            ((FakeFilesService)(object)service).Answer = answer;
            return service;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Answer();
    }

    private static async Task<StorageItemViewModel> CreateTileAsync(TestDirectoryFixture fixture, Func<object?> count)
    {
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
        return new StorageItemViewModel(FakeFilesService.Create(count), null!, null!, NullLogger<StorageItemViewModel>.Instance,
            folder, null!, null!, null!);
    }

    [Test]
    public async Task ItemCount_StaysUnknown_WhenCountingFails()
    {
        using var fixture = new TestDirectoryFixture();
        StorageItemViewModel tile = await CreateTileAsync(fixture, () => Task.FromException<uint>(new IOException("offline")));

        await tile.UpdateCaptionAsync();

        await Assert.That(tile.ItemCount is null).IsTrue();
    }

    [Test]
    public async Task ItemCount_IsZero_OnlyOnceCounted()
    {
        using var fixture = new TestDirectoryFixture();
        StorageItemViewModel tile = await CreateTileAsync(fixture, () => Task.FromResult(0u));
        await Assert.That(tile.ItemCount is null).IsTrue();

        await tile.UpdateCaptionAsync();

        await Assert.That(tile.ItemCount == 0u).IsTrue();
    }

    [Test]
    public async Task Page_ThatCannotBeRead_StopsLoadingAndIsNotCalledEmpty()
    {
        using var fixture = new TestDirectoryFixture();
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
        DispatcherQueueTestHelper.EnsureDispatcherQueue();
        var vm = new FolderViewPageViewModel(FakeFilesService.Create(() => throw new IOException("offline")), null!, null!, null!,
            null!, null!, null!, null!, null!, null!, NullLogger<FolderViewPageViewModel>.Instance)
        {
            IsLoading = true,
            IsEmpty = true
        };

        // Nothing pumps the dispatcher queue in a test, so an await that came back to it would never finish.
        SynchronizationContext.SetSynchronizationContext(null);
        await vm.OnNavigatedTo(new[] { folder });

        await Assert.That(vm.HasLoadError).IsTrue();
        await Assert.That(vm.IsLoading).IsFalse();
        await Assert.That(vm.IsEmpty).IsFalse();
        await Assert.That(vm.FolderCount is null).IsTrue();
    }
}
