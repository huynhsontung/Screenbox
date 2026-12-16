using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace Screenbox.Core.Tests.Services;

public class FilesServiceTests
{
    [Test]
    public async Task ResolveFileAsync_NonExistentFileSource_ReturnsNull()
    {
        var service = new FilesService(NullLogger<FilesService>.Instance);
        var source = new FileMediaSource(@"C:\nonexistent_folder_xyz\missing.mp4");

        StorageFile? file = await service.ResolveFileAsync(source);

        await Assert.That(file).IsNull();
        await Assert.That(source.TryGetStorageFile(out _)).IsFalse();
    }

    [Test]
    public async Task ResolveFileAsync_ExistingPath_ResolvesAndCachesStorageFile()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"screenbox_files_test_{Guid.NewGuid():N}.mp4");
        await File.WriteAllBytesAsync(tempPath, [0x01, 0x02]);

        try
        {
            var service = new FilesService(NullLogger<FilesService>.Instance);
            var source = new FileMediaSource(tempPath);

            StorageFile? resolved = await service.ResolveFileAsync(source);

            await Assert.That(resolved).IsNotNull();
            await Assert.That(source.TryGetStorageFile(out StorageFile? cached)).IsTrue();
            await Assert.That(cached).IsSameReferenceAs(resolved);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    /// <summary>A folder with two subfolders, forty videos and one file Screenbox does not play.</summary>
    private static async Task<StorageFolder> CreateFolderAsync(TestDirectoryFixture fixture)
    {
        Directory.CreateDirectory(Path.Combine(fixture.DirectoryPath, "Extras"));
        Directory.CreateDirectory(Path.Combine(fixture.DirectoryPath, "Season 2"));
        await File.WriteAllBytesAsync(Path.Combine(fixture.DirectoryPath, "notes.docx"), [0]);
        for (int i = 1; i <= 40; i++) await File.WriteAllBytesAsync(Path.Combine(fixture.DirectoryPath, $"Kestrel Road {i:00}.mkv"), [0]);
        return await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
    }

    private static async Task<List<string[]>> ReadAsync(IAsyncEnumerable<IReadOnlyList<IStorageItem>> pages)
    {
        List<string[]> names = [];
        await foreach (IReadOnlyList<IStorageItem> page in pages) names.Add(page.Select(item => item.Name).ToArray());
        return names;
    }

    private static string[] ExpectedNames =>
        [.. new[] { "Extras", "Season 2" }, .. Enumerable.Range(1, 40).Select(i => $"Kestrel Road {i:00}.mkv")];

    private static async Task AssertListsEverythingOnce(List<string[]> pages) =>
        await Assert.That(string.Join("|", pages.SelectMany(page => page).Order(StringComparer.Ordinal)))
            .IsEqualTo(string.Join("|", ExpectedNames.Order(StringComparer.Ordinal)));

    [Test]
    public async Task GetSupportedItemsAsync_ReadsAPageAtATime()
    {
        using var fixture = new TestDirectoryFixture();
        StorageFolder folder = await CreateFolderAsync(fixture);
        var service = new FilesService(NullLogger<FilesService>.Instance);

        List<string[]> pages = await ReadAsync(service.GetSupportedItemsAsync(folder));

        await Assert.That(string.Join(",", pages.Select(page => page.Length))).IsEqualTo("30,12");
        await AssertListsEverythingOnce(pages);
        await Assert.That(await service.GetSupportedItemCountAsync(folder)).IsEqualTo(42u);
    }

    [Test]
    public async Task ReadPagesAsync_WhenTheQueryFails_ListsTheFolderDirectly()
    {
        using var fixture = new TestDirectoryFixture();
        StorageFolder folder = await CreateFolderAsync(fixture);
        var service = new FilesService(NullLogger<FilesService>.Instance);

        List<string[]> pages = await ReadAsync(service.ReadPagesAsync(folder, _ => throw new ArgumentException("refused"), TimeSpan.FromSeconds(30)));

        await AssertListsEverythingOnce(pages);
    }

    [Test]
    public async Task ReadPagesAsync_WhenTheQueryHangs_ListsTheFolderDirectly()
    {
        using var fixture = new TestDirectoryFixture();
        StorageFolder folder = await CreateFolderAsync(fixture);
        var service = new FilesService(NullLogger<FilesService>.Instance);

        List<string[]> pages = await ReadAsync(service.ReadPagesAsync(folder,
            _ => new TaskCompletionSource<IReadOnlyList<IStorageItem>>().Task, TimeSpan.FromMilliseconds(50)));

        await AssertListsEverythingOnce(pages);
    }

    [Test]
    public async Task ReadPagesAsync_WhenALaterPageFails_AddsOnlyWhatIsMissing()
    {
        using var fixture = new TestDirectoryFixture();
        StorageFolder folder = await CreateFolderAsync(fixture);
        var service = new FilesService(NullLogger<FilesService>.Instance);
        IReadOnlyList<IStorageItem> first = (await folder.GetItemsAsync()).Where(item => item.Name.EndsWith("5.mkv")).ToArray();

        List<string[]> pages = await ReadAsync(service.ReadPagesAsync(folder,
            index => index == 0 ? Task.FromResult(first) : throw new IOException("dropped"), TimeSpan.FromSeconds(30)));

        await Assert.That(pages.Count).IsEqualTo(2);
        await AssertListsEverythingOnce(pages);
    }

    /// <summary>An item as a media server gives it: with no path.</summary>
    private sealed class PathlessItem : IStorageItem
    {
        public string Name => "Kestrel Road 01";
        public string Path => string.Empty;
        public Windows.Storage.FileAttributes Attributes => Windows.Storage.FileAttributes.Normal;
        public DateTimeOffset DateCreated => default;
        public bool IsOfType(StorageItemTypes type) => type == StorageItemTypes.File;
        public IAsyncAction RenameAsync(string desiredName) => throw new NotSupportedException();
        public IAsyncAction RenameAsync(string desiredName, NameCollisionOption option) => throw new NotSupportedException();
        public IAsyncAction DeleteAsync() => throw new NotSupportedException();
        public IAsyncAction DeleteAsync(StorageDeleteOption option) => throw new NotSupportedException();
        public IAsyncOperation<BasicProperties> GetBasicPropertiesAsync() => throw new NotSupportedException();
    }

    [Test]
    public async Task ReadPagesAsync_WhenALaterPageOfPathlessItemsFails_ReportsItInsteadOfStoppingShort()
    {
        using var fixture = new TestDirectoryFixture();
        StorageFolder folder = await CreateFolderAsync(fixture);
        var service = new FilesService(NullLogger<FilesService>.Instance);
        IReadOnlyList<IStorageItem> first = [new PathlessItem()];

        await Assert.That(async () => await ReadAsync(service.ReadPagesAsync(folder,
            index => index == 0 ? Task.FromResult(first) : throw new IOException("dropped"), TimeSpan.FromSeconds(30)))).Throws<IOException>();
    }

    [Test]
    public async Task ReadPagesAsync_WaitsForASlowLaterPage()
    {
        using var fixture = new TestDirectoryFixture();
        StorageFolder folder = await CreateFolderAsync(fixture);
        var service = new FilesService(NullLogger<FilesService>.Instance);
        IReadOnlyList<IStorageItem> item = [new PathlessItem()];

        List<string[]> pages = await ReadAsync(service.ReadPagesAsync(folder, async index =>
        {
            if (index == 1) await Task.Delay(400);
            return index < 2 ? item : [];
        }, TimeSpan.FromMilliseconds(200)));

        await Assert.That(pages.Count).IsEqualTo(2);
    }

    [Test]
    public async Task CountAsync_WhenTheQueryFailsOrHangs_CountsTheFolderDirectly()
    {
        using var fixture = new TestDirectoryFixture();
        StorageFolder folder = await CreateFolderAsync(fixture);
        var service = new FilesService(NullLogger<FilesService>.Instance);

        await Assert.That(await service.CountAsync(folder, () => throw new ArgumentException("refused"), TimeSpan.FromSeconds(30))).IsEqualTo(42u);
        await Assert.That(await service.CountAsync(folder, () => new TaskCompletionSource<uint>().Task, TimeSpan.FromMilliseconds(50))).IsEqualTo(42u);
    }
}
