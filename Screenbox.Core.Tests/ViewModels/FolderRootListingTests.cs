using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

/// <summary>Covers a library root that shows what it held last time while the disk is read again.</summary>
public sealed class FolderRootListingTests
{
    private sealed class OneCategory(string path) : IFolderCategoryStore
    {
        public Task<List<FolderCategoryDto>> ListFolderCategoriesAsync(MediaPlaybackType library) => Task.FromResult(new List<FolderCategoryDto> { new("a", "Anime", 0, false, [path]) });
        public Task SaveFolderCategoryAsync(MediaPlaybackType library, FolderCategoryDto category) => throw new NotSupportedException();
        public Task SetFolderCategoryAsync(MediaPlaybackType library, string folderPath, string? categoryId) => throw new NotSupportedException();
        public Task DeleteFolderCategoryAsync(MediaPlaybackType library, string id) => throw new NotSupportedException();
        public Task SetFolderCategoryOrderAsync(MediaPlaybackType library, IReadOnlyList<string> idsInOrder) => throw new NotSupportedException();
        public Task SetFolderCategoryCollapsedAsync(MediaPlaybackType library, string id, bool isCollapsed) => throw new NotSupportedException();
    }

    private readonly TestDirectoryFixture _fixture = new();
    private readonly LibraryContext _library = new();
    private readonly LibrarySettingsContext _settings = new(new MemorySettingsStorage());

    [After(Test)]
    public void CleanUp() => _fixture.Dispose();

    private async Task<StorageFolder> CreateFolderAsync(string name)
    {
        string path = Path.Combine(_fixture.DirectoryPath, name);
        Directory.CreateDirectory(path);
        return await StorageFolder.GetFolderFromPathAsync(path);
    }

    private static async IAsyncEnumerable<IReadOnlyList<IStorageItem>> ReadAsync(Task gate, IStorageItem[] items)
    {
        await gate;
        yield return items;
    }

    private static async IAsyncEnumerable<IReadOnlyList<IStorageItem>> ReadThenFailAsync(IStorageItem item)
    {
        yield return [item];
        await Task.FromException(new IOException("offline"));
    }

    private FolderViewPageViewModel CreateViewModel(string categoryPath, Task gate, params IStorageItem[] onDisk) =>
        CreateViewModel(categoryPath, () => ReadAsync(gate, onDisk));

    private FolderViewPageViewModel CreateViewModel(string categoryPath, Func<object?> read)
    {
        DispatcherQueueTestHelper.EnsureDispatcherQueue();
        IFilesService files = FolderLoadFailureTests.FakeFilesService.Create(read);
        var factory = new StorageItemViewModelFactory(files, null!, null!, NullLogger<StorageItemViewModel>.Instance, null!, null!, null!);
        return new FolderViewPageViewModel(files, null!, factory, null!, null!, null!, null!, new OneCategory(categoryPath), _settings,
            _library, NullLogger<FolderViewPageViewModel>.Instance);
    }

    private static string Describe(FolderViewPageViewModel vm) =>
        string.Join(" | ", vm.Groups.Select(g => (g.IsOther ? "Other" : g.Name) + ": " + string.Join(", ", g.Select(f => f.Name))));

    [Test]
    public async Task ComingBack_ShowsTheLastListingAtOnceAndThenWhatHasChanged()
    {
        StorageFolder first = await CreateFolderAsync("Lantern Hours");
        StorageFolder second = await CreateFolderAsync("Northline");
        var gate = new TaskCompletionSource();
        FolderViewPageViewModel vm = CreateViewModel(first.Path, gate.Task, first, second);
        _library.RootListings[MediaPlaybackType.Video] = [first];
        await vm.OnNavigatedTo(null);
        vm.IsWaiting = true;

        // Nothing pumps the dispatcher queue in a test, so an await that came back to it would never finish.
        SynchronizationContext.SetSynchronizationContext(null);
        string beforeRelisting = string.Empty;
        vm.Relisting += () => beforeRelisting = Describe(vm);
        Task loading = vm.FetchRootContentAsync(first);
        await Assert.That(Describe(vm)).IsEqualTo("Anime: Lantern Hours");
        await Assert.That(beforeRelisting).IsEmpty();
        await Assert.That(vm.IsWaiting).IsFalse();

        gate.SetResult();
        await loading;
        await Assert.That(Describe(vm)).IsEqualTo("Anime: Lantern Hours | Other: Northline");
        await Assert.That(beforeRelisting).IsEqualTo("Anime: Lantern Hours");
        await Assert.That(vm.FolderCount).IsEqualTo(2);
        await Assert.That(_library.RootListings[MediaPlaybackType.Video].Count).IsEqualTo(2);
    }

    [Test]
    public async Task Folder_ReadOnlyPartWay_ShowsTheErrorInsteadOfAShortList()
    {
        StorageFolder folder = await CreateFolderAsync("Lantern Hours");
        FolderViewPageViewModel vm = CreateViewModel(folder.Path, () => ReadThenFailAsync(folder));
        int mostShown = 0;
        vm.Items.CollectionChanged += (_, _) => mostShown = Math.Max(mostShown, vm.Items.Count);
        SynchronizationContext.SetSynchronizationContext(null);
        await vm.OnNavigatedTo(new[] { folder });

        await Assert.That(mostShown).IsEqualTo(1);
        await Assert.That(vm.HasLoadError).IsTrue();
        await Assert.That(vm.Items.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ComingBack_KeepsTheSameTilesWhenNothingHasChanged()
    {
        StorageFolder first = await CreateFolderAsync("Lantern Hours");
        var gate = new TaskCompletionSource();
        FolderViewPageViewModel vm = CreateViewModel(first.Path, gate.Task, first);
        _library.RootListings[MediaPlaybackType.Video] = [first];
        await vm.OnNavigatedTo(null);
        SynchronizationContext.SetSynchronizationContext(null);
        Task loading = vm.FetchRootContentAsync(first);
        StorageItemViewModel tile = vm.Items[0];

        gate.SetResult();
        await loading;

        await Assert.That(ReferenceEquals(vm.Items[0], tile)).IsTrue();
    }

    [Test]
    public async Task FirstVisit_ShowsCategoriesWhileItWaits_AndNothingIsKeptIfThePageIsLeft()
    {
        StorageFolder first = await CreateFolderAsync("Lantern Hours");
        var gate = new TaskCompletionSource();
        FolderViewPageViewModel vm = CreateViewModel(first.Path, gate.Task, first);
        await vm.OnNavigatedTo(null);
        vm.IsWaiting = true;
        SynchronizationContext.SetSynchronizationContext(null);
        Task loading = vm.FetchRootContentAsync(first);
        await Assert.That(vm.WaitingCategories.Single().Name).IsEqualTo("Anime");
        await Assert.That(vm.IsWaiting).IsTrue();

        vm.OnNavigatedFrom();
        gate.SetResult();
        await loading;

        await Assert.That(_library.RootListings.Count).IsEqualTo(0);
    }
}
