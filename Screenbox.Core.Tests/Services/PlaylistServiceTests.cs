using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Windows.Storage;
using Windows.Storage.Search;

namespace Screenbox.Core.Tests.Services;

public class PlaylistServiceTests
{
    private sealed class FakeFilesService : IFilesService
    {
        public List<IFileMediaSource> EnsuredSources { get; } = new();
        public List<string> ReleasedTokens { get; } = new();

        public Task<string?> EnsureFileAccessTokenAsync(IFileMediaSource fileSource)
        {
            EnsuredSources.Add(fileSource);
            string token = string.IsNullOrEmpty(fileSource.Token)
                ? "token:" + fileSource.Path
                : fileSource.Token!;
            fileSource.Token = token;
            return Task.FromResult<string?>(token);
        }

        public void ReleaseFileAccessToken(string? token)
        {
            if (token is not null)
            {
                ReleasedTokens.Add(token);
            }
        }

        public Task<StorageFile?> ResolveFileAsync(IFileMediaSource fileSource) =>
            Task.FromResult(fileSource.TryGetStorageFile(out StorageFile? file) ? file : null);
        public Task<StorageFileQueryResult?> GetNeighboringFilesQueryAsync(StorageFile file, QueryOptions? options = null) => throw new NotImplementedException();
        public Task<StorageFile?> GetNextFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) => throw new NotImplementedException();
        public Task<StorageFile?> GetPreviousFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) => throw new NotImplementedException();
        public StorageItemQueryResult GetSupportedItems(StorageFolder folder) => throw new NotImplementedException();
        public Windows.Foundation.IAsyncOperation<uint> GetSupportedItemCountAsync(StorageFolder folder) => throw new NotImplementedException();
        public Windows.Foundation.IAsyncOperation<StorageFile> PickFileAsync(params string[] formats) => throw new NotImplementedException();
        public Windows.Foundation.IAsyncOperation<IReadOnlyList<StorageFile>> PickMultipleFilesAsync(params string[] formats) => throw new NotImplementedException();
        public Windows.Foundation.IAsyncOperation<StorageFile> PickSaveFileAsync(string suggestedFileName, IDictionary<string, IList<string>> fileTypes, Windows.Storage.Pickers.PickerLocationId startLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder) => throw new NotImplementedException();
        public Windows.Foundation.IAsyncOperation<StorageFolder> PickFolderAsync() => throw new NotImplementedException();
        public Task OpenFileLocationAsync(string path) => Task.CompletedTask;
        public Task OpenFileLocationAsync(StorageFile file) => Task.CompletedTask;
        public Task OpenFolderAsync(StorageFolder folder) => Task.CompletedTask;
        public string? AddToRecent(IStorageItem item) => null;
        public Windows.Foundation.IAsyncOperation<StorageFolder> GetFrameCaptureFolderAsync(string token) => throw new NotImplementedException();
        public string SetFrameCaptureFolder(StorageFolder folder, string? previousToken = null) => throw new NotImplementedException();
        public Task<StorageFile> SaveSnapshotAsync(IMediaPlayer mediaPlayer, string frameCaptureFolderToken) => throw new NotImplementedException();
        public Task<StorageFile?> TryGetFileFromPathAsync(string path) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFolder?> TryGetFolderFromPathAsync(string path) => Task.FromResult<StorageFolder?>(null);
        public Task<StorageFile?> TryGetFileFromTokenAsync(string? token) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFolder?> TryGetFolderFromTokenAsync(string? token) => Task.FromResult<StorageFolder?>(null);
    }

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
        public Task DeleteRecentEntryAsync(string id) => throw new NotImplementedException();
        public Task ClearRecentEntriesAsync() => throw new NotImplementedException();

        public Task SavePlaylistAsync(PlaylistRecordDto playlist)
        {
            Playlists[playlist.Id] = Clone(playlist);
            return Task.CompletedTask;
        }

        public Task<PlaylistRecordDto?> LoadPlaylistAsync(string id)
        {
            Playlists.TryGetValue(id, out var record);
            return Task.FromResult(record is null ? null : Clone(record));
        }

        public Task<List<PlaylistRecordDto>> ListPlaylistsAsync()
        {
            return Task.FromResult(Playlists.Values.Select(Clone).ToList());
        }

        public Task<HashSet<string>> GetPlaylistTokensAsync()
        {
            HashSet<string> tokens = Playlists.Values
                .SelectMany(playlist => playlist.Items)
                .Select(item => item.Token)
                .OfType<string>()
                .Where(token => token.Length > 0)
                .ToHashSet(StringComparer.Ordinal);
            return Task.FromResult(tokens);
        }

        private static PlaylistRecordDto Clone(PlaylistRecordDto playlist) => new()
        {
            Id = playlist.Id,
            DisplayName = playlist.DisplayName,
            LastUpdated = playlist.LastUpdated,
            Items = playlist.Items.Select(item => new RawMediaRecordDto
            {
                Path = item.Path,
                Token = item.Token,
                Title = item.Title,
                MediaType = item.MediaType,
                DateAdded = item.DateAdded,
                Duration = item.Duration,
                Year = item.Year,
                Artist = item.Artist,
                Album = item.Album,
                AlbumArtist = item.AlbumArtist,
                Composers = item.Composers,
                Genre = item.Genre,
                TrackNumber = item.TrackNumber,
                Bitrate = item.Bitrate,
                Subtitle = item.Subtitle,
                Producers = item.Producers,
                Writers = item.Writers,
                Width = item.Width,
                Height = item.Height,
                VideoBitrate = item.VideoBitrate,
            }).ToList(),
        };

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

        var service = new PlaylistService(db, null!, null!, null!);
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
        var service = new PlaylistService(db, null!, null!, null!);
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

        var service = new PlaylistService(db, null!, thumbnails, null!);
        await service.DeletePlaylistAsync("p1");

        var loaded = await service.LoadPlaylistAsync("p1");
        await Assert.That(loaded).IsNull();
        await Assert.That(thumbnails.DeletedIds.Count).IsEqualTo(1);
        await Assert.That(thumbnails.DeletedIds[0]).IsEqualTo("p1");
    }

    [Test]
    public async Task AddToPlaylistAsync_FileBackedMedia_PersistsAccessToken()
    {
        var db = new FakeDatabaseService();
        await db.SavePlaylistAsync(new PlaylistRecordDto
        {
            Id = "p1",
            DisplayName = "Videos",
            LastUpdated = DateTimeOffset.UtcNow,
            Items = new List<RawMediaRecordDto>()
        });
        var filesService = new FakeFilesService();
        var service = new PlaylistService(db, null!, null!, filesService);
        var source = new FileMediaSource(@"D:\Videos\clip.mp4");
        var media = new MediaViewModel(source) { Name = "clip" };

        await service.AddToPlaylistAsync("p1", new[] { media });

        PlaylistRecordDto? updated = await service.LoadPlaylistAsync("p1");
        await Assert.That(updated).IsNotNull();
        await Assert.That(updated!.Items).HasSingleItem();
        await Assert.That(updated.Items[0].Token).IsEqualTo(@"token:D:\Videos\clip.mp4");
        await Assert.That(filesService.EnsuredSources).HasSingleItem();
        await Assert.That(filesService.EnsuredSources[0]).IsSameReferenceAs(source);
    }

    [Test]
    public async Task DeletePlaylistAsync_ReleasesOnlyTokensNotReferencedByOtherPlaylists()
    {
        var db = new FakeDatabaseService();
        await db.SavePlaylistAsync(new PlaylistRecordDto
        {
            Id = "p1",
            DisplayName = "Playlist 1",
            LastUpdated = DateTimeOffset.UtcNow,
            Items = new List<RawMediaRecordDto>
            {
                new() { Path = @"D:\Videos\a.mp4", Token = "tok_shared" },
                new() { Path = @"D:\Videos\b.mp4", Token = "tok_only_p1" },
            }
        });
        await db.SavePlaylistAsync(new PlaylistRecordDto
        {
            Id = "p2",
            DisplayName = "Playlist 2",
            LastUpdated = DateTimeOffset.UtcNow,
            Items = new List<RawMediaRecordDto>
            {
                new() { Path = @"D:\Videos\a.mp4", Token = "tok_shared" },
            }
        });
        var filesService = new FakeFilesService();
        var service = new PlaylistService(db, null!, new FakeThumbnailService(), filesService);

        await service.DeletePlaylistAsync("p1");

        await Assert.That(filesService.ReleasedTokens).HasSingleItem();
        await Assert.That(filesService.ReleasedTokens[0]).IsEqualTo("tok_only_p1");
    }

    [Test]
    public async Task SavePlaylistAsync_RemovedItem_ReleasesItsUnreferencedToken()
    {
        var db = new FakeDatabaseService();
        await db.SavePlaylistAsync(new PlaylistRecordDto
        {
            Id = "p1",
            DisplayName = "Playlist 1",
            LastUpdated = DateTimeOffset.UtcNow,
            Items = new List<RawMediaRecordDto>
            {
                new() { Path = @"D:\Videos\a.mp4", Token = "tok_keep" },
                new() { Path = @"D:\Videos\b.mp4", Token = "tok_removed" },
            }
        });
        var filesService = new FakeFilesService();
        var service = new PlaylistService(db, null!, new FakeThumbnailService(), filesService);

        PlaylistRecordDto? playlist = await service.LoadPlaylistAsync("p1");
        await Assert.That(playlist).IsNotNull();
        playlist!.Items.RemoveAt(1);
        playlist.LastUpdated = DateTimeOffset.UtcNow;
        await service.SavePlaylistAsync(playlist);

        await Assert.That(filesService.ReleasedTokens).HasSingleItem();
        await Assert.That(filesService.ReleasedTokens[0]).IsEqualTo("tok_removed");
    }
}
