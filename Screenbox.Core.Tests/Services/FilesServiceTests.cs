using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Windows.Storage;
using Windows.Storage.Search;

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
        await Assert.That(source.StorageFile).IsNull();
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
            await Assert.That(source.StorageFile).IsSameReferenceAs(resolved);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Test]
    public async Task TryGetFileFromPathAsync_ExistingAndInvalidPaths_BehavesCorrectly()
    {
        using var fixture = new TestDirectoryFixture();
        string filePath = Path.Combine(fixture.DirectoryPath, "sample.mp4");
        await File.WriteAllBytesAsync(filePath, [0x01, 0x02]);
        var service = new FilesService(NullLogger<FilesService>.Instance);

        StorageFile? found = await service.TryGetFileFromPathAsync(filePath);
        StorageFile? empty = await service.TryGetFileFromPathAsync(string.Empty);
        StorageFile? invalid = await service.TryGetFileFromPathAsync(@"Z:\invalid\?\missing.mp4");
        StorageFile? missing = await service.TryGetFileFromPathAsync(Path.Combine(fixture.DirectoryPath, "missing.mp4"));

        await Assert.That(found).IsNotNull();
        await Assert.That(found!.Path).IsEqualTo(filePath);
        await Assert.That(empty).IsNull();
        await Assert.That(invalid).IsNull();
        await Assert.That(missing).IsNull();
    }

    [Test]
    public async Task TryGetFolderFromPathAsync_ExistingAndInvalidPaths_BehavesCorrectly()
    {
        using var fixture = new TestDirectoryFixture();
        var service = new FilesService(NullLogger<FilesService>.Instance);

        StorageFolder? found = await service.TryGetFolderFromPathAsync(fixture.DirectoryPath);
        StorageFolder? empty = await service.TryGetFolderFromPathAsync(string.Empty);
        StorageFolder? invalid = await service.TryGetFolderFromPathAsync(@"Z:\invalid\?\folder");
        StorageFolder? missing = await service.TryGetFolderFromPathAsync(Path.Combine(fixture.DirectoryPath, "nonexistent"));

        await Assert.That(found).IsNotNull();
        await Assert.That(found!.Path).IsEqualTo(fixture.DirectoryPath);
        await Assert.That(empty).IsNull();
        await Assert.That(invalid).IsNull();
        await Assert.That(missing).IsNull();
    }

    [Test]
    public async Task NeighboringFilesQuery_NavigatesNextAndPreviousSupportedFiles_SkippingUnsupported()
    {
        using var fixture = new TestDirectoryFixture();
        string firstPath = Path.Combine(fixture.DirectoryPath, "01_first.mp4");
        string textPath = Path.Combine(fixture.DirectoryPath, "02_notes.txt");
        string thirdPath = Path.Combine(fixture.DirectoryPath, "03_last.mp3");
        await File.WriteAllBytesAsync(firstPath, [0x01]);
        await File.WriteAllTextAsync(textPath, "ignore");
        await File.WriteAllBytesAsync(thirdPath, [0x02]);

        var service = new FilesService(NullLogger<FilesService>.Instance);
        StorageFile? firstFile = await service.TryGetFileFromPathAsync(firstPath);
        StorageFile? thirdFile = await service.TryGetFileFromPathAsync(thirdPath);

        await Assert.That(firstFile).IsNotNull();
        await Assert.That(thirdFile).IsNotNull();

        StorageFileQueryResult? query = await service.GetNeighboringFilesQueryAsync(firstFile!);
        await Assert.That(query).IsNotNull();

        StorageFile? nextFromFirst = await service.GetNextFileAsync(firstFile!, query!);
        StorageFile? prevFromFirst = await service.GetPreviousFileAsync(firstFile!, query!);
        StorageFile? prevFromThird = await service.GetPreviousFileAsync(thirdFile!, query!);
        StorageFile? nextFromThird = await service.GetNextFileAsync(thirdFile!, query!);

        await Assert.That(nextFromFirst).IsNotNull();
        await Assert.That(nextFromFirst!.Name).IsEqualTo("03_last.mp3");
        await Assert.That(prevFromFirst).IsNull();
        await Assert.That(prevFromThird).IsNotNull();
        await Assert.That(prevFromThird!.Name).IsEqualTo("01_first.mp4");
        await Assert.That(nextFromThird).IsNull();
    }
}
