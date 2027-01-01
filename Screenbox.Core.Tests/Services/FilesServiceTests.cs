using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.Storage.AccessCache;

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

    [Test]
    public async Task EnsureFileAccessTokenAsync_ExistingPath_CachesSourceAndReusesTokenWhenAvailable()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"screenbox_files_test_{Guid.NewGuid():N}.mp4");
        await File.WriteAllBytesAsync(tempPath, [0x01, 0x02]);
        var service = new FilesService(NullLogger<FilesService>.Instance);
        var source = new FileMediaSource(tempPath);
        string? token = null;

        try
        {
            bool pathResolvable = await service.TryGetFileFromPathAsync(tempPath) is not null;
            token = await service.EnsureFileAccessTokenAsync(source);

            await Assert.That(source.TryGetStorageFile(out StorageFile? cached)).IsTrue();
            await Assert.That(cached!.Path).IsEqualTo(tempPath);

            if (pathResolvable)
            {
                // Files Windows can already reopen by path must not consume a FutureAccessList slot.
                await Assert.That(token).IsNull();
                await Assert.That(source.Token).IsNull();
            }
            else if (token is not null)
            {
                // FutureAccessList requires package identity, which the unpackaged test host lacks.
                await Assert.That(token).IsNotEmpty();
                await Assert.That(source.Token).IsEqualTo(token);
                await Assert.That(StorageApplicationPermissions.FutureAccessList.ContainsItem(token)).IsTrue();

                // A fresh source (as created after an app restart) only has the persisted token.
                var restoredSource = new FileMediaSource(tempPath) { Token = token };
                StorageFile? restoredFile = await service.ResolveFileAsync(restoredSource);
                await Assert.That(restoredFile).IsNotNull();
                await Assert.That(restoredFile!.Path).IsEqualTo(tempPath);
                await Assert.That(restoredSource.TryGetStorageFile(out _)).IsTrue();

                // Ensuring again reuses the existing FutureAccessList entry.
                string? sameToken = await service.EnsureFileAccessTokenAsync(restoredSource);
                await Assert.That(sameToken).IsEqualTo(token);
            }
        }
        finally
        {
            service.ReleaseFileAccessToken(token);
            if (token is not null)
            {
                await Assert.That(StorageApplicationPermissions.FutureAccessList.ContainsItem(token)).IsFalse();
            }

            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Test]
    public async Task EnsureFileAccessTokenAsync_MissingFile_ReturnsNullToken()
    {
        var service = new FilesService(NullLogger<FilesService>.Instance);
        var source = new FileMediaSource(@"C:\nonexistent_folder_xyz\missing.mp4");

        string? token = await service.EnsureFileAccessTokenAsync(source);

        await Assert.That(token).IsNull();
        await Assert.That(source.Token).IsNull();
    }
}
