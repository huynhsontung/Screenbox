using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

/// <summary>Covers how <see cref="FolderViewPageViewModel"/> shows and changes the Videos library's categories.</summary>
public sealed class FolderViewPageCategoryTests
{
    private sealed class Library : IDisposable
    {
        public TestDirectoryFixture Fixture { get; } = new();
        public DatabaseService Database { get; private set; } = null!;
        public LibrarySettingsContext Settings { get; } = new(new MemorySettingsStorage());
        public List<StorageItemViewModel> Folders { get; } = [];

        public static async Task<Library> CreateAsync(params string[] names)
        {
            var library = new Library();
            string dbDir = Path.Combine(library.Fixture.DirectoryPath, "db");
            Directory.CreateDirectory(dbDir);
            library.Database = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = dbDir };
            await library.Database.InitializeAsync();
            foreach (string name in names)
            {
                string path = Path.Combine(library.Fixture.DirectoryPath, name);
                Directory.CreateDirectory(path);
                StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(path);
                library.Folders.Add(new StorageItemViewModel(null!, null!, null!, NullLogger<StorageItemViewModel>.Instance, folder, null!, null!, null!));
            }

            return library;
        }

        public FolderViewPageViewModel CreateViewModel(IFolderCategoryStore? store = null,
            MediaPlaybackType library = MediaPlaybackType.Video)
        {
            DispatcherQueueTestHelper.EnsureDispatcherQueue();
            var vm = new FolderViewPageViewModel(null!, null!, null!, null!, Database, null!, null!,
                store ?? Database, Settings, new LibraryContext(), NullLogger<FolderViewPageViewModel>.Instance)
            {
                IsCategoryRoot = true,
                Library = library
            };
            foreach (StorageItemViewModel folder in Folders) vm.Items.Add(folder);
            return vm;
        }

        public void Dispose() => Fixture.Dispose();
    }

    private sealed class ThrowingStore : IFolderCategoryStore
    {
        public Task<List<FolderCategoryDto>> ListFolderCategoriesAsync(MediaPlaybackType library) => Task.FromResult(new List<FolderCategoryDto> { new("a", "Anime", 0, false, []) });
        public Task SaveFolderCategoryAsync(MediaPlaybackType library, FolderCategoryDto category) => throw new IOException("disk full");
        public Task SetFolderCategoryAsync(MediaPlaybackType library, string folderPath, string? categoryId) => throw new IOException("disk full");
        public Task DeleteFolderCategoryAsync(MediaPlaybackType library, string id) => throw new IOException("disk full");
        public Task SetFolderCategoryOrderAsync(MediaPlaybackType library, IReadOnlyList<string> idsInOrder) => throw new IOException("disk full");
        public Task SetFolderCategoryCollapsedAsync(MediaPlaybackType library, string id, bool isCollapsed) => throw new IOException("disk full");
    }

    private static string Describe(FolderViewPageViewModel vm) =>
        string.Join(" | ", vm.Groups.Select(g => (g.IsOther ? "Other" : g.Name) + (g.IsCollapsed ? " (collapsed)" : "") + ": " + string.Join(", ", g.Select(f => f.Name))));

    [Test]
    public async Task WithNoCategories_ThePageIsNotGrouped()
    {
        using Library library = await Library.CreateAsync("Lantern Hours", "Northline");
        FolderViewPageViewModel vm = library.CreateViewModel();

        await vm.LoadCategoriesAsync();

        await Assert.That(vm.IsGrouped).IsFalse();
        await Assert.That(vm.Groups).IsEmpty();
    }

    [Test]
    public async Task AwayFromTheRoot_ThePageIsNotGrouped()
    {
        using Library library = await Library.CreateAsync("Lantern Hours");
        FolderViewPageViewModel vm = library.CreateViewModel();
        await vm.SaveCategoryAsync(null, "Anime", [library.Folders[0].Path]);

        vm.IsCategoryRoot = false;
        await vm.LoadCategoriesAsync();

        await Assert.That(vm.IsGrouped).IsFalse();
    }

    [Test]
    public async Task SaveCategory_RegroupsWithOtherFoldersLast()
    {
        using Library library = await Library.CreateAsync("Lantern Hours", "Northline", "Clips");
        FolderViewPageViewModel vm = library.CreateViewModel();

        await Assert.That(await vm.SaveCategoryAsync(null, "  Anime ", [library.Folders[0].Path])).IsTrue();
        await vm.SaveCategoryAsync(null, "Films", [library.Folders[1].Path]);

        await Assert.That(vm.IsGrouped).IsTrue();
        await Assert.That(Describe(vm)).IsEqualTo("Anime: Lantern Hours | Films: Northline | Other: Clips");
        await Assert.That(vm.Groups[0].CanMoveUp).IsFalse();
        await Assert.That(vm.Groups[0].CanMoveDown).IsTrue();
        await Assert.That(vm.Groups[1].CanMoveDown).IsFalse();
        await Assert.That(vm.Groups[2].CanMoveUp).IsFalse();
        await Assert.That(vm.GetCategoryId(library.Folders[1])).IsEqualTo(vm.Groups[1].Id);
    }

    [Test]
    public async Task ToggleCollapsed_EmptiesTheSectionAndIsKeptAfterReopening()
    {
        using Library library = await Library.CreateAsync("Lantern Hours", "Glass Orchard", "Clips");
        FolderViewPageViewModel vm = library.CreateViewModel();
        await vm.SaveCategoryAsync(null, "Anime", [library.Folders[0].Path, library.Folders[1].Path]);

        await vm.ToggleCollapsedAsync(vm.Groups[0]);
        await vm.ToggleCollapsedAsync(vm.Groups[1]);

        await Assert.That(Describe(vm)).IsEqualTo("Anime (collapsed):  | Other (collapsed): ");
        await Assert.That(vm.Groups[0].FolderCount).IsEqualTo(2);
        await Assert.That(library.Settings.VideosOtherFoldersCollapsed).IsTrue();

        FolderViewPageViewModel reopened = library.CreateViewModel();
        await reopened.LoadCategoriesAsync();
        await Assert.That(Describe(reopened)).IsEqualTo("Anime (collapsed):  | Other (collapsed): ");

        await reopened.ToggleCollapsedAsync(reopened.Groups[0]);
        await Assert.That(Describe(reopened)).IsEqualTo("Anime: Lantern Hours, Glass Orchard | Other (collapsed): ");
    }

    [Test]
    public async Task MoveCategory_And_MoveFolder_AndDelete()
    {
        using Library library = await Library.CreateAsync("Lantern Hours", "Northline");
        FolderViewPageViewModel vm = library.CreateViewModel();
        await vm.SaveCategoryAsync(null, "Anime", [library.Folders[0].Path]);
        await vm.SaveCategoryAsync(null, "Films", []);

        await vm.MoveCategoryAsync(vm.Groups[1].Id!, -1);
        await vm.MoveFolderToCategoryAsync(library.Folders[1], vm.Groups[0].Id);
        await Assert.That(Describe(vm)).IsEqualTo("Films: Northline | Anime: Lantern Hours");

        await vm.DeleteCategoryAsync(vm.Groups[1].Id!);
        await Assert.That(Describe(vm)).IsEqualTo("Films: Northline | Other: Lantern Hours");
    }

    [Test]
    public async Task MoveFoldersToCategory_MovesASelectionTogetherAndBackOut()
    {
        using Library library = await Library.CreateAsync("Lantern Hours", "Northline", "Glass Orchard");
        FolderViewPageViewModel vm = library.CreateViewModel();
        await vm.SaveCategoryAsync(null, "Anime", []);

        await Assert.That(await vm.MoveFoldersToCategoryAsync([library.Folders[0], library.Folders[2]], vm.Groups[0].Id)).IsTrue();
        await Assert.That(Describe(vm)).IsEqualTo("Anime: Lantern Hours, Glass Orchard | Other: Northline");

        await vm.MoveFoldersToCategoryAsync([library.Folders[0], library.Folders[2]], null);
        await Assert.That(Describe(vm)).IsEqualTo("Anime:  | Other: Lantern Hours, Northline, Glass Orchard");
    }

    [Test]
    public async Task SaveCategory_KeepsMembersThatAreNotInTheLibraryRightNow()
    {
        using Library library = await Library.CreateAsync("Lantern Hours");
        await library.Database.SaveFolderCategoryAsync(MediaPlaybackType.Video, new FolderCategoryDto("a", "Anime", 0, false, [@"E:\Unplugged\Kestrel Road"]));
        FolderViewPageViewModel vm = library.CreateViewModel();
        await vm.LoadCategoriesAsync();

        // The dialog only lists what is in the library, so an edit must not drop the unplugged drive's folder.
        await vm.SaveCategoryAsync("a", "Anime", [library.Folders[0].Path]);

        List<FolderCategoryDto> saved = await library.Database.ListFolderCategoriesAsync(MediaPlaybackType.Video);
        await Assert.That(saved[0].FolderPaths).Contains(@"E:\Unplugged\Kestrel Road");
        await Assert.That(saved[0].FolderPaths.Count).IsEqualTo(2);
    }

    [Test]
    public async Task FailedWrite_ReturnsFalseAndKeepsTheSections()
    {
        using Library library = await Library.CreateAsync("Lantern Hours");
        FolderViewPageViewModel vm = library.CreateViewModel(new ThrowingStore());
        await vm.LoadCategoriesAsync();

        await Assert.That(await vm.SaveCategoryAsync(null, "Films", [])).IsFalse();
        await Assert.That(await vm.MoveFolderToCategoryAsync(library.Folders[0], "a")).IsFalse();
        await Assert.That(await vm.ToggleCollapsedAsync(vm.Groups[0])).IsFalse();
        await Assert.That(vm.Groups.Count).IsEqualTo(2);
    }

    [Test]
    public async Task OnMusic_OnlyMusicCategoriesShow_AndVideosKeepTheirs()
    {
        using Library library = await Library.CreateAsync("Lantern Hours OST", "Downloads");
        FolderViewPageViewModel videos = library.CreateViewModel();
        await videos.SaveCategoryAsync(null, "Anime", [library.Folders[0].Path]);

        FolderViewPageViewModel music = library.CreateViewModel(library: MediaPlaybackType.Music);
        await music.LoadCategoriesAsync();
        await Assert.That(music.IsGrouped).IsFalse();

        await music.SaveCategoryAsync(null, "Soundtracks", [library.Folders[0].Path]);
        await Assert.That(Describe(music)).IsEqualTo("Soundtracks: Lantern Hours OST | Other: Downloads");

        await videos.LoadCategoriesAsync();
        await Assert.That(Describe(videos)).IsEqualTo("Anime: Lantern Hours OST | Other: Downloads");
    }

    [Test]
    public async Task OnMusic_CollapsingOtherFolders_LeavesVideosAlone()
    {
        using Library library = await Library.CreateAsync("Lantern Hours OST", "Downloads");
        FolderViewPageViewModel music = library.CreateViewModel(library: MediaPlaybackType.Music);
        await music.SaveCategoryAsync(null, "Soundtracks", [library.Folders[0].Path]);

        await music.ToggleCollapsedAsync(music.Groups[1]);

        await Assert.That(library.Settings.MusicOtherFoldersCollapsed).IsTrue();
        await Assert.That(library.Settings.VideosOtherFoldersCollapsed).IsFalse();
    }
}
