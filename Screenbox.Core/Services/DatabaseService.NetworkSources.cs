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
    public async Task<List<NetworkSource>> ListNetworkSourcesAsync()
    {
        await EnsureInitializedAsync();
        using var connection = CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, name, protocol, host, share_or_path, port, username, is_pinned, last_accessed
            FROM network_sources
            ORDER BY is_pinned DESC, last_accessed DESC, name ASC;
            """;

        var sources = new List<NetworkSource>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            string id = reader.GetString(0);
            string name = reader.GetString(1);
            var protocol = (NetworkProtocol)reader.GetInt32(2);
            string host = reader.GetString(3);
            string shareOrPath = reader.GetString(4);
            int? port = reader.IsDBNull(5) ? null : reader.GetInt32(5);
            string? username = reader.IsDBNull(6) ? null : reader.GetString(6);
            bool isPinned = reader.GetInt64(7) != 0;
            long lastAccessedTicks = reader.GetInt64(8);
            DateTimeOffset lastAccessed = lastAccessedTicks >= DateTimeOffset.MinValue.UtcTicks &&
                                          lastAccessedTicks <= DateTimeOffset.MaxValue.UtcTicks
                ? new DateTimeOffset(lastAccessedTicks, TimeSpan.Zero)
                : DateTimeOffset.UtcNow;

            sources.Add(new NetworkSource(
                id,
                name,
                protocol,
                host,
                shareOrPath,
                port,
                username,
                isPinned,
                lastAccessed));
        }

        return sources;
    }

    /// <inheritdoc/>
    public async Task UpsertNetworkSourceAsync(NetworkSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        await EnsureInitializedAsync();
        using var connection = CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO network_sources
                (id, name, protocol, host, share_or_path, port, username, is_pinned, last_accessed)
            VALUES
                (@id, @name, @protocol, @host, @share_or_path, @port, @username, @is_pinned, @last_accessed);
            """;
        cmd.Parameters.AddWithValue("@id", source.Id);
        cmd.Parameters.AddWithValue("@name", source.Name);
        cmd.Parameters.AddWithValue("@protocol", (int)source.Protocol);
        cmd.Parameters.AddWithValue("@host", source.Host);
        cmd.Parameters.AddWithValue("@share_or_path", source.ShareOrPath);
        cmd.Parameters.AddWithValue("@port", source.Port.HasValue ? source.Port.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@username", string.IsNullOrEmpty(source.Username) ? DBNull.Value : source.Username);
        cmd.Parameters.AddWithValue("@is_pinned", source.IsPinned ? 1L : 0L);
        cmd.Parameters.AddWithValue("@last_accessed", source.LastAccessedUtc.UtcTicks);
        cmd.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public async Task DeleteNetworkSourceAsync(string id)
    {
        await EnsureInitializedAsync();
        using var connection = CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM network_sources WHERE id = @id;";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    /// <inheritdoc/>
    public async Task SetNetworkSourcePinnedAsync(string id, bool isPinned)
    {
        await EnsureInitializedAsync();
        using var connection = CreateConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE network_sources SET is_pinned = @is_pinned WHERE id = @id;";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@is_pinned", isPinned ? 1L : 0L);
        cmd.ExecuteNonQuery();
    }
}
