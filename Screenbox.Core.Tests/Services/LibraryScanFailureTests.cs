using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Windows.Storage;
using Windows.Storage.Search;

namespace Screenbox.Core.Tests.Services;

/// <summary>Covers the rule that a library scan Windows refuses leaves the cached library alone.</summary>
public sealed class LibraryScanFailureTests
{
    [Test]
    public async Task AFailedScan_KeepsTheCachedLibrary()
    {
        using var fixture = new TestDirectoryFixture();
        var database = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = fixture.DirectoryPath };
        await database.InitializeAsync();
        await database.SaveMusicCacheAsync([@"D:\Songs"], [new MusicCacheRecordDto { Path = @"D:\Songs\Paper Harbour.mp3", Title = "Paper Harbour" }]);
        await database.SaveVideoCacheAsync([@"D:\Shows"], [new VideoCacheRecordDto { Path = @"D:\Shows\Kestrel Road.mkv", Title = "Kestrel Road" }]);

        var files = new FilesService(NullLogger<FilesService>.Instance);
        var service = new LibraryService(new LibrarySettingsContext(new MemorySettingsStorage()), null!, database, null!,
            new MediaViewModelFactory(new MediaSourceFactory(files), new LibraryContext()), NullLogger<LibraryService>.Instance);
        StorageFileQueryResult query = await CreateFailingQueryAsync(fixture.DirectoryPath);

        // No library is needed: the scan never gets as far as saving its folders.
        MusicLibrary music = await service.FetchMusicAsync(null!, query, useCache: false, CancellationToken.None);
        VideosLibrary videos = await service.FetchVideosAsync(null!, query, useCache: false, CancellationToken.None);

        await Assert.That(music.Songs).IsEmpty();
        await Assert.That(videos.Videos).IsEmpty();
        await Assert.That((await database.LoadLibraryCacheAsync(MediaPlaybackType.Music)).Records.Count).IsEqualTo(1);
        await Assert.That((await database.LoadLibraryCacheAsync(MediaPlaybackType.Video)).Records.Count).IsEqualTo(1);
    }

    /// <summary>Windows refuses a search by title on a folder it has not indexed, and the temporary folder is not indexed.</summary>
    private static async Task<StorageFileQueryResult> CreateFailingQueryAsync(string path)
    {
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(path);
        StorageFileQueryResult query = folder.CreateFileQueryWithOptions(new QueryOptions(CommonFileQuery.OrderByTitle, [".mp3"]));
        Exception? failure = null;
        try
        {
            await query.GetFilesAsync(0, 50);
        }
        catch (Exception e)
        {
            failure = e;
        }

        Skip.When(failure is null, "Windows answers this search here, so there is no failed scan to test.");
        return query;
    }
}
