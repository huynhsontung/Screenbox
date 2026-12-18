using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Models;
using Screenbox.Core.Models.Serialization;

namespace Screenbox.Core.Services;

public sealed partial class DatabaseService
{
    private const int CurrentDurableSchemaVersion = 1;
    private const int SqliteCorruptErrorCode = 11;
    private const int SqliteNotADbErrorCode = 26;
    private const string CorruptBackupSuffix = ".corrupt";

    private async Task EnsureInitializedAsync()
    {
        Task initializationTask;

        lock (_initLock)
        {
            _initializationTask ??= InitializeCoreAsync();
            initializationTask = _initializationTask;
        }

        try
        {
            await initializationTask;
        }
        catch
        {
            lock (_initLock)
            {
                if (ReferenceEquals(_initializationTask, initializationTask))
                {
                    _initializationTask = null;
                }
            }

            throw;
        }
    }

    private async Task InitializeCoreAsync()
    {
        string dbPath = Path.Combine(DbFolderPath, DbFileName);
        string connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 5,
        }.ToString();

        try
        {
            await EnsureSchemaAsync(connectionString);
        }
        catch (SqliteException ex) when (IsDatabaseCorrupt(ex))
        {
            _logger.LogError(ex, "Database corruption detected (SQLite error {ErrorCode}). Attempting playlist salvage and database recovery.", ex.SqliteErrorCode);
            await RecoverCorruptDatabaseAsync(dbPath, connectionString);
        }

        _connectionString = connectionString;
    }

    private async Task EnsureSchemaAsync(string connectionString)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        ExecuteNonQuery(connection, "PRAGMA journal_mode=WAL;");
        ExecuteNonQuery(connection, "PRAGMA foreign_keys=OFF;");

        bool migrationComplete;
        using var transaction = connection.BeginTransaction();
        EnsureReplaceableTable(connection, "library_folders", CreateLibraryFoldersSql, "id", "path", "media_type");
        EnsureReplaceableTable(connection, "media_records", CreateMediaRecordsSql,
            "path", "title", "media_type", "date_added", "duration_ticks", "year",
            "artist", "album", "album_artist", "composers", "genre", "track_number", "bitrate",
            "subtitle", "producers", "writers", "width", "height", "video_bitrate");
        EnsureReplaceableTable(connection, "playback_progress", CreatePlaybackProgressSql, "location", "position_ticks");
        EnsureReplaceableTable(connection, "folder_scrape_cache", CreateFolderScrapeCacheSql,
            "path", "provider", "provider_id", "synopsis", "year", "scraped_poster", "last_scraped");
        EnsureReplaceableTable(connection, "recent_entries", CreateRecentEntriesSql,
            "id", "kind", "source_id", "title", "subtitle", "token", "last_played");
        EnsureDurableSchema(connection);
        EnsureDurableTable(connection, FolderMetadataTableName, FolderMetadataColumns);
        EnsureDurableTable(connection, WatchStateTableName, WatchStateColumns);
        EnsureDurableTable(connection, FolderCategoriesTableName, FolderCategoriesColumns);
        EnsureDurableTable(connection, FolderCategoryMembersTableName, FolderCategoryMembersColumns);
        EnsureDurableTable(connection, MusicFolderCategoriesTableName, FolderCategoriesColumns);
        EnsureDurableTable(connection, MusicFolderCategoryMembersTableName, FolderCategoryMembersColumns);
        EnsureDurableTable(connection, ShowTrackDefaultsTableName, ShowTrackDefaultsColumns);
        migrationComplete = await TryImportLegacyPlaylistsAsync(connection);
        transaction.Commit();
        ExecuteNonQuery(connection, "PRAGMA foreign_keys=ON;");

        if (migrationComplete)
        {
            TryDeleteLegacyMigrationArtifacts();
        }
    }

    /// <summary>
    /// Recovery for a database file SQLite reports as corrupt. The damaged file is kept beside the new one with a
    /// <c>.corrupt</c> suffix, not deleted. Playlists are salvaged into the new file; the other durable tables
    /// (folder titles and posters, watch state, categories and track defaults) start empty and survive only in the
    /// kept file.
    /// </summary>
    private async Task RecoverCorruptDatabaseAsync(string dbPath, string connectionString)
    {
        List<PlaylistRecordDto> salvagedPlaylists = TrySalvagePlaylists(dbPath);
        QuarantineCorruptDatabase(dbPath);

        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        ExecuteNonQuery(connection, "PRAGMA journal_mode=WAL;");
        ExecuteNonQuery(connection, "PRAGMA foreign_keys=OFF;");

        bool migrationComplete;
        using var transaction = connection.BeginTransaction();
        ExecuteNonQuery(connection, CreateLibraryFoldersSql);
        ExecuteNonQuery(connection, CreateMediaRecordsSql);
        ExecuteNonQuery(connection, CreatePlaybackProgressSql);
        ExecuteNonQuery(connection, CreateFolderScrapeCacheSql);
        ExecuteNonQuery(connection, CreateRecentEntriesSql);
        ExecuteNonQuery(connection, CreatePlaylistsSql);
        ExecuteNonQuery(connection, CreatePlaylistItemsSql);
        ExecuteNonQuery(connection, BuildCreateTableSql(FolderMetadataTableName, FolderMetadataColumns));
        ExecuteNonQuery(connection, CreateWatchStateSql);
        ExecuteNonQuery(connection, BuildCreateTableSql(FolderCategoriesTableName, FolderCategoriesColumns));
        ExecuteNonQuery(connection, BuildCreateTableSql(FolderCategoryMembersTableName, FolderCategoryMembersColumns));
        ExecuteNonQuery(connection, BuildCreateTableSql(MusicFolderCategoriesTableName, FolderCategoriesColumns));
        ExecuteNonQuery(connection, BuildCreateTableSql(MusicFolderCategoryMembersTableName, FolderCategoryMembersColumns));
        ExecuteNonQuery(connection, BuildCreateTableSql(ShowTrackDefaultsTableName, ShowTrackDefaultsColumns));
        ExecuteNonQuery(connection, $"PRAGMA user_version = {CurrentDurableSchemaVersion};");

        if (salvagedPlaylists.Count > 0)
        {
            RestorePlaylists(connection, salvagedPlaylists);
            _logger.LogInformation("Restored {PlaylistCount} salvaged playlists after database recovery.", salvagedPlaylists.Count);
            migrationComplete = false;
        }
        else
        {
            migrationComplete = await TryImportLegacyPlaylistsAsync(connection);
        }

        transaction.Commit();
        ExecuteNonQuery(connection, "PRAGMA foreign_keys=ON;");

        if (migrationComplete)
        {
            TryDeleteLegacyMigrationArtifacts();
        }
    }

    private static bool IsDatabaseCorrupt(SqliteException ex)
    {
        return ex.SqliteErrorCode is SqliteCorruptErrorCode or SqliteNotADbErrorCode;
    }

    private static void EnsureReplaceableTable(SqliteConnection connection, string tableName, string createSql, params string[] expectedColumns)
    {
        HashSet<string> actualColumns = ReadTableColumns(connection, tableName);
        if (actualColumns.Count is 0)
        {
            ExecuteNonQuery(connection, createSql);
            return;
        }

        if (HasSchemaDrift(actualColumns, expectedColumns))
        {
            ExecuteNonQuery(connection, $"DROP TABLE IF EXISTS {tableName};");
            ExecuteNonQuery(connection, createSql);
        }
    }

    private void EnsureDurableSchema(SqliteConnection connection)
    {
        ExecuteNonQuery(connection, CreatePlaylistsSql);
        ExecuteNonQuery(connection, CreatePlaylistItemsSql);

        int currentVersion = ReadUserVersion(connection);
        if (currentVersion < CurrentDurableSchemaVersion)
        {
            // Future durable schema migrations for playlists/playlist_items must run sequentially
            // here using ALTER TABLE or SQLite's temp-table copy-and-rename pattern (never DROP TABLE).
            ExecuteNonQuery(connection, $"PRAGMA user_version = {CurrentDurableSchemaVersion};");
        }
        else if (currentVersion > CurrentDurableSchemaVersion)
        {
            _logger.LogWarning(
                "Database schema version {ActualVersion} is newer than supported version {SupportedVersion}. Leaving durable tables untouched.",
                currentVersion,
                CurrentDurableSchemaVersion);
        }
    }

    private static int ReadUserVersion(SqliteConnection connection)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        object? result = cmd.ExecuteScalar();
        return result is long version ? (int)version : 0;
    }

    private List<PlaylistRecordDto> TrySalvagePlaylists(string dbPath)
    {
        var playlists = new List<PlaylistRecordDto>();
        if (!File.Exists(dbPath))
        {
            return playlists;
        }

        string salvageConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();

        try
        {
            using var connection = new SqliteConnection(salvageConnectionString);
            connection.Open();

            var playlistsById = new Dictionary<string, PlaylistRecordDto>(StringComparer.Ordinal);
            try
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "SELECT id, display_name, last_updated FROM playlists;";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    try
                    {
                        if (reader.IsDBNull(0))
                        {
                            continue;
                        }

                        string id = reader.GetString(0);
                        if (string.IsNullOrWhiteSpace(id) || playlistsById.ContainsKey(id))
                        {
                            continue;
                        }

                        string? rawDisplayName = TryReadString(reader, 1);
                        string displayName = string.IsNullOrWhiteSpace(rawDisplayName) ? id : rawDisplayName;

                        var playlist = new PlaylistRecordDto
                        {
                            Id = id,
                            DisplayName = displayName,
                            LastUpdated = TryReadUtcTimestamp(reader, 2),
                        };
                        playlists.Add(playlist);
                        playlistsById[id] = playlist;
                    }
                    catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException or ArgumentOutOfRangeException)
                    {
                        _logger.LogWarning(ex, "Skipped damaged playlist row during salvage.");
                    }
                }
            }
            catch (Exception ex) when (ex is SqliteException or IOException)
            {
                _logger.LogWarning(ex, "Failed to read all playlist rows from corrupt database.");
            }

            if (playlistsById.Count == 0)
            {
                return playlists;
            }

            var itemsByPlaylistId = new Dictionary<string, List<(string Path, long SortOrder, long RowId)>>(StringComparer.Ordinal);
            try
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "SELECT playlist_id, path, sort_order, id FROM playlist_items;";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    try
                    {
                        if (reader.IsDBNull(0) || reader.IsDBNull(1))
                        {
                            continue;
                        }

                        string playlistId = reader.GetString(0);
                        string path = reader.GetString(1);
                        if (string.IsNullOrWhiteSpace(playlistId) || string.IsNullOrWhiteSpace(path) || !playlistsById.ContainsKey(playlistId))
                        {
                            continue;
                        }

                        long sortOrder = TryReadInt64OrDefault(reader, 2, long.MaxValue);
                        long rowId = TryReadInt64OrDefault(reader, 3, long.MaxValue);

                        if (!itemsByPlaylistId.TryGetValue(playlistId, out List<(string Path, long SortOrder, long RowId)>? items))
                        {
                            items = [];
                            itemsByPlaylistId[playlistId] = items;
                        }

                        items.Add((path, sortOrder, rowId));
                    }
                    catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
                    {
                        _logger.LogWarning(ex, "Skipped damaged playlist item row during salvage.");
                    }
                }
            }
            catch (Exception ex) when (ex is SqliteException or IOException)
            {
                _logger.LogWarning(ex, "Failed to read all playlist item rows from corrupt database.");
            }

            foreach ((string playlistId, List<(string Path, long SortOrder, long RowId)> items) in itemsByPlaylistId)
            {
                items.Sort(static (a, b) =>
                {
                    int sortComparison = a.SortOrder.CompareTo(b.SortOrder);
                    return sortComparison != 0 ? sortComparison : a.RowId.CompareTo(b.RowId);
                });

                PlaylistRecordDto playlist = playlistsById[playlistId];
                foreach ((string path, _, _) in items)
                {
                    playlist.Items.Add(new RawMediaRecordDto { Path = path });
                }
            }
        }
        catch (Exception ex) when (ex is SqliteException or IOException)
        {
            _logger.LogWarning(ex, "Failed to open corrupt database for playlist salvage.");
        }

        return playlists;
    }

    private static string? TryReadString(SqliteDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return null;
        }

        try
        {
            return reader.GetString(ordinal);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException)
        {
            return null;
        }
    }

    private static DateTimeOffset TryReadUtcTimestamp(SqliteDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return DateTimeOffset.UtcNow;
        }

        try
        {
            long ticks = reader.GetInt64(ordinal);
            if (ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks)
            {
                return DateTimeOffset.UtcNow;
            }

            return new DateTimeOffset(ticks, TimeSpan.Zero);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            return DateTimeOffset.UtcNow;
        }
    }

    private static long TryReadInt64OrDefault(SqliteDataReader reader, int ordinal, long defaultValue)
    {
        if (reader.IsDBNull(ordinal))
        {
            return defaultValue;
        }

        try
        {
            return reader.GetInt64(ordinal);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            return defaultValue;
        }
    }

    private static void RestorePlaylists(SqliteConnection connection, IReadOnlyList<PlaylistRecordDto> playlists)
    {
        using var upsertPlaylistCommand = connection.CreateCommand();
        upsertPlaylistCommand.CommandText = """
            INSERT OR REPLACE INTO playlists (id, display_name, last_updated)
            VALUES (@id, @name, @updated);
            """;
        var playlistIdParameter = upsertPlaylistCommand.Parameters.Add("@id", SqliteType.Text);
        var playlistNameParameter = upsertPlaylistCommand.Parameters.Add("@name", SqliteType.Text);
        var playlistUpdatedParameter = upsertPlaylistCommand.Parameters.Add("@updated", SqliteType.Integer);

        using var insertItemCommand = connection.CreateCommand();
        insertItemCommand.CommandText = """
            INSERT INTO playlist_items (playlist_id, path, sort_order)
            VALUES (@pid, @path, @order);
            """;
        var itemPlaylistIdParameter = insertItemCommand.Parameters.Add("@pid", SqliteType.Text);
        var itemPathParameter = insertItemCommand.Parameters.Add("@path", SqliteType.Text);
        var itemOrderParameter = insertItemCommand.Parameters.Add("@order", SqliteType.Integer);

        foreach (PlaylistRecordDto playlist in playlists)
        {
            playlistIdParameter.Value = playlist.Id;
            playlistNameParameter.Value = playlist.DisplayName;
            playlistUpdatedParameter.Value = playlist.LastUpdated.UtcTicks;
            upsertPlaylistCommand.ExecuteNonQuery();

            for (int i = 0; i < playlist.Items.Count; i++)
            {
                itemPlaylistIdParameter.Value = playlist.Id;
                itemPathParameter.Value = playlist.Items[i].Path;
                itemOrderParameter.Value = i;
                insertItemCommand.ExecuteNonQuery();
            }
        }
    }

    // `folder_metadata`, `watch_state`, `folder_categories`, `folder_category_members` and their music twins hold durable,
    // user-authored data: custom folder titles, manual posters, watch history and folder categories that
    // nothing else in the app can reconstruct. They are therefore NEVER dropped on column drift. Missing
    // columns are added with ALTER TABLE, and a shape that cannot be reached additively is rebuilt by
    // copying the existing rows into the new table. Registering one with EnsureReplaceableTable, which
    // drops a table on drift, would wipe that data the first time a column is added.
    private static void EnsureDurableTable(SqliteConnection connection, string tableName, (string Name, string Definition)[] columns)
    {
        HashSet<string> actualColumns = ReadTableColumns(connection, tableName);
        if (actualColumns.Count is 0)
        {
            ExecuteNonQuery(connection, BuildCreateTableSql(tableName, columns));
            return;
        }

        string[] expectedColumns = columns.Select(column => column.Name).ToArray();
        if (!HasSchemaDrift(actualColumns, expectedColumns))
        {
            return;
        }

        // Columns the stored database has never heard of can simply be appended in place, which
        // leaves every existing row untouched. SQLite cannot ADD COLUMN for a PRIMARY KEY or UNIQUE
        // column, and it cannot remove a column this way, so those cases fall through to the rebuild.
        var expectedNames = new HashSet<string>(expectedColumns, StringComparer.OrdinalIgnoreCase);
        bool hasUnknownColumns = actualColumns.Any(column => !expectedNames.Contains(column));
        (string Name, string Definition)[] missingColumns =
            columns.Where(column => !actualColumns.Contains(column.Name)).ToArray();

        if (!hasUnknownColumns && missingColumns.All(column => CanAddColumnInPlace(column.Definition)))
        {
            foreach ((string name, string definition) in missingColumns)
            {
                ExecuteNonQuery(connection, $"ALTER TABLE {tableName} ADD COLUMN {name} {definition};");
            }

            return;
        }

        RebuildDurableTable(connection, tableName, columns, actualColumns);
    }

    /// <summary>
    /// Copies every stored row into a table with the current shape, for drift that
    /// <c>ALTER TABLE ... ADD COLUMN</c> cannot express (a removed or retyped column). Columns that
    /// exist in both shapes carry their values across; anything else falls back to its default.
    /// </summary>
    private static void RebuildDurableTable(SqliteConnection connection, string tableName,
        (string Name, string Definition)[] columns, HashSet<string> actualColumns)
    {
        string stagingTableName = tableName + "_migrating";
        ExecuteNonQuery(connection, $"DROP TABLE IF EXISTS {stagingTableName};");
        ExecuteNonQuery(connection, BuildCreateTableSql(stagingTableName, columns));

        string[] sharedColumns = columns
            .Where(column => actualColumns.Contains(column.Name))
            .Select(column => column.Name)
            .ToArray();

        if (sharedColumns.Length > 0)
        {
            string columnList = string.Join(", ", sharedColumns);
            ExecuteNonQuery(connection,
                $"INSERT OR REPLACE INTO {stagingTableName} ({columnList}) SELECT {columnList} FROM {tableName};");
        }

        ExecuteNonQuery(connection, $"DROP TABLE {tableName};");
        ExecuteNonQuery(connection, $"ALTER TABLE {stagingTableName} RENAME TO {tableName};");
    }

    /// <summary>
    /// True when SQLite accepts the column definition in an <c>ALTER TABLE ... ADD COLUMN</c>
    /// statement. Key and unique constraints, and NOT NULL without a default, must be rebuilt.
    /// </summary>
    private static bool CanAddColumnInPlace(string definition)
    {
        if (definition.Contains("PRIMARY KEY", StringComparison.OrdinalIgnoreCase)) return false;
        if (definition.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase)) return false;
        return !definition.Contains("NOT NULL", StringComparison.OrdinalIgnoreCase)
               || definition.Contains("DEFAULT", StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildCreateTableSql(string tableName, (string Name, string Definition)[] columns)
    {
        string body = string.Join(",\n    ", columns.Select(column => $"{column.Name} {column.Definition}"));
        return $"CREATE TABLE IF NOT EXISTS {tableName} (\n    {body}\n);";
    }

    private async Task<bool> TryImportLegacyPlaylistsAsync(SqliteConnection connection)
    {
        // Legacy playlists are stored in a folder named "Playlists" within the local app data folder, same as DB folder path.
        if (TableHasRows(connection, "playlists"))
        {
            return true;
        }

        string playlistsDirPath = Path.Combine(DbFolderPath, LegacyPlaylistsFolderName);
        string[] jsonPlaylistFiles;
        try
        {
            if (!Directory.Exists(playlistsDirPath))
            {
                return true;
            }

            jsonPlaylistFiles = Directory.GetFiles(playlistsDirPath, "*.json");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Failed to enumerate legacy playlist files.");
            return false;
        }

        if (jsonPlaylistFiles.Length is 0)
        {
            return true;
        }

        using var upsertPlaylistCommand = connection.CreateCommand();
        upsertPlaylistCommand.CommandText = """
            INSERT OR REPLACE INTO playlists (id, display_name, last_updated)
            VALUES (@id, @name, @updated);
            """;
        var playlistIdParameter = upsertPlaylistCommand.Parameters.Add("@id", SqliteType.Text);
        var playlistNameParameter = upsertPlaylistCommand.Parameters.Add("@name", SqliteType.Text);
        var playlistUpdatedParameter = upsertPlaylistCommand.Parameters.Add("@updated", SqliteType.Integer);

        using var clearItemsCommand = connection.CreateCommand();
        clearItemsCommand.CommandText = "DELETE FROM playlist_items WHERE playlist_id = @id;";
        var clearItemsPlaylistIdParameter = clearItemsCommand.Parameters.Add("@id", SqliteType.Text);

        using var insertItemCommand = connection.CreateCommand();
        insertItemCommand.CommandText = """
            INSERT INTO playlist_items (playlist_id, path, sort_order)
            VALUES (@pid, @path, @order);
            """;
        var itemPlaylistIdParameter = insertItemCommand.Parameters.Add("@pid", SqliteType.Text);
        var itemPathParameter = insertItemCommand.Parameters.Add("@path", SqliteType.Text);
        var itemOrderParameter = insertItemCommand.Parameters.Add("@order", SqliteType.Integer);

        bool hasImportFailure = false;
        foreach (string filePath in jsonPlaylistFiles)
        {
            PlaylistRecordDto? playlist = null;
            try
            {
                string json = await File.ReadAllTextAsync(filePath);
                playlist = JsonSerializer.Deserialize(json, CoreJsonContext.Default.PlaylistRecordDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to read legacy playlist file of type '{FileType}'.", Path.GetExtension(filePath));
                hasImportFailure = true;
                continue;
            }

            if (playlist is null || string.IsNullOrWhiteSpace(playlist.Id))
            {
                hasImportFailure = true;
                continue;
            }

            playlistIdParameter.Value = playlist.Id;
            playlistNameParameter.Value = string.IsNullOrWhiteSpace(playlist.DisplayName) ? playlist.Id : playlist.DisplayName;
            playlistUpdatedParameter.Value = playlist.LastUpdated == default
                ? DateTimeOffset.UtcNow.UtcTicks
                : playlist.LastUpdated.UtcTicks;
            upsertPlaylistCommand.ExecuteNonQuery();

            clearItemsPlaylistIdParameter.Value = playlist.Id;
            clearItemsCommand.ExecuteNonQuery();

            for (int i = 0; i < playlist.Items.Count; i++)
            {
                RawMediaRecordDto item = playlist.Items[i];
                if (string.IsNullOrWhiteSpace(item.Path))
                {
                    continue;
                }

                itemPlaylistIdParameter.Value = playlist.Id;
                itemPathParameter.Value = item.Path;
                itemOrderParameter.Value = i;
                insertItemCommand.ExecuteNonQuery();
            }
        }

        return !hasImportFailure;
    }

    private static bool TableHasRows(SqliteConnection connection, string tableName)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = $"SELECT EXISTS(SELECT 1 FROM {tableName} LIMIT 1);";
        return cmd.ExecuteScalar() is long value && value == 1;
    }

    private void TryDeleteLegacyMigrationArtifacts()
    {
        // Legacy files are stored within the local app data folder, same as DB folder path.
        foreach (string fileName in LegacyLocalFileNames)
        {
            try
            {
                string filePath = Path.Combine(DbFolderPath, fileName);
                if (File.Exists(filePath)) File.Delete(filePath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete legacy artifact '{FileName}'.", fileName);
            }
        }

        try
        {
            string legacyPlaylistsFolder = Path.Combine(DbFolderPath, LegacyPlaylistsFolderName);
            if (Directory.Exists(legacyPlaylistsFolder)) Directory.Delete(legacyPlaylistsFolder, recursive: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete legacy folder '{FolderName}'.", LegacyPlaylistsFolderName);
        }
    }

    private static HashSet<string> ReadTableColumns(SqliteConnection connection, string tableName)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({tableName});";
        using var reader = cmd.ExecuteReader();

        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
        {
            columns.Add(reader.GetString(1));
        }

        return columns;
    }

    private static bool HasSchemaDrift(HashSet<string> actualColumns, params string[] expectedColumns)
    {
        return !actualColumns.SetEquals(expectedColumns);
    }

    private static void ExecuteNonQuery(SqliteConnection connection, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static void ExecuteNonQuery(SqliteConnection connection, string sql, params SqlParameterDto[] parameters)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        foreach (SqlParameterDto parameter in parameters)
        {
            cmd.Parameters.AddWithValue(parameter.Name, parameter.Value);
        }

        cmd.ExecuteNonQuery();
    }

    private void QuarantineCorruptDatabase(string dbPath)
    {
        SqliteConnection.ClearAllPools();

        if (File.Exists(dbPath))
        {
            string corruptBackupPath = dbPath + CorruptBackupSuffix;
            try
            {
                File.Move(dbPath, corruptBackupPath, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Failed to overwrite corrupt database backup of type '{FileType}'. Trying timestamped backup.", Path.GetExtension(corruptBackupPath));
                string fallbackBackupPath = $"{corruptBackupPath}.{DateTimeOffset.UtcNow.UtcTicks}";
                File.Move(dbPath, fallbackBackupPath, overwrite: false);
            }
        }

        foreach (string sidecarPath in new[] { dbPath + "-wal", dbPath + "-shm" })
        {
            try
            {
                if (File.Exists(sidecarPath))
                {
                    File.Delete(sidecarPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Failed to delete database file of type '{FileType}'.", Path.GetExtension(sidecarPath));
            }
        }
    }

    private const string CreateLibraryFoldersSql = """
        CREATE TABLE IF NOT EXISTS library_folders (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            path       TEXT    UNIQUE NOT NULL,
            media_type INTEGER        NOT NULL
        );
        """;

    private const string CreateMediaRecordsSql = """
        CREATE TABLE IF NOT EXISTS media_records (
            path          TEXT PRIMARY KEY,
            title         TEXT,
            media_type    INTEGER,
            date_added    INTEGER,
            duration_ticks INTEGER,
            year          INTEGER,
            artist        TEXT,
            album         TEXT,
            album_artist  TEXT,
            composers     TEXT,
            genre         TEXT,
            track_number  INTEGER,
            bitrate       INTEGER,
            subtitle      TEXT,
            producers     TEXT,
            writers       TEXT,
            width         INTEGER,
            height        INTEGER,
            video_bitrate INTEGER
        );
        """;

    private const string CreatePlaybackProgressSql = """
        CREATE TABLE IF NOT EXISTS playback_progress (
            location      TEXT    PRIMARY KEY,
            position_ticks INTEGER NOT NULL
        );
        """;

    private const string CreateFolderScrapeCacheSql = """
        CREATE TABLE IF NOT EXISTS folder_scrape_cache (
            -- Windows paths are not case-sensitive, but SQLite's default BINARY collation is, so
            -- lookups need an explicit case-insensitive collation. COLLATE NOCASE only folds ASCII
            -- casing, which is the right trade-off for filesystem paths (and keeps the stored path
            -- in its original casing, unlike upper-invariant normalization in C#).
            path           TEXT    PRIMARY KEY COLLATE NOCASE,
            provider       TEXT,
            provider_id    TEXT,
            synopsis       TEXT,
            year           INTEGER,
            scraped_poster TEXT,
            last_scraped   INTEGER
        );
        """;

    private const string CreateRecentEntriesSql = """
        CREATE TABLE IF NOT EXISTS recent_entries (
            id          TEXT    PRIMARY KEY,
            kind        INTEGER NOT NULL,
            source_id   TEXT    NOT NULL,
            title       TEXT    NOT NULL,
            subtitle    TEXT,
            token       TEXT,
            last_played INTEGER NOT NULL
        );
        """;

    private const string CreatePlaylistsSql = """
        CREATE TABLE IF NOT EXISTS playlists (
            id           TEXT PRIMARY KEY,
            display_name TEXT    NOT NULL,
            last_updated INTEGER NOT NULL
        );
        """;

    private const string CreatePlaylistItemsSql = """
        CREATE TABLE IF NOT EXISTS playlist_items (
            id          INTEGER PRIMARY KEY AUTOINCREMENT,
            playlist_id TEXT    NOT NULL REFERENCES playlists(id) ON DELETE CASCADE,
            path        TEXT    NOT NULL,
            sort_order  INTEGER NOT NULL
        );
        """;

    private const string FolderMetadataTableName = "folder_metadata";

    /// <summary>
    /// The single source of truth for the <c>folder_metadata</c> shape. The same definitions build
    /// the CREATE TABLE statement for a new database and the ALTER TABLE statement that adds a
    /// column to an existing one, so a column added here migrates without dropping any user data.
    /// </summary>
    private static readonly (string Name, string Definition)[] FolderMetadataColumns =
    [
        ("path", "TEXT PRIMARY KEY"),
        ("custom_title", "TEXT"),
        ("poster_file", "TEXT"),
        ("poster_source", "INTEGER NOT NULL DEFAULT 0"),
        ("provider_pin", "TEXT"),
        ("sort_order", "INTEGER"),
        ("poster_url", "TEXT")
    ];

    private const string WatchStateTableName = "watch_state";

    private const string CreateWatchStateSql = """
        CREATE TABLE IF NOT EXISTS watch_state (
            location            TEXT PRIMARY KEY,
            completed           INTEGER NOT NULL DEFAULT 0,
            last_played         INTEGER,
            duration_ticks      INTEGER,
            last_position_ticks INTEGER NOT NULL DEFAULT 0,
            original_location   TEXT
        );
        """;

    /// <summary>
    /// The single source of truth for the <c>watch_state</c> shape. The same definitions build
    /// the CREATE TABLE statement for a new database and the ALTER TABLE statement that adds a
    /// column to an existing one, so a column added here migrates without dropping watch history.
    /// </summary>
    private static readonly (string Name, string Definition)[] WatchStateColumns =
    [
        ("location", "TEXT PRIMARY KEY"),
        ("completed", "INTEGER NOT NULL DEFAULT 0"),
        ("last_played", "INTEGER"),
        ("duration_ticks", "INTEGER"),
        ("last_position_ticks", "INTEGER NOT NULL DEFAULT 0"),
        ("original_location", "TEXT")
    ];

    private const string FolderCategoriesTableName = "folder_categories";

    /// <summary>The single source of truth for the <c>folder_categories</c> shape: the owner's video categories, and the music ones in <c>music_folder_categories</c>.</summary>
    private static readonly (string Name, string Definition)[] FolderCategoriesColumns =
    [
        ("id", "TEXT PRIMARY KEY NOT NULL"),
        ("name", "TEXT NOT NULL DEFAULT ''"),
        ("position", "INTEGER NOT NULL DEFAULT 0"),
        ("is_collapsed", "INTEGER NOT NULL DEFAULT 0")
    ];

    private const string FolderCategoryMembersTableName = "folder_category_members";

    /// <summary>
    /// The single source of truth for the <c>folder_category_members</c> shape: which category each folder is in.
    /// Its own table, kept apart from the <c>folder_metadata</c> rows that <see cref="SetFolderPosterAsync"/> and the other folder writers own.
    /// </summary>
    private static readonly (string Name, string Definition)[] FolderCategoryMembersColumns =
    [
        ("folder_path", "TEXT PRIMARY KEY NOT NULL"),
        ("category_id", "TEXT NOT NULL DEFAULT ''")
    ];

    /// <summary>The Music library's own categories, the same shape as <c>folder_categories</c>.</summary>
    private const string MusicFolderCategoriesTableName = "music_folder_categories";

    /// <summary>Which music category each music folder is in, the same shape as <c>folder_category_members</c>.</summary>
    private const string MusicFolderCategoryMembersTableName = "music_folder_category_members";

    private const string ShowTrackDefaultsTableName = "show_track_defaults";

    /// <summary>
    /// The single source of truth for the <c>show_track_defaults</c> shape: the audio and subtitle tracks the owner chose
    /// for each show. <c>subtitle_state</c> is 0 for none, 1 for a track and 2 for subtitles off.
    /// </summary>
    private static readonly (string Name, string Definition)[] ShowTrackDefaultsColumns =
    [
        ("show_path", "TEXT PRIMARY KEY NOT NULL"),
        ("show_name", "TEXT NOT NULL DEFAULT ''"),
        ("has_audio", "INTEGER NOT NULL DEFAULT 0"),
        ("audio_label", "TEXT NOT NULL DEFAULT ''"),
        ("audio_language", "TEXT NOT NULL DEFAULT ''"),
        ("audio_tag", "TEXT NOT NULL DEFAULT ''"),
        ("subtitle_state", "INTEGER NOT NULL DEFAULT 0"),
        ("subtitle_label", "TEXT NOT NULL DEFAULT ''"),
        ("subtitle_language", "TEXT NOT NULL DEFAULT ''"),
        ("subtitle_tag", "TEXT NOT NULL DEFAULT ''")
    ];
}
