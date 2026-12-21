using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;

namespace Screenbox.Core.Tests.Database;

public sealed class DatabaseServiceTests
{
    [Test]
    public async Task InitializeAsync_CreatesDatabaseAndAllRequiredTables()
    {
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };

        await dbService.InitializeAsync();

        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        await Assert.That(File.Exists(dbPath)).IsTrue().Because("Database file screenbox.db should be created.");

        using var connection = new SqliteConnection($"Data Source={dbPath}");
        connection.Open();

        string[] requiredTables = ["library_folders", "media_records", "playback_progress", "recent_entries", "playlists", "playlist_items", "network_sources"];
        foreach (string tableName in requiredTables)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@name;";
            cmd.Parameters.AddWithValue("@name", tableName);
            long count = (long)(cmd.ExecuteScalar() ?? 0L);
            await Assert.That(count).IsEqualTo(1L);
        }
    }

    [Test]
    public async Task SaveMusicCacheAsync_And_LoadLibraryCacheAsync_PersistsAndRetrievesMusicRecords()
    {
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await dbService.InitializeAsync();

        List<string> folders = [@"C:\Music\Folder1", @"C:\Music\Folder2"];
        List<MusicCacheRecordDto> musicRecords =
        [
            new MusicCacheRecordDto
            {
                Path = @"C:\Music\Folder1\song1.mp3",
                Title = "Song One",
                Artist = "Artist Alpha",
                Album = "Album One",
                AlbumArtist = "Artist Alpha",
                Composers = "Composer X",
                Genre = "Rock",
                TrackNumber = 1,
                Bitrate = 320000,
                DateAdded = DateTimeOffset.UtcNow,
                Duration = TimeSpan.FromMinutes(3.5),
                Year = 2024,
            },
            new MusicCacheRecordDto
            {
                Path = @"C:\Music\Folder2\song2.flac",
                Title = "Song Two",
                Artist = "Artist Beta",
                Album = "Album Two",
                AlbumArtist = "Artist Beta",
                Composers = "Composer Y",
                Genre = "Jazz",
                TrackNumber = 2,
                Bitrate = 1411000,
                DateAdded = DateTimeOffset.UtcNow,
                Duration = TimeSpan.FromMinutes(4.2),
                Year = 2025,
            }
        ];

        await dbService.SaveMusicCacheAsync(folders, musicRecords);

        RawCacheLoadResultDto result = await dbService.LoadLibraryCacheAsync(MediaPlaybackType.Music);

        await Assert.That(result.FolderPaths.Count).IsEqualTo(2);
        await Assert.That(result.FolderPaths).Contains(@"C:\Music\Folder1");
        await Assert.That(result.FolderPaths).Contains(@"C:\Music\Folder2");

        await Assert.That(result.Records.Count).IsEqualTo(2);
        RawMediaRecordDto? song1 = result.Records.Find(r => r.Path == @"C:\Music\Folder1\song1.mp3");
        await Assert.That(song1).IsNotNull();
        await Assert.That(song1.Title).IsEqualTo("Song One");
        await Assert.That(song1.Artist).IsEqualTo("Artist Alpha");
        await Assert.That(song1.Album).IsEqualTo("Album One");
        await Assert.That(song1.TrackNumber).IsEqualTo(1u);
        await Assert.That(song1.MediaType).IsEqualTo(MediaPlaybackType.Music);
    }

    [Test]
    public async Task SaveVideoCacheAsync_And_LoadLibraryCacheAsync_PersistsAndRetrievesVideoRecords()
    {
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await dbService.InitializeAsync();

        List<string> folders = [@"C:\Videos\Movies"];
        List<VideoCacheRecordDto> videoRecords =
        [
            new VideoCacheRecordDto
            {
                Path = @"C:\Videos\Movies\clip.mp4",
                Title = "Sample Clip",
                Subtitle = "Eng",
                Producers = "Producer A",
                Writers = "Writer B",
                Width = 1920,
                Height = 1080,
                VideoBitrate = 5000000,
                DateAdded = DateTimeOffset.UtcNow,
                Duration = TimeSpan.FromHours(1.5),
                Year = 2023,
            }
        ];

        await dbService.SaveVideoCacheAsync(folders, videoRecords);

        RawCacheLoadResultDto result = await dbService.LoadLibraryCacheAsync(MediaPlaybackType.Video);

        await Assert.That(result.FolderPaths).HasSingleItem();
        await Assert.That(result.FolderPaths[0]).IsEqualTo(@"C:\Videos\Movies");

        await Assert.That(result.Records).HasSingleItem();
        RawMediaRecordDto video = result.Records[0];
        await Assert.That(video.Path).IsEqualTo(@"C:\Videos\Movies\clip.mp4");
        await Assert.That(video.Title).IsEqualTo("Sample Clip");
        await Assert.That(video.Width).IsEqualTo(1920u);
        await Assert.That(video.Height).IsEqualTo(1080u);
        await Assert.That(video.MediaType).IsEqualTo(MediaPlaybackType.Video);
    }

    [Test]
    public async Task SaveMusicCacheAsync_ClearsStaleRecordsOnRescan()
    {
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await dbService.InitializeAsync();

        // Initial save with two songs
        List<string> folders = [@"C:\Music\Folder1", @"C:\Music\Folder2"];
        List<MusicCacheRecordDto> initialRecords =
        [
            new MusicCacheRecordDto { Path = @"C:\Music\Folder1\song1.mp3", Title = "Song One" },
            new MusicCacheRecordDto { Path = @"C:\Music\Folder2\song2.mp3", Title = "Song Two" },
        ];
        await dbService.SaveMusicCacheAsync(folders, initialRecords);

        // Re-save with only one folder/song (simulating folder removal + refresh)
        List<string> updatedFolders = [@"C:\Music\Folder1"];
        List<MusicCacheRecordDto> updatedRecords =
        [
            new MusicCacheRecordDto { Path = @"C:\Music\Folder1\song1.mp3", Title = "Song One" },
        ];
        await dbService.SaveMusicCacheAsync(updatedFolders, updatedRecords);

        RawCacheLoadResultDto result = await dbService.LoadLibraryCacheAsync(MediaPlaybackType.Music);

        await Assert.That(result.Records).HasSingleItem();
        await Assert.That(result.Records[0].Path).IsEqualTo(@"C:\Music\Folder1\song1.mp3");
    }

    [Test]
    public async Task SaveVideoCacheAsync_ClearsStaleRecordsOnRescan()
    {
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await dbService.InitializeAsync();

        // Initial save with two videos
        List<string> folders = [@"C:\Videos\Folder1", @"C:\Videos\Folder2"];
        List<VideoCacheRecordDto> initialRecords =
        [
            new VideoCacheRecordDto { Path = @"C:\Videos\Folder1\video1.mp4", Title = "Video One" },
            new VideoCacheRecordDto { Path = @"C:\Videos\Folder2\video2.mp4", Title = "Video Two" },
        ];
        await dbService.SaveVideoCacheAsync(folders, initialRecords);

        // Re-save with only one folder/video (simulating folder removal + refresh)
        List<string> updatedFolders = [@"C:\Videos\Folder1"];
        List<VideoCacheRecordDto> updatedRecords =
        [
            new VideoCacheRecordDto { Path = @"C:\Videos\Folder1\video1.mp4", Title = "Video One" },
        ];
        await dbService.SaveVideoCacheAsync(updatedFolders, updatedRecords);

        RawCacheLoadResultDto result = await dbService.LoadLibraryCacheAsync(MediaPlaybackType.Video);

        await Assert.That(result.Records).HasSingleItem();
        await Assert.That(result.Records[0].Path).IsEqualTo(@"C:\Videos\Folder1\video1.mp4");
    }

    [Test]
    public async Task PlaylistOperations_SaveLoadListAndDelete_BehavesCorrectly()
    {
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await dbService.InitializeAsync();

        var playlistDto = new PlaylistRecordDto
        {
            Id = "pl_001",
            DisplayName = "My Favorites",
            LastUpdated = DateTimeOffset.UtcNow,
            Items =
            [
                new RawMediaRecordDto { Path = @"C:\Media\track1.mp3", Title = "Track 1" },
                new RawMediaRecordDto { Path = @"C:\Media\track2.mp3", Title = "Track 2" },
            ]
        };

        // 1. Save Playlist
        await dbService.SavePlaylistAsync(playlistDto);

        // 2. Load Playlist
        PlaylistRecordDto? loaded = await dbService.LoadPlaylistAsync("pl_001");
        await Assert.That(loaded).IsNotNull();
        await Assert.That(loaded.Id).IsEqualTo("pl_001");
        await Assert.That(loaded.DisplayName).IsEqualTo("My Favorites");
        await Assert.That(loaded.Items.Count).IsEqualTo(2);
        await Assert.That(loaded.Items[0].Path).IsEqualTo(@"C:\Media\track1.mp3");
        await Assert.That(loaded.Items[1].Path).IsEqualTo(@"C:\Media\track2.mp3");

        // 3. List Playlists
        List<PlaylistRecordDto> playlists = await dbService.ListPlaylistsAsync();
        await Assert.That(playlists).HasSingleItem();
        await Assert.That(playlists[0].Id).IsEqualTo("pl_001");

        // 4. Delete Playlist
        await dbService.DeletePlaylistAsync("pl_001");
        PlaylistRecordDto? deleted = await dbService.LoadPlaylistAsync("pl_001");
        await Assert.That(deleted).IsNull();
    }

    [Test]
    public async Task PlaybackProgressOperations_SaveAndLoad_RoundtripsPositionTicks()
    {
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await dbService.InitializeAsync();

        string location = @"C:\Media\movie.mkv";
        TimeSpan expectedPosition = TimeSpan.FromMinutes(42.5);

        List<MediaPlaybackProgress> snapshot = [new MediaPlaybackProgress(location, expectedPosition)];
        await dbService.ReplacePlaybackProgressAsync(snapshot);

        List<MediaPlaybackProgress> loadedList = await dbService.LoadPlaybackProgressAsync();
        await Assert.That(loadedList).HasSingleItem();
        await Assert.That(loadedList[0].Location).IsEqualTo(location);
        await Assert.That(loadedList[0].Position.Ticks).IsEqualTo(expectedPosition.Ticks);
    }

    [Test]
    public async Task RecentEntryOperations_UpsertLoadDeduplicateUpgradeAndPrune_BehavesCorrectly()
    {
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await dbService.InitializeAsync();

        string singleId = QueueOrigin.GetEntryId(RecentItemKind.SingleMedia, @"C:\Music\track1.mp3");
        var singleEntry = new RecentEntryDto
        {
            Id = singleId,
            Kind = RecentItemKind.SingleMedia,
            SourceId = @"C:\Music\track1.mp3",
            Title = "Track 1",
            Token = "token_abc",
            LastPlayed = DateTimeOffset.UtcNow.AddMinutes(-10),
        };

        await dbService.UpsertRecentEntryAsync(singleEntry);

        var loaded = await dbService.LoadRecentEntriesAsync();
        await Assert.That(loaded).HasSingleItem();
        await Assert.That(loaded[0].Id).IsEqualTo(singleId);
        await Assert.That(loaded[0].SourceId).IsEqualTo(@"C:\Music\track1.mp3");
        await Assert.That(loaded[0].Token).IsEqualTo("token_abc");
        await Assert.That(loaded[0].MediaRecord).IsNull();

        await dbService.SaveMusicCacheAsync(
            (string[])[@"C:\Music"],
            (MusicCacheRecordDto[])[
                new MusicCacheRecordDto
                {
                    Path = @"C:\Music\track1.mp3",
                    Title = "Cached Track 1",
                    Artist = "Artist Alpha",
                    Album = "Album One",
                    Duration = TimeSpan.FromMinutes(3),
                    Year = 2024,
                }
            ]);

        loaded = await dbService.LoadRecentEntriesAsync();
        await Assert.That(loaded).HasSingleItem();
        await Assert.That(loaded[0].MediaRecord).IsNotNull();
        await Assert.That(loaded[0].MediaRecord!.Title).IsEqualTo("Cached Track 1");
        await Assert.That(loaded[0].MediaRecord!.Artist).IsEqualTo("Artist Alpha");
        await Assert.That(loaded[0].MediaRecord!.Album).IsEqualTo("Album One");
        await Assert.That(loaded[0].MediaRecord!.Duration).IsEqualTo(TimeSpan.FromMinutes(3));

        string folderId = QueueOrigin.GetEntryId(RecentItemKind.MediaCollection, @"C:\Music");
        var upgradedFolderEntry = new RecentEntryDto
        {
            Id = folderId,
            Kind = RecentItemKind.MediaCollection,
            SourceId = @"C:\Music",
            Title = "Music",
            Token = "folder_token_123",
            LastPlayed = DateTimeOffset.UtcNow.AddMinutes(-5),
        };

        await dbService.UpsertRecentEntryAsync(upgradedFolderEntry, replaceEntryId: singleId);

        loaded = await dbService.LoadRecentEntriesAsync();
        await Assert.That(loaded).HasSingleItem();
        await Assert.That(loaded[0].Id).IsEqualTo(folderId);
        await Assert.That(loaded[0].Kind).IsEqualTo(RecentItemKind.MediaCollection);
        await Assert.That(loaded[0].Token).IsEqualTo("folder_token_123");
        await Assert.That(loaded[0].MediaRecord).IsNull();

        var duplicateFolderEntry = new RecentEntryDto
        {
            Id = QueueOrigin.GetEntryId(RecentItemKind.MediaCollection, @"c:\music"),
            Kind = RecentItemKind.MediaCollection,
            SourceId = @"C:\Music",
            Title = "Music",
            Token = "folder_token_456",
            LastPlayed = DateTimeOffset.UtcNow,
        };

        await dbService.UpsertRecentEntryAsync(duplicateFolderEntry);
        loaded = await dbService.LoadRecentEntriesAsync();
        await Assert.That(loaded).HasSingleItem();
        await Assert.That(loaded[0].Id).IsEqualTo(folderId);
        await Assert.That(loaded[0].Token).IsEqualTo("folder_token_456");

        for (int i = 0; i < 4; i++)
        {
            string path = $@"C:\Videos\vid{i}.mp4";
            await dbService.UpsertRecentEntryAsync(
                new RecentEntryDto
                {
                    Id = QueueOrigin.GetEntryId(RecentItemKind.SingleMedia, path),
                    Kind = RecentItemKind.SingleMedia,
                    SourceId = path,
                    Title = $"Video {i}",
                    LastPlayed = DateTimeOffset.UtcNow.AddSeconds(i + 1),
                },
                maxEntries: 2);
        }

        loaded = await dbService.LoadRecentEntriesAsync();
        await Assert.That(loaded.Count).IsEqualTo(2);
        await Assert.That(loaded[0].Id).IsEqualTo(QueueOrigin.GetEntryId(RecentItemKind.SingleMedia, @"C:\Videos\vid3.mp4"));
        await Assert.That(loaded[1].Id).IsEqualTo(QueueOrigin.GetEntryId(RecentItemKind.SingleMedia, @"C:\Videos\vid2.mp4"));

        await dbService.DeleteRecentEntryAsync(loaded[0].Id);
        loaded = await dbService.LoadRecentEntriesAsync();
        await Assert.That(loaded).HasSingleItem();

        await dbService.ClearRecentEntriesAsync();
        loaded = await dbService.LoadRecentEntriesAsync();
        await Assert.That(loaded).IsEmpty();
    }

    [Test]
    public async Task InitializeAsync_SetsDurableSchemaUserVersion()
    {
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };

        await dbService.InitializeAsync();

        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        using var connection = OpenNonPooledConnection(dbPath);
        long userVersion = ReadUserVersion(connection);
        await Assert.That(userVersion).IsEqualTo(2L);
    }

    [Test]
    public async Task InitializeAsync_CacheTableSchemaDrift_PreservesPlaylistsAndItems()
    {
        using var fixture = new TestDirectoryFixture();
        var initialDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await initialDbService.InitializeAsync();
        await initialDbService.SavePlaylistAsync(CreateSamplePlaylist("pl_keep", "Keep Me"));
        SqliteConnection.ClearAllPools();

        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        using (var connection = OpenNonPooledConnection(dbPath))
        {
            ExecuteNonQuery(connection, "DROP TABLE media_records;");
            ExecuteNonQuery(connection, "CREATE TABLE media_records (path TEXT PRIMARY KEY);");
        }

        var reloadedDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await reloadedDbService.InitializeAsync();

        PlaylistRecordDto? playlist = await reloadedDbService.LoadPlaylistAsync("pl_keep");
        await Assert.That(playlist).IsNotNull();
        await Assert.That(playlist!.DisplayName).IsEqualTo("Keep Me");
        await Assert.That(playlist.Items.Count).IsEqualTo(2);
        await Assert.That(playlist.Items[0].Path).IsEqualTo(@"C:\Media\track1.mp3");
        await Assert.That(playlist.Items[1].Path).IsEqualTo(@"C:\Media\track2.mp3");

        using var verifyConnection = OpenNonPooledConnection(dbPath);
        using var columnCmd = verifyConnection.CreateCommand();
        columnCmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('media_records') WHERE name='title';";
        long hasTitleColumn = (long)(columnCmd.ExecuteScalar() ?? 0L);
        await Assert.That(hasTitleColumn).IsEqualTo(1L);
    }

    [Test]
    public async Task InitializeAsync_PlaylistsTableWithExtraColumn_DoesNotDropPlaylistData()
    {
        foreach (int initialVersion in new[] { 0, 1, 3 })
        {
            using var fixture = new TestDirectoryFixture();
            var initialDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
            {
                DbFolderPath = fixture.DirectoryPath,
            };
            await initialDbService.InitializeAsync();
            await initialDbService.SavePlaylistAsync(CreateSamplePlaylist("pl_drift", "Durable Playlist"));
            SqliteConnection.ClearAllPools();

            string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
            using (var connection = OpenNonPooledConnection(dbPath))
            {
                ExecuteNonQuery(connection, "ALTER TABLE playlists ADD COLUMN notes TEXT;");
                ExecuteNonQuery(connection, $"PRAGMA user_version = {initialVersion};");
            }

            var reloadedDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
            {
                DbFolderPath = fixture.DirectoryPath,
            };
            await reloadedDbService.InitializeAsync();

            PlaylistRecordDto? playlist = await reloadedDbService.LoadPlaylistAsync("pl_drift");
            await Assert.That(playlist).IsNotNull();
            await Assert.That(playlist!.DisplayName).IsEqualTo("Durable Playlist");
            await Assert.That(playlist.Items.Count).IsEqualTo(2);

            using var verifyConnection = OpenNonPooledConnection(dbPath);
            long expectedVersion = initialVersion <= 2 ? 2L : initialVersion;
            await Assert.That(ReadUserVersion(verifyConnection)).IsEqualTo(expectedVersion);
        }
    }

    [Test]
    public async Task InitializeAsync_CorruptDatabaseFile_QuarantinesBackupAndRecreatesDatabase()
    {
        using var fixture = new TestDirectoryFixture();
        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        byte[] corruptBytes = "not a sqlite database"u8.ToArray();
        await File.WriteAllBytesAsync(dbPath, corruptBytes);

        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await dbService.InitializeAsync();

        string corruptBackupPath = dbPath + ".corrupt";
        await Assert.That(File.Exists(corruptBackupPath)).IsTrue();
        byte[] backupBytes = await File.ReadAllBytesAsync(corruptBackupPath);
        await Assert.That(backupBytes.SequenceEqual(corruptBytes)).IsTrue();

        using (var connection = OpenNonPooledConnection(dbPath))
        {
            await Assert.That(ReadUserVersion(connection)).IsEqualTo(2L);
        }

        await dbService.SavePlaylistAsync(CreateSamplePlaylist("pl_after_corrupt", "Recovered DB"));
        PlaylistRecordDto? loaded = await dbService.LoadPlaylistAsync("pl_after_corrupt");
        await Assert.That(loaded).IsNotNull();
        await Assert.That(loaded!.Items.Count).IsEqualTo(2);
    }

    [Test]
    public async Task InitializeAsync_TransientFileLock_PreservesDatabaseAndAllowsRetry()
    {
        using var fixture = new TestDirectoryFixture();
        var initialDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await initialDbService.InitializeAsync();
        await initialDbService.SavePlaylistAsync(CreateSamplePlaylist("pl_locked", "Locked DB Playlist"));
        SqliteConnection.ClearAllPools();

        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        var retryDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };

        using (new FileStream(dbPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.That(async () => await retryDbService.InitializeAsync()).Throws<SqliteException>();
            await Assert.That(File.Exists(dbPath)).IsTrue();
            await Assert.That(File.Exists(dbPath + ".corrupt")).IsFalse();
        }

        await retryDbService.InitializeAsync();

        PlaylistRecordDto? loaded = await retryDbService.LoadPlaylistAsync("pl_locked");
        await Assert.That(loaded).IsNotNull();
        await Assert.That(loaded!.DisplayName).IsEqualTo("Locked DB Playlist");
        await Assert.That(loaded.Items.Count).IsEqualTo(2);
    }

    [Test]
    public async Task InitializeAsync_PartiallyCorruptDatabase_SalvagesPlaylistsMetadataOrderDuplicatesAndDamagedTimestamp()
    {
        using var fixture = new TestDirectoryFixture();
        var initialDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await initialDbService.InitializeAsync();

        var expectedTimestamp = new DateTimeOffset(2026, 1, 15, 10, 30, 0, TimeSpan.Zero);
        await initialDbService.SavePlaylistAsync(new PlaylistRecordDto
        {
            Id = "pl_valid",
            DisplayName = "Favorites Mix",
            LastUpdated = expectedTimestamp,
            Items =
            [
                new RawMediaRecordDto { Path = @"C:\Media\track_b.mp3" },
                new RawMediaRecordDto { Path = @"C:\Media\track_a.mp3" },
                new RawMediaRecordDto { Path = @"C:\Media\track_b.mp3" },
            ],
        });
        await initialDbService.SavePlaylistAsync(new PlaylistRecordDto
        {
            Id = "pl_damaged_ts",
            DisplayName = "Damaged Timestamp",
            LastUpdated = expectedTimestamp,
            Items =
            [
                new RawMediaRecordDto { Path = @"C:\Media\track_c.mp3" },
            ],
        });
        SqliteConnection.ClearAllPools();

        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        int pageSize;
        int mediaRecordsRootPage;
        using (var connection = OpenNonPooledConnection(dbPath))
        {
            ExecuteNonQuery(connection, "PRAGMA journal_mode=DELETE;");
            ExecuteNonQuery(connection, "UPDATE playlists SET last_updated = -1 WHERE id = 'pl_damaged_ts';");
            ExecuteNonQuery(connection, "DROP TABLE media_records;");
            ExecuteNonQuery(connection, "CREATE TABLE media_records (path TEXT PRIMARY KEY, payload TEXT);");

            using var insertCmd = connection.CreateCommand();
            insertCmd.CommandText = "INSERT INTO media_records (path, payload) VALUES (@path, @payload);";
            var pathParam = insertCmd.Parameters.Add("@path", SqliteType.Text);
            var payloadParam = insertCmd.Parameters.Add("@payload", SqliteType.Text);
            string payload = new('x', 1000);
            for (int i = 0; i < 30; i++)
            {
                pathParam.Value = $@"C:\Media\dummy_{i}.mp3";
                payloadParam.Value = payload;
                insertCmd.ExecuteNonQuery();
            }

            pageSize = (int)ReadScalarInt64(connection, "PRAGMA page_size;");
            mediaRecordsRootPage = (int)ReadScalarInt64(connection, "SELECT rootpage FROM sqlite_master WHERE type='table' AND name='media_records';");
        }

        SqliteConnection.ClearAllPools();
        await CorruptDatabasePagesAsync(dbPath, pageSize, mediaRecordsRootPage - 1);

        var recoveredDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await recoveredDbService.InitializeAsync();

        await Assert.That(File.Exists(dbPath + ".corrupt")).IsTrue();

        PlaylistRecordDto? validPlaylist = await recoveredDbService.LoadPlaylistAsync("pl_valid");
        await Assert.That(validPlaylist).IsNotNull();
        await Assert.That(validPlaylist!.DisplayName).IsEqualTo("Favorites Mix");
        await Assert.That(validPlaylist.LastUpdated.UtcTicks).IsEqualTo(expectedTimestamp.UtcTicks);
        await Assert.That(validPlaylist.Items.Count).IsEqualTo(3);
        await Assert.That(validPlaylist.Items[0].Path).IsEqualTo(@"C:\Media\track_b.mp3");
        await Assert.That(validPlaylist.Items[1].Path).IsEqualTo(@"C:\Media\track_a.mp3");
        await Assert.That(validPlaylist.Items[2].Path).IsEqualTo(@"C:\Media\track_b.mp3");

        PlaylistRecordDto? damagedTsPlaylist = await recoveredDbService.LoadPlaylistAsync("pl_damaged_ts");
        await Assert.That(damagedTsPlaylist).IsNotNull();
        await Assert.That(damagedTsPlaylist!.DisplayName).IsEqualTo("Damaged Timestamp");
        await Assert.That(damagedTsPlaylist.Items).HasSingleItem();
        await Assert.That(damagedTsPlaylist.Items[0].Path).IsEqualTo(@"C:\Media\track_c.mp3");
    }

    [Test]
    public async Task InitializeAsync_CorruptPlaylistsLeafPage_SalvagesReadablePlaylistsWithItems()
    {
        using var fixture = new TestDirectoryFixture();
        var initialDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await initialDbService.InitializeAsync();

        for (int i = 0; i < 60; i++)
        {
            await initialDbService.SavePlaylistAsync(new PlaylistRecordDto
            {
                Id = $"pl_{i:D2}",
                DisplayName = $"Playlist {i:D2} " + new string('A', 400),
                LastUpdated = DateTimeOffset.UtcNow,
                Items =
                [
                    new RawMediaRecordDto { Path = $@"C:\Media\item_{i:D2}_first.mp3" },
                    new RawMediaRecordDto { Path = $@"C:\Media\item_{i:D2}_second.mp3" },
                ],
            });
        }

        SqliteConnection.ClearAllPools();

        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        int pageSize;
        int mediaRecordsRootPage;
        int playlistsRootPage;
        using (var connection = OpenNonPooledConnection(dbPath))
        {
            ExecuteNonQuery(connection, "PRAGMA journal_mode=DELETE;");
            ExecuteNonQuery(connection, "DROP TABLE media_records;");
            ExecuteNonQuery(connection, "CREATE TABLE media_records (path TEXT PRIMARY KEY, payload TEXT);");

            using var insertCmd = connection.CreateCommand();
            insertCmd.CommandText = "INSERT INTO media_records (path, payload) VALUES (@path, @payload);";
            var pathParam = insertCmd.Parameters.Add("@path", SqliteType.Text);
            var payloadParam = insertCmd.Parameters.Add("@payload", SqliteType.Text);
            string payload = new('x', 1000);
            for (int i = 0; i < 30; i++)
            {
                pathParam.Value = $@"C:\Media\dummy_{i}.mp3";
                payloadParam.Value = payload;
                insertCmd.ExecuteNonQuery();
            }

            pageSize = (int)ReadScalarInt64(connection, "PRAGMA page_size;");
            mediaRecordsRootPage = (int)ReadScalarInt64(connection, "SELECT rootpage FROM sqlite_master WHERE type='table' AND name='media_records';");
            playlistsRootPage = (int)ReadScalarInt64(connection, "SELECT rootpage FROM sqlite_master WHERE type='table' AND name='playlists';");
        }

        SqliteConnection.ClearAllPools();

        byte[] dbBytes = await File.ReadAllBytesAsync(dbPath);
        int pl00PageIndex = FindPageIndexContaining(dbBytes, pageSize, "Playlist 00 ");
        int pl59PageIndex = FindPageIndexContaining(dbBytes, pageSize, "Playlist 59 ");
        await Assert.That(pl00PageIndex).IsGreaterThan(0);
        await Assert.That(pl59PageIndex).IsGreaterThan(0);
        await Assert.That(pl59PageIndex).IsNotEqualTo(playlistsRootPage - 1);
        await Assert.That(pl59PageIndex).IsNotEqualTo(pl00PageIndex);

        await CorruptDatabasePagesAsync(dbPath, pageSize, mediaRecordsRootPage - 1, pl59PageIndex);

        var recoveredDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await recoveredDbService.InitializeAsync();

        PlaylistRecordDto? firstPlaylist = await recoveredDbService.LoadPlaylistAsync("pl_00");
        await Assert.That(firstPlaylist).IsNotNull();
        await Assert.That(firstPlaylist!.DisplayName.StartsWith("Playlist 00 ", StringComparison.Ordinal)).IsTrue();
        await Assert.That(firstPlaylist.Items.Count).IsEqualTo(2);
        await Assert.That(firstPlaylist.Items[0].Path).IsEqualTo(@"C:\Media\item_00_first.mp3");
        await Assert.That(firstPlaylist.Items[1].Path).IsEqualTo(@"C:\Media\item_00_second.mp3");
    }

    [Test]
    public async Task InitializeAsync_ReadOnlyCorruptBackup_UsesTimestampedFallbackAndPreservesBackup()
    {
        using var fixture = new TestDirectoryFixture();
        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        string corruptBackupPath = dbPath + ".corrupt";
        byte[] corruptBytes = "not a sqlite database"u8.ToArray();
        byte[] existingBackupBytes = "existing backup"u8.ToArray();

        await File.WriteAllBytesAsync(dbPath, corruptBytes);
        await File.WriteAllBytesAsync(corruptBackupPath, existingBackupBytes);
        File.SetAttributes(corruptBackupPath, FileAttributes.ReadOnly);

        try
        {
            var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
            {
                DbFolderPath = fixture.DirectoryPath,
            };
            await dbService.InitializeAsync();

            byte[] preservedBackupBytes = await File.ReadAllBytesAsync(corruptBackupPath);
            await Assert.That(preservedBackupBytes.SequenceEqual(existingBackupBytes)).IsTrue();

            string[] fallbackFiles = Directory.GetFiles(fixture.DirectoryPath, "screenbox.db.corrupt.*")
                .Where(path => !string.Equals(path, corruptBackupPath, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            await Assert.That(fallbackFiles).HasSingleItem();
            byte[] fallbackBytes = await File.ReadAllBytesAsync(fallbackFiles[0]);
            await Assert.That(fallbackBytes.SequenceEqual(corruptBytes)).IsTrue();

            await dbService.SavePlaylistAsync(CreateSamplePlaylist("pl_fallback", "After Fallback"));
            PlaylistRecordDto? loaded = await dbService.LoadPlaylistAsync("pl_fallback");
            await Assert.That(loaded).IsNotNull();
            await Assert.That(loaded!.Items.Count).IsEqualTo(2);
        }
        finally
        {
            if (File.Exists(corruptBackupPath))
            {
                File.SetAttributes(corruptBackupPath, FileAttributes.Normal);
            }
        }
    }

    [Test]
    public async Task InitializeAsync_QuarantineMoveFails_PreservesOriginalDatabaseAndAllowsRetry()
    {
        using var fixture = new TestDirectoryFixture();
        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        byte[] corruptBytes = "not a sqlite database"u8.ToArray();
        await File.WriteAllBytesAsync(dbPath, corruptBytes);

        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };

        using (new FileStream(dbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            await Assert.That(async () => await dbService.InitializeAsync()).Throws<IOException>();
            await Assert.That(File.Exists(dbPath)).IsTrue();
            byte[] remainingBytes = await File.ReadAllBytesAsync(dbPath);
            await Assert.That(remainingBytes.SequenceEqual(corruptBytes)).IsTrue();
        }

        await dbService.InitializeAsync();

        await Assert.That(File.Exists(dbPath + ".corrupt")).IsTrue();
        await dbService.SavePlaylistAsync(CreateSamplePlaylist("pl_retry", "Recovered On Retry"));
        PlaylistRecordDto? loaded = await dbService.LoadPlaylistAsync("pl_retry");
        await Assert.That(loaded).IsNotNull();
        await Assert.That(loaded!.DisplayName).IsEqualTo("Recovered On Retry");
    }

    [Test]
    public async Task InitializeAsync_WithMissingOrDriftedTables_RecoversAllTablesAndPreservesPlaylists()
    {
        using var driftFixture = new TestDirectoryFixture();
        var initialService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = driftFixture.DirectoryPath,
        };
        await initialService.InitializeAsync();
        await initialService.SavePlaylistAsync(new PlaylistRecordDto
        {
            Id = "durable_pl",
            DisplayName = "Durable Playlist",
            LastUpdated = DateTimeOffset.UtcNow,
            Items = [new RawMediaRecordDto { Path = @"C:\Music\keep.mp3", Title = "Keep" }]
        });

        string driftDbPath = Path.Combine(driftFixture.DirectoryPath, "screenbox.db");
        using (var conn = new SqliteConnection($"Data Source={driftDbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DROP TABLE playback_progress; DROP TABLE media_records; CREATE TABLE media_records (path TEXT PRIMARY KEY);";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();

        var recoveredService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = driftFixture.DirectoryPath,
        };
        await recoveredService.InitializeAsync();

        PlaylistRecordDto? preserved = await recoveredService.LoadPlaylistAsync("durable_pl");
        await Assert.That(preserved).IsNotNull();
        await Assert.That(preserved!.DisplayName).IsEqualTo("Durable Playlist");

        await recoveredService.SaveVideoCacheAsync(
            (string[])[@"C:\Videos"],
            (VideoCacheRecordDto[])[new VideoCacheRecordDto { Path = @"C:\Videos\recovered.mp4", Title = "Recovered" }]);
        RawCacheLoadResultDto cacheResult = await recoveredService.LoadLibraryCacheAsync(MediaPlaybackType.Video);
        await Assert.That(cacheResult.Records).HasSingleItem();
        await Assert.That(cacheResult.Records[0].Title).IsEqualTo("Recovered");

        await recoveredService.ReplacePlaybackProgressAsync((MediaPlaybackProgress[])[new MediaPlaybackProgress(@"C:\Videos\recovered.mp4", TimeSpan.FromSeconds(42))]);
        List<MediaPlaybackProgress> progress = await recoveredService.LoadPlaybackProgressAsync();
        await Assert.That(progress).HasSingleItem();
        await Assert.That(progress[0].Position).IsEqualTo(TimeSpan.FromSeconds(42));
    }

    [Test]
    public async Task NetworkSourceOperations_RoundtripOrderingAndNoPasswordColumn()
    {
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await dbService.InitializeAsync();

        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        using (var connection = OpenNonPooledConnection(dbPath))
        {
            using var pragmaCmd = connection.CreateCommand();
            pragmaCmd.CommandText = "PRAGMA table_info(network_sources);";
            using var reader = pragmaCmd.ExecuteReader();
            var columns = new List<string>();
            while (reader.Read())
            {
                columns.Add(reader.GetString(1));
            }

            await Assert.That(columns.Any(c => c.Contains("password", StringComparison.OrdinalIgnoreCase) || c.Contains("secret", StringComparison.OrdinalIgnoreCase))).IsFalse();
        }

        var unpinnedOlder = new NetworkSource("src_1", "Alpha NAS", NetworkProtocol.Smb, "nas1.local", "media", 445, "user1", false, DateTimeOffset.UtcNow.AddMinutes(-10));
        var pinnedSource = new NetworkSource("src_2", "Beta WebDAV", NetworkProtocol.WebDav, "dav.local", "files", 8080, null, true, DateTimeOffset.UtcNow.AddMinutes(-20));
        var unpinnedNewer = new NetworkSource("src_3", "Gamma HTTP", NetworkProtocol.Http, "192.168.1.25", "", null, null, false, DateTimeOffset.UtcNow);

        await dbService.UpsertNetworkSourceAsync(unpinnedOlder);
        await dbService.UpsertNetworkSourceAsync(pinnedSource);
        await dbService.UpsertNetworkSourceAsync(unpinnedNewer);

        List<NetworkSource> listed = await dbService.ListNetworkSourcesAsync();
        await Assert.That(listed.Count).IsEqualTo(3);
        await Assert.That(listed[0].Id).IsEqualTo("src_2");
        await Assert.That(listed[1].Id).IsEqualTo("src_3");
        await Assert.That(listed[2].Id).IsEqualTo("src_1");

        await dbService.SetNetworkSourcePinnedAsync("src_1", true);
        listed = await dbService.ListNetworkSourcesAsync();
        await Assert.That(listed[0].Id).IsEqualTo("src_1");
        await Assert.That(listed[0].IsPinned).IsTrue();

        await dbService.DeleteNetworkSourceAsync("src_2");
        listed = await dbService.ListNetworkSourcesAsync();
        await Assert.That(listed.Count).IsEqualTo(2);
        await Assert.That(listed.Any(s => s.Id == "src_2")).IsFalse();
    }

    [Test]
    public async Task InitializeAsync_UpgradeFromV1AndCacheDrift_PreservesPlaylistsAndNetworkSources()
    {
        using var fixture = new TestDirectoryFixture();
        var initialService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await initialService.InitializeAsync();
        await initialService.SavePlaylistAsync(CreateSamplePlaylist("pl_v1", "V1 Playlist"));
        SqliteConnection.ClearAllPools();

        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        using (var connection = OpenNonPooledConnection(dbPath))
        {
            ExecuteNonQuery(connection, "DROP TABLE network_sources;");
            ExecuteNonQuery(connection, "PRAGMA user_version = 1;");
        }

        var upgradedService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await upgradedService.InitializeAsync();

        using (var verifyConnection = OpenNonPooledConnection(dbPath))
        {
            await Assert.That(ReadUserVersion(verifyConnection)).IsEqualTo(2L);
        }

        PlaylistRecordDto? playlist = await upgradedService.LoadPlaylistAsync("pl_v1");
        await Assert.That(playlist).IsNotNull();
        await Assert.That(playlist!.DisplayName).IsEqualTo("V1 Playlist");

        await upgradedService.UpsertNetworkSourceAsync(
            new NetworkSource("nas_keep", "Living Room NAS", NetworkProtocol.Smb, "192.168.1.50", "movies", 445, "guest", true, DateTimeOffset.UtcNow));
        SqliteConnection.ClearAllPools();

        using (var connection = OpenNonPooledConnection(dbPath))
        {
            ExecuteNonQuery(connection, "DROP TABLE media_records;");
            ExecuteNonQuery(connection, "CREATE TABLE media_records (path TEXT PRIMARY KEY);");
        }

        var afterDriftService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await afterDriftService.InitializeAsync();

        List<NetworkSource> sources = await afterDriftService.ListNetworkSourcesAsync();
        await Assert.That(sources).HasSingleItem();
        await Assert.That(sources[0].Id).IsEqualTo("nas_keep");
        PlaylistRecordDto? keptPlaylist = await afterDriftService.LoadPlaylistAsync("pl_v1");
        await Assert.That(keptPlaylist).IsNotNull();
    }

    [Test]
    public async Task InitializeAsync_PartiallyCorruptDatabase_SalvagesNetworkSourcesSafely()
    {
        using var fixture = new TestDirectoryFixture();
        var initialDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await initialDbService.InitializeAsync();

        var expectedTimestamp = new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
        await initialDbService.UpsertNetworkSourceAsync(
            new NetworkSource("nas_pinned", "Living Room NAS", NetworkProtocol.Smb, "192.168.1.50", "movies", 445, "mediauser", true, expectedTimestamp));
        await initialDbService.UpsertNetworkSourceAsync(
            new NetworkSource("dav_unpinned", "Cloud WebDAV", NetworkProtocol.WebDav, "dav.local", "files", 8080, null, false, expectedTimestamp.AddMinutes(-5)));
        SqliteConnection.ClearAllPools();

        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        int pageSize;
        int mediaRecordsRootPage;
        using (var connection = OpenNonPooledConnection(dbPath))
        {
            ExecuteNonQuery(connection, "PRAGMA journal_mode=DELETE;");
            ExecuteNonQuery(connection, """
                INSERT INTO network_sources (id, name, protocol, host, share_or_path, port, username, is_pinned, last_accessed)
                VALUES ('bad_proto_port', 'Damaged Source', 999, 'nas2.local', 'share', 99999, 'user2', 0, -1);
                """);
            ExecuteNonQuery(connection, "DROP TABLE media_records;");
            ExecuteNonQuery(connection, "CREATE TABLE media_records (path TEXT PRIMARY KEY, payload TEXT);");

            using var insertCmd = connection.CreateCommand();
            insertCmd.CommandText = "INSERT INTO media_records (path, payload) VALUES (@path, @payload);";
            var pathParam = insertCmd.Parameters.Add("@path", SqliteType.Text);
            var payloadParam = insertCmd.Parameters.Add("@payload", SqliteType.Text);
            string payload = new('x', 1000);
            for (int i = 0; i < 30; i++)
            {
                pathParam.Value = $@"C:\Media\dummy_ns_{i}.mp4";
                payloadParam.Value = payload;
                insertCmd.ExecuteNonQuery();
            }

            pageSize = (int)ReadScalarInt64(connection, "PRAGMA page_size;");
            mediaRecordsRootPage = (int)ReadScalarInt64(connection, "SELECT rootpage FROM sqlite_master WHERE type='table' AND name='media_records';");
        }

        SqliteConnection.ClearAllPools();
        await CorruptDatabasePagesAsync(dbPath, pageSize, mediaRecordsRootPage - 1);

        var recoveredDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await recoveredDbService.InitializeAsync();

        await Assert.That(File.Exists(dbPath + ".corrupt")).IsTrue();

        using (var verifyConnection = OpenNonPooledConnection(dbPath))
        {
            using var pragmaCmd = verifyConnection.CreateCommand();
            pragmaCmd.CommandText = "PRAGMA table_info(network_sources);";
            using var reader = pragmaCmd.ExecuteReader();
            var columns = new List<string>();
            while (reader.Read())
            {
                columns.Add(reader.GetString(1));
            }

            await Assert.That(columns.Any(c => c.Contains("password", StringComparison.OrdinalIgnoreCase) || c.Contains("secret", StringComparison.OrdinalIgnoreCase))).IsFalse();
        }

        List<NetworkSource> salvaged = await recoveredDbService.ListNetworkSourcesAsync();
        await Assert.That(salvaged.Count).IsEqualTo(3);

        NetworkSource? nas = salvaged.FirstOrDefault(s => s.Id == "nas_pinned");
        await Assert.That(nas).IsNotNull();
        await Assert.That(nas!.IsPinned).IsTrue();
        await Assert.That(nas.Protocol).IsEqualTo(NetworkProtocol.Smb);
        await Assert.That(nas.Port).IsEqualTo(445);
        await Assert.That(nas.Username).IsEqualTo("mediauser");
        await Assert.That(nas.LastAccessedUtc.UtcTicks).IsEqualTo(expectedTimestamp.UtcTicks);

        NetworkSource? dav = salvaged.FirstOrDefault(s => s.Id == "dav_unpinned");
        await Assert.That(dav).IsNotNull();
        await Assert.That(dav!.Protocol).IsEqualTo(NetworkProtocol.WebDav);
        await Assert.That(dav.Port).IsEqualTo(8080);

        NetworkSource? normalized = salvaged.FirstOrDefault(s => s.Id == "bad_proto_port");
        await Assert.That(normalized).IsNotNull();
        await Assert.That(normalized!.Protocol).IsEqualTo(NetworkProtocol.Smb);
        await Assert.That(normalized.Port).IsNull();
    }

    [Test]
    public async Task InitializeAsync_CorruptNetworkSourcesLeafPageWithoutSchemaDrift_RecoversAndSalvagesRows()
    {
        using var fixture = new TestDirectoryFixture();
        var initialDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await initialDbService.InitializeAsync();

        var baseTime = new DateTimeOffset(2026, 4, 1, 8, 0, 0, TimeSpan.Zero);
        for (int i = 0; i < 60; i++)
        {
            await initialDbService.UpsertNetworkSourceAsync(new NetworkSource(
                $"ns_{i:D2}",
                $"Network Source {i:D2} " + new string('N', 400),
                NetworkProtocol.Smb,
                $"nas{i:D2}.local",
                $"share_{i:D2}",
                445,
                $"user_{i:D2}",
                i == 0,
                baseTime.AddMinutes(-i)));
        }

        SqliteConnection.ClearAllPools();

        string dbPath = Path.Combine(fixture.DirectoryPath, "screenbox.db");
        int pageSize;
        int networkSourcesRootPage;
        using (var connection = OpenNonPooledConnection(dbPath))
        {
            ExecuteNonQuery(connection, "PRAGMA journal_mode=DELETE;");
            pageSize = (int)ReadScalarInt64(connection, "PRAGMA page_size;");
            networkSourcesRootPage = (int)ReadScalarInt64(connection, "SELECT rootpage FROM sqlite_master WHERE type='table' AND name='network_sources';");
        }

        SqliteConnection.ClearAllPools();

        byte[] dbBytes = await File.ReadAllBytesAsync(dbPath);
        int ns00PageIndex = FindPageIndexContaining(dbBytes, pageSize, "Network Source 00 ");
        int ns59PageIndex = FindPageIndexContaining(dbBytes, pageSize, "Network Source 59 ");
        await Assert.That(ns00PageIndex).IsGreaterThan(0);
        await Assert.That(ns59PageIndex).IsGreaterThan(0);
        await Assert.That(ns59PageIndex).IsNotEqualTo(networkSourcesRootPage - 1);
        await Assert.That(ns59PageIndex).IsNotEqualTo(ns00PageIndex);

        await CorruptDatabasePagesAsync(dbPath, pageSize, ns59PageIndex);

        var recoveredDbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath,
        };
        await recoveredDbService.InitializeAsync();

        await Assert.That(File.Exists(dbPath + ".corrupt")).IsTrue();

        List<NetworkSource> salvaged = await recoveredDbService.ListNetworkSourcesAsync();
        await Assert.That(salvaged.Count).IsGreaterThan(0);
        await Assert.That(salvaged.Any(s => s.Id == "ns_00")).IsTrue();
    }

    private static SqliteConnection OpenNonPooledConnection(string dbPath)
    {
        string connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Pooling = false,
        }.ToString();

        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    private static void ExecuteNonQuery(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static long ReadUserVersion(SqliteConnection connection)
    {
        return ReadScalarInt64(connection, "PRAGMA user_version;");
    }

    private static long ReadScalarInt64(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        return (long)(cmd.ExecuteScalar() ?? 0L);
    }

    private static int FindPageIndexContaining(byte[] dbBytes, int pageSize, string marker)
    {
        byte[] markerBytes = Encoding.UTF8.GetBytes(marker);
        int offset = dbBytes.AsSpan().IndexOf(markerBytes);
        return offset >= 0 ? offset / pageSize : -1;
    }

    private static async Task CorruptDatabasePagesAsync(string dbPath, int pageSize, params int[] zeroBasedPageIndices)
    {
        byte[] dbBytes = await File.ReadAllBytesAsync(dbPath);
        foreach (int pageIndex in zeroBasedPageIndices)
        {
            int offset = pageIndex * pageSize;
            Array.Fill(dbBytes, (byte)0xFF, offset, pageSize);
        }

        await File.WriteAllBytesAsync(dbPath, dbBytes);
    }

    private static PlaylistRecordDto CreateSamplePlaylist(string id, string displayName)
    {
        return new PlaylistRecordDto
        {
            Id = id,
            DisplayName = displayName,
            LastUpdated = DateTimeOffset.UtcNow,
            Items =
            [
                new RawMediaRecordDto { Path = @"C:\Media\track1.mp3", Title = "Track 1" },
                new RawMediaRecordDto { Path = @"C:\Media\track2.mp3", Title = "Track 2" },
            ],
        };
    }
}
