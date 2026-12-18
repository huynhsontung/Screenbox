using System.Collections.Generic;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;

namespace Screenbox.Core.Tests.Services;

public sealed class FolderStatsServiceTests
{
    private static async Task<(FolderStatsService service, DatabaseService db)> CreateAsync(string dir)
    {
        var db = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = dir };
        await db.InitializeAsync();
        return (new FolderStatsService(db, NullLogger<FolderStatsService>.Instance), db);
    }

    [Test]
    public async Task GetAsync_ReturnsStats()
    {
        using var fixture = new TestDirectoryFixture();
        (FolderStatsService service, DatabaseService db) = await CreateAsync(fixture.DirectoryPath);
        await db.SaveVideoCacheAsync([@"D:\Anime"],
            [new VideoCacheRecordDto { Path = @"D:\Anime\Show\ep1.mkv", Title = "ep1", Duration = TimeSpan.FromMinutes(20) }]);

        FolderStats first = await service.GetAsync(@"D:\Anime\Show");

        await Assert.That(first.EpisodeCount).IsEqualTo(1);
    }

    [Test]
    public async Task Invalidate_MakesGetAsyncRecomputeFromTheDatabase()
    {
        // Watching an episode changes the unwatched count; the cache must not go stale.
        using var fixture = new TestDirectoryFixture();
        (FolderStatsService service, DatabaseService db) = await CreateAsync(fixture.DirectoryPath);
        await db.SaveVideoCacheAsync([@"D:\Anime"],
            [new VideoCacheRecordDto { Path = @"D:\Anime\Show\ep1.mkv", Title = "ep1", Duration = TimeSpan.FromMinutes(20) }]);
        FolderStats before = await service.GetAsync(@"D:\Anime\Show");
        await Assert.That(before.UnwatchedCount).IsEqualTo(1);

        await db.SaveWatchStateAsync(new WatchStateDto { Location = @"D:\ANIME\SHOW\EP1.MKV", Completed = true });
        service.Invalidate();

        FolderStats after = await service.GetAsync(@"D:\Anime\Show");
        await Assert.That(after.UnwatchedCount).IsEqualTo(0);
    }

    [Test]
    public async Task Invalidate_DropsTheCachedEntry()
    {
        var db = new CountingDatabaseService();
        var service = new FolderStatsService(db, NullLogger<FolderStatsService>.Instance);

        await service.GetAsync(@"D:\Anime\Show");
        service.Invalidate();
        await service.GetAsync(@"D:\Anime\Show");

        await Assert.That(db.QueryCount).IsEqualTo(2);
    }

    [Test]
    public async Task GetAsync_IsCaseInsensitiveOnTheCacheKey()
    {
        var db = new CountingDatabaseService();
        var service = new FolderStatsService(db, NullLogger<FolderStatsService>.Instance);

        await service.GetAsync(@"D:\Anime\Show");
        await service.GetAsync(@"d:\anime\show");

        await Assert.That(db.QueryCount).IsEqualTo(1);
    }

    /// <summary>
    /// Pins the caching behavior itself: without the cache-first check in
    /// <see cref="FolderStatsService.GetAsync"/>, a broken implementation that always re-queries
    /// the database would still return the same (correct) stats on a second call, so asserting on
    /// the returned value alone would not catch it. Counting actual database calls is the only
    /// way to prove the second call was served from the cache.
    /// </summary>
    [Test]
    public async Task GetAsync_SecondCallForSameFolder_ServesFromCacheWithoutRequeryingTheDatabase()
    {
        var db = new CountingDatabaseService();
        var service = new FolderStatsService(db, NullLogger<FolderStatsService>.Instance);

        await service.GetAsync(@"D:\Anime\Show");
        await service.GetAsync(@"D:\Anime\Show");

        await Assert.That(db.QueryCount).IsEqualTo(1);
    }

    /// <summary>
    /// Passing an empty path does not actually make the real <see cref="DatabaseService"/> throw
    /// (it short-circuits on <c>string.IsNullOrEmpty</c>), so that alone would not discriminate a
    /// missing try/catch in <see cref="FolderStatsService.GetAsync"/>. Using a fake
    /// <see cref="IDatabaseService"/> that always throws from <c>GetFolderStatsAsync</c> makes the
    /// failure real: without a try/catch the exception would propagate and fail this test.
    /// </summary>
    [Test]
    public async Task GetAsync_DoesNotThrowWhenTheDatabaseFails()
    {
        // Captions are an enhancement. A failure must degrade to empty stats, not break the grid.
        var service = new FolderStatsService(new ThrowingDatabaseService(), NullLogger<FolderStatsService>.Instance);

        FolderStats stats = await service.GetAsync(@"D:\Anime\Show");

        await Assert.That(stats.EpisodeCount).IsEqualTo(0);
    }

    /// <summary>
    /// A minimal <see cref="IDatabaseService"/> stub whose only implemented behavior is throwing
    /// from <c>GetFolderStatsAsync</c>, so the failure path in <see cref="FolderStatsService"/> can
    /// be exercised directly without depending on how the real database happens to react to a
    /// particular input.
    /// </summary>
    private sealed class ThrowingDatabaseService : IDatabaseService
    {
        public Task InitializeAsync() => throw new NotSupportedException();
        public Task<RawCacheLoadResultDto> LoadLibraryCacheAsync(MediaPlaybackType mediaType) => throw new NotSupportedException();
        public Task SaveMusicCacheAsync(IReadOnlyList<string> folderPaths, IReadOnlyList<MusicCacheRecordDto> records) => throw new NotSupportedException();
        public Task SaveVideoCacheAsync(IReadOnlyList<string> folderPaths, IReadOnlyList<VideoCacheRecordDto> records) => throw new NotSupportedException();
        public Task ReplacePlaybackProgressAsync(IReadOnlyList<MediaPlaybackProgress> snapshot) => throw new NotSupportedException();
        public Task<List<MediaPlaybackProgress>> LoadPlaybackProgressAsync() => throw new NotSupportedException();
        public Task SavePlaylistAsync(PlaylistRecordDto playlist) => throw new NotSupportedException();
        public Task<PlaylistRecordDto?> LoadPlaylistAsync(string id) => throw new NotSupportedException();
        public Task<List<PlaylistRecordDto>> ListPlaylistsAsync() => throw new NotSupportedException();
        public Task DeletePlaylistAsync(string id) => throw new NotSupportedException();
        public Task<FolderMetadataDto?> LoadFolderMetadataAsync(string path) => throw new NotSupportedException();
        public Task<List<FolderMetadataDto>> ListFolderMetadataAsync() => throw new NotSupportedException();
        public Task<string?> SetFolderPosterAsync(string path, string posterFile, PosterSource source, string? posterUrl = null) => throw new NotSupportedException();
        public Task SetFolderCustomTitleAsync(string path, string? customTitle) => throw new NotSupportedException();
        public Task SetFolderProviderPinAsync(string path, string? pin) => throw new NotSupportedException();
        public Task<string?> ClearManualFolderPosterAsync(string path) => throw new NotSupportedException();
        public Task DeleteFolderMetadataAsync(string path) => throw new NotSupportedException();
        public Task SaveScrapeCacheAsync(FolderScrapeCacheDto cache) => throw new NotSupportedException();
        public Task<FolderScrapeCacheDto?> LoadScrapeCacheAsync(string path) => throw new NotSupportedException();
        public Task SaveWatchStateAsync(WatchStateDto state) => throw new NotSupportedException();
        public Task<List<WatchStateDto>> ListWatchStateAsync() => throw new NotSupportedException();
        public Task<List<RecentEntryDto>> LoadRecentEntriesAsync(int maxEntries = 100) => throw new NotSupportedException();
        public Task UpsertRecentEntryAsync(RecentEntryDto entry, string? replaceEntryId = null, int maxEntries = 100) => throw new NotSupportedException();
        public Task DeleteRecentEntryAsync(string id) => throw new NotSupportedException();
        public Task ClearRecentEntriesAsync() => throw new NotSupportedException();

        public Task<FolderStats> GetFolderStatsAsync(string folderPath) =>
            throw new InvalidOperationException("Simulated database failure.");
    }

    /// <summary>
    /// A minimal <see cref="IDatabaseService"/> stub that counts calls to
    /// <c>GetFolderStatsAsync</c> instead of returning real data, so a test can assert on how many
    /// times the database was actually queried rather than only on the (potentially identical)
    /// returned value.
    /// </summary>
    private sealed class CountingDatabaseService : IDatabaseService
    {
        public int QueryCount { get; private set; }

        public Task InitializeAsync() => throw new NotSupportedException();
        public Task<RawCacheLoadResultDto> LoadLibraryCacheAsync(MediaPlaybackType mediaType) => throw new NotSupportedException();
        public Task SaveMusicCacheAsync(IReadOnlyList<string> folderPaths, IReadOnlyList<MusicCacheRecordDto> records) => throw new NotSupportedException();
        public Task SaveVideoCacheAsync(IReadOnlyList<string> folderPaths, IReadOnlyList<VideoCacheRecordDto> records) => throw new NotSupportedException();
        public Task ReplacePlaybackProgressAsync(IReadOnlyList<MediaPlaybackProgress> snapshot) => throw new NotSupportedException();
        public Task<List<MediaPlaybackProgress>> LoadPlaybackProgressAsync() => throw new NotSupportedException();
        public Task SavePlaylistAsync(PlaylistRecordDto playlist) => throw new NotSupportedException();
        public Task<PlaylistRecordDto?> LoadPlaylistAsync(string id) => throw new NotSupportedException();
        public Task<List<PlaylistRecordDto>> ListPlaylistsAsync() => throw new NotSupportedException();
        public Task DeletePlaylistAsync(string id) => throw new NotSupportedException();
        public Task<FolderMetadataDto?> LoadFolderMetadataAsync(string path) => throw new NotSupportedException();
        public Task<List<FolderMetadataDto>> ListFolderMetadataAsync() => throw new NotSupportedException();
        public Task<string?> SetFolderPosterAsync(string path, string posterFile, PosterSource source, string? posterUrl = null) => throw new NotSupportedException();
        public Task SetFolderCustomTitleAsync(string path, string? customTitle) => throw new NotSupportedException();
        public Task SetFolderProviderPinAsync(string path, string? pin) => throw new NotSupportedException();
        public Task<string?> ClearManualFolderPosterAsync(string path) => throw new NotSupportedException();
        public Task DeleteFolderMetadataAsync(string path) => throw new NotSupportedException();
        public Task SaveScrapeCacheAsync(FolderScrapeCacheDto cache) => throw new NotSupportedException();
        public Task<FolderScrapeCacheDto?> LoadScrapeCacheAsync(string path) => throw new NotSupportedException();
        public Task SaveWatchStateAsync(WatchStateDto state) => throw new NotSupportedException();
        public Task<List<WatchStateDto>> ListWatchStateAsync() => throw new NotSupportedException();
        public Task<List<RecentEntryDto>> LoadRecentEntriesAsync(int maxEntries = 100) => throw new NotSupportedException();
        public Task UpsertRecentEntryAsync(RecentEntryDto entry, string? replaceEntryId = null, int maxEntries = 100) => throw new NotSupportedException();
        public Task DeleteRecentEntryAsync(string id) => throw new NotSupportedException();
        public Task ClearRecentEntriesAsync() => throw new NotSupportedException();

        public Task<FolderStats> GetFolderStatsAsync(string folderPath)
        {
            QueryCount++;
            return Task.FromResult(new FolderStats(1, TimeSpan.FromMinutes(20), 1));
        }
    }
}
