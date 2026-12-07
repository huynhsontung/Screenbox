using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;

namespace Screenbox.Core.Services;

public sealed partial class DatabaseService
{
    /// <inheritdoc/>
    /// <remarks>
    /// Writes the whole row. Callers that only own some of the columns must use the targeted
    /// writers below instead, so a poster update cannot silently blank a custom title written
    /// between their read and their write.
    /// </remarks>
    public async Task SaveFolderMetadataAsync(FolderMetadataDto metadata)
    {
        await EnsureInitializedAsync();
        using var connection = CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO folder_metadata
                (path, custom_title, poster_file, poster_source, provider_pin, sort_order, poster_url)
            VALUES
                (@path, @title, @poster, @source, @pin, @order, @url);
            """;
        cmd.Parameters.AddWithValue("@path", metadata.Path);
        cmd.Parameters.AddWithValue("@title", (object?)metadata.CustomTitle ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@poster", (object?)metadata.PosterFile ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@source", (int)metadata.PosterSource);
        cmd.Parameters.AddWithValue("@pin", (object?)metadata.ProviderPin ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@order", (object?)metadata.SortOrder ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@url", (object?)metadata.PosterUrl ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public async Task<FolderMetadataDto?> LoadFolderMetadataAsync(string path)
    {
        await EnsureInitializedAsync();
        using var connection = CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT path, custom_title, poster_file, poster_source, provider_pin, sort_order, poster_url
            FROM folder_metadata WHERE path = @path;
            """;
        cmd.Parameters.AddWithValue("@path", path);

        using SqliteDataReader reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        return new FolderMetadataDto
        {
            Path = reader.GetString(0),
            CustomTitle = reader.IsDBNull(1) ? null : reader.GetString(1),
            PosterFile = reader.IsDBNull(2) ? null : reader.GetString(2),
            PosterSource = (PosterSource)reader.GetInt32(3),
            ProviderPin = reader.IsDBNull(4) ? null : reader.GetString(4),
            SortOrder = reader.IsDBNull(5) ? null : reader.GetInt32(5),
            PosterUrl = reader.IsDBNull(6) ? null : reader.GetString(6)
        };
    }

    /// <inheritdoc/>
    public async Task<List<FolderMetadataDto>> ListFolderMetadataAsync()
    {
        await EnsureInitializedAsync();
        using var connection = CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT path, custom_title, poster_file, poster_source, provider_pin, sort_order, poster_url
            FROM folder_metadata;
            """;

        var results = new List<FolderMetadataDto>();
        using SqliteDataReader reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new FolderMetadataDto
            {
                Path = reader.GetString(0),
                CustomTitle = reader.IsDBNull(1) ? null : reader.GetString(1),
                PosterFile = reader.IsDBNull(2) ? null : reader.GetString(2),
                PosterSource = (PosterSource)reader.GetInt32(3),
                ProviderPin = reader.IsDBNull(4) ? null : reader.GetString(4),
                SortOrder = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                PosterUrl = reader.IsDBNull(6) ? null : reader.GetString(6)
            });
        }

        return results;
    }

    /// <inheritdoc/>
    public async Task<string?> SetFolderPosterAsync(string path, string posterFile, PosterSource source, string? posterUrl = null)
    {
        await EnsureInitializedAsync();
        using var connection = CreateConnection();

        // The read and the write are one immediate transaction: an artwork update must not be able
        // to observe a row, lose a race to a concurrent title edit, and then write back stale
        // columns. The upsert also touches only the poster columns, so nothing else can be clobbered.
        using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);

        string? previousPosterFile;
        using (SqliteCommand read = connection.CreateCommand())
        {
            read.Transaction = transaction;
            read.CommandText = "SELECT poster_file FROM folder_metadata WHERE path = @path;";
            read.Parameters.AddWithValue("@path", path);
            previousPosterFile = read.ExecuteScalar() as string;
        }

        using (SqliteCommand write = connection.CreateCommand())
        {
            write.Transaction = transaction;
            write.CommandText = """
                INSERT INTO folder_metadata (path, poster_file, poster_source, poster_url)
                VALUES (@path, @poster, @source, @url)
                ON CONFLICT(path) DO UPDATE SET
                    poster_file = excluded.poster_file,
                    poster_source = excluded.poster_source,
                    poster_url = excluded.poster_url;
                """;
            write.Parameters.AddWithValue("@path", path);
            write.Parameters.AddWithValue("@poster", posterFile);
            write.Parameters.AddWithValue("@source", (int)source);
            write.Parameters.AddWithValue("@url", (object?)posterUrl ?? DBNull.Value);
            write.ExecuteNonQuery();
        }

        transaction.Commit();
        return previousPosterFile;
    }

    /// <inheritdoc/>
    public async Task SetFolderCustomTitleAsync(string path, string? customTitle)
    {
        await EnsureInitializedAsync();
        using var connection = CreateConnection();
        using var cmd = connection.CreateCommand();

        // Touches custom_title only, so a title edit cannot roll back a poster written since the
        // dialog was opened. A single statement needs no explicit transaction.
        cmd.CommandText = """
            INSERT INTO folder_metadata (path, custom_title)
            VALUES (@path, @title)
            ON CONFLICT(path) DO UPDATE SET custom_title = excluded.custom_title;
            """;
        cmd.Parameters.AddWithValue("@path", path);
        cmd.Parameters.AddWithValue("@title", (object?)customTitle ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public async Task SetFolderProviderPinAsync(string path, string? pin)
    {
        await EnsureInitializedAsync();
        using var connection = CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO folder_metadata (path, provider_pin)
            VALUES (@path, @pin)
            ON CONFLICT(path) DO UPDATE SET provider_pin = excluded.provider_pin;
            """;
        cmd.Parameters.AddWithValue("@path", path);
        cmd.Parameters.AddWithValue("@pin", (object?)pin ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public async Task<string?> ClearManualFolderPosterAsync(string path)
    {
        await EnsureInitializedAsync();
        using var connection = CreateConnection();

        // Immediate, like SetFolderPosterAsync: the write lock is taken before the row is read, so
        // the poster cannot change between the check and the clear. The UPDATE repeats the Manual
        // condition rather than trusting the SELECT, and the file name is only reported when that
        // UPDATE actually changed a row.
        using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);

        string? manualPosterFile;
        using (SqliteCommand read = connection.CreateCommand())
        {
            read.Transaction = transaction;
            read.CommandText = "SELECT poster_file FROM folder_metadata WHERE path = @path AND poster_source = @manual;";
            read.Parameters.AddWithValue("@path", path);
            read.Parameters.AddWithValue("@manual", (int)PosterSource.Manual);
            manualPosterFile = read.ExecuteScalar() as string;
        }

        int cleared;
        using (SqliteCommand write = connection.CreateCommand())
        {
            write.Transaction = transaction;

            // Poster columns only: custom_title, provider_pin and sort_order share this row and
            // belong to other writers.
            write.CommandText = """
                UPDATE folder_metadata
                SET poster_file = NULL, poster_source = @none, poster_url = NULL
                WHERE path = @path AND poster_source = @manual;
                """;
            write.Parameters.AddWithValue("@path", path);
            write.Parameters.AddWithValue("@none", (int)PosterSource.None);
            write.Parameters.AddWithValue("@manual", (int)PosterSource.Manual);
            cleared = write.ExecuteNonQuery();
        }

        transaction.Commit();
        return cleared > 0 ? manualPosterFile : null;
    }

    /// <inheritdoc/>
    public async Task DeleteFolderMetadataAsync(string path)
    {
        await EnsureInitializedAsync();
        using var connection = CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM folder_metadata WHERE path = @path;";
        cmd.Parameters.AddWithValue("@path", path);
        cmd.ExecuteNonQuery();
    }
}
