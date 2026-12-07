using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.Services;

public class PlaylistServiceTests
{
    private sealed class FakeThumbnailService : IPlaylistThumbnailService
    {
        public readonly List<string> DeletedIds = new();

        public Task<byte[]?> ReadThumbnailAsync(string playlistId, CancellationToken cancellationToken = default) =>
            Task.FromResult<byte[]?>(null);

        public Task<byte[]?> BuildAndCacheThumbnailAsync(string playlistId, IReadOnlyList<PlaylistThumbnailItem> items, CancellationToken cancellationToken = default) =>
            Task.FromResult<byte[]?>(null);

        public Task DeleteThumbnailAsync(string playlistId)
        {
            DeletedIds.Add(playlistId);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeDatabaseService : IDatabaseService
    {
        public readonly Dictionary<string, PlaylistRecordDto> Playlists = new();

        public Task InitializeAsync() => Task.CompletedTask;
        public Task<RawCacheLoadResultDto> LoadLibraryCacheAsync(MediaPlaybackType mediaType) => throw new NotImplementedException();
        public Task SaveMusicCacheAsync(IReadOnlyList<string> folderPaths, IReadOnlyList<MusicCacheRecordDto> records) => throw new NotImplementedException();
        public Task SaveVideoCacheAsync(IReadOnlyList<string> folderPaths, IReadOnlyList<VideoCacheRecordDto> records) => throw new NotImplementedException();
        public Task ReplacePlaybackProgressAsync(IReadOnlyList<MediaPlaybackProgress> snapshot) => throw new NotImplementedException();
        public Task<List<MediaPlaybackProgress>> LoadPlaybackProgressAsync() => throw new NotImplementedException();
        public Task<List<RecentEntryDto>> LoadRecentEntriesAsync(int maxEntries = 100) => throw new NotImplementedException();
        public Task UpsertRecentEntryAsync(RecentEntryDto entry, string? replaceEntryId = null, int maxEntries = 100) => throw new NotImplementedException();
        public Task SaveFolderMetadataAsync(FolderMetadataDto metadata) => Task.CompletedTask;
        public Task<FolderMetadataDto?> LoadFolderMetadataAsync(string path) => Task.FromResult<FolderMetadataDto?>(null);
        public Task<List<FolderMetadataDto>> ListFolderMetadataAsync() => Task.FromResult(new List<FolderMetadataDto>());
        public Task<string?> SetFolderPosterAsync(string path, string posterFile, PosterSource source, string? posterUrl = null) => Task.FromResult<string?>(null);
        public Task SetFolderCustomTitleAsync(string path, string? customTitle) => Task.CompletedTask;
        public Task SetFolderProviderPinAsync(string path, string? pin) => Task.CompletedTask;
        public Task<string?> ClearManualFolderPosterAsync(string path) => Task.FromResult<string?>(null);
        public Task DeleteFolderMetadataAsync(string path) => Task.CompletedTask;
        public Task SaveScrapeCacheAsync(FolderScrapeCacheDto cache) => Task.CompletedTask;
        public Task<FolderScrapeCacheDto?> LoadScrapeCacheAsync(string path) => Task.FromResult<FolderScrapeCacheDto?>(null);
        public Task ClearScrapeCacheAsync() => Task.CompletedTask;
        public Task SaveWatchStateAsync(WatchStateDto state) => Task.CompletedTask;
        public Task<WatchStateDto?> LoadWatchStateAsync(string location) => Task.FromResult<WatchStateDto?>(null);
        public Task<List<WatchStateDto>> ListWatchStateAsync() => Task.FromResult(new List<WatchStateDto>());
        public Task DeleteWatchStateAsync(string location) => Task.CompletedTask;
        public Task<FolderStats> GetFolderStatsAsync(string folderPath) => Task.FromResult(default(FolderStats));
        public Task DeleteRecentEntryAsync(string id) => throw new NotImplementedException();
        public Task ClearRecentEntriesAsync() => throw new NotImplementedException();

        public Task SavePlaylistAsync(PlaylistRecordDto playlist)
        {
            Playlists[playlist.Id] = playlist;
            return Task.CompletedTask;
        }

        public Task<PlaylistRecordDto?> LoadPlaylistAsync(string id)
        {
            Playlists.TryGetValue(id, out var record);
            return Task.FromResult(record);
        }

        public Task<List<PlaylistRecordDto>> ListPlaylistsAsync()
        {
            return Task.FromResult(new List<PlaylistRecordDto>(Playlists.Values));
        }

        public Task DeletePlaylistAsync(string id)
        {
            Playlists.Remove(id);
            return Task.CompletedTask;
        }
    }

    [Test]
    public async Task AddToPlaylistAsync_ValidItems_AppendsAndSaves()
    {
        var db = new FakeDatabaseService();
        var playlist = new PlaylistRecordDto
        {
            Id = "p1",
            DisplayName = "My Playlist",
            LastUpdated = DateTimeOffset.UtcNow,
            Items = new List<RawMediaRecordDto>()
        };
        await db.SavePlaylistAsync(playlist);

        var service = new PlaylistService(db, null!, null!);
        var media = new MediaViewModel(new Screenbox.Core.MediaSources.UriMediaSource(new Uri("https://example.com/test.mp3")))
        {
            Name = "Test Song"
        };

        await service.AddToPlaylistAsync("p1", new[] { media });

        var updated = await service.LoadPlaylistAsync("p1");
        await Assert.That(updated).IsNotNull();
        await Assert.That(updated!.Items.Count).IsEqualTo(1);
        await Assert.That(updated.Items[0].Title).IsEqualTo("Test Song");
    }

    [Test]
    public async Task AddToPlaylistAsync_NonExistentPlaylist_ThrowsInvalidOperationException()
    {
        var db = new FakeDatabaseService();
        var service = new PlaylistService(db, null!, null!);
        var media = new MediaViewModel(new Screenbox.Core.MediaSources.UriMediaSource(new Uri("https://example.com/test.mp3")));

        await Assert.That(async () => await service.AddToPlaylistAsync("non-existent", new[] { media }))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task DeletePlaylistAsync_RemovesFromDatabaseAndDeletesThumbnail()
    {
        var db = new FakeDatabaseService();
        var thumbnails = new FakeThumbnailService();
        var playlist = new PlaylistRecordDto
        {
            Id = "p1",
            DisplayName = "My Playlist",
            LastUpdated = DateTimeOffset.UtcNow,
            Items = new List<RawMediaRecordDto>()
        };
        await db.SavePlaylistAsync(playlist);

        var service = new PlaylistService(db, null!, thumbnails);
        await service.DeletePlaylistAsync("p1");

        var loaded = await service.LoadPlaylistAsync("p1");
        await Assert.That(loaded).IsNull();
        await Assert.That(thumbnails.DeletedIds.Count).IsEqualTo(1);
        await Assert.That(thumbnails.DeletedIds[0]).IsEqualTo("p1");
    }
}
