using System.Collections.Generic;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;

namespace Screenbox.Core.Services;

/// <summary>
/// Manages the application's SQLite database.
/// Cache tables (<c>library_folders</c>, <c>media_records</c>, <c>playback_progress</c>, and <c>recent_entries</c>)
/// are rebuildable, whereas <c>playlists</c>, <c>playlist_items</c>, and <c>network_sources</c> store durable user data
/// preserved across schema upgrades and salvaged when recovering from database corruption.
/// </summary>
public interface IDatabaseService
{
    /// <summary>
    /// Initializes the database, creating it if necessary, rebuilding cache tables on schema drift,
    /// and running non-destructive migrations for durable playlist tables.
    /// If database corruption is detected, attempts to salvage playlists, quarantines the corrupt file,
    /// and recreates the database.
    /// </summary>
    Task InitializeAsync();

    /// <summary>
    /// Reads cached library folders and media records for the requested media type.
    /// </summary>
    Task<RawCacheLoadResultDto> LoadLibraryCacheAsync(MediaPlaybackType mediaType);

    /// <summary>Saves the complete cached music snapshot to the database.</summary>
    Task SaveMusicCacheAsync(IReadOnlyList<string> folderPaths, IReadOnlyList<MusicCacheRecordDto> records);

    /// <summary>Saves the complete cached video snapshot to the database.</summary>
    Task SaveVideoCacheAsync(IReadOnlyList<string> folderPaths, IReadOnlyList<VideoCacheRecordDto> records);

    /// <summary>Replaces playback progress rows with the provided snapshot.</summary>
    Task ReplacePlaybackProgressAsync(IReadOnlyList<MediaPlaybackProgress> snapshot);

    /// <summary>Loads all playback progress entries.</summary>
    Task<List<MediaPlaybackProgress>> LoadPlaybackProgressAsync();

    /// <summary>Persists a playlist and its items.</summary>
    Task SavePlaylistAsync(PlaylistRecordDto playlist);

    /// <summary>Loads a playlist and its items, or null when not found.</summary>
    Task<PlaylistRecordDto?> LoadPlaylistAsync(string id);

    /// <summary>Lists all playlists with their items.</summary>
    Task<List<PlaylistRecordDto>> ListPlaylistsAsync();

    /// <summary>Deletes a playlist and cascades to its items.</summary>
    Task DeletePlaylistAsync(string id);

    /// <summary>Loads recent entries ordered by <c>last_played</c> descending, up to <paramref name="maxEntries"/>.</summary>
    Task<List<RecentEntryDto>> LoadRecentEntriesAsync(int maxEntries = 100);

    /// <summary>
    /// Upserts a recent entry, optionally removing <paramref name="replaceEntryId"/>,
    /// and pruning entries beyond <paramref name="maxEntries"/>.
    /// </summary>
    Task UpsertRecentEntryAsync(RecentEntryDto entry, string? replaceEntryId = null, int maxEntries = 100);

    /// <summary>Deletes a single recent entry.</summary>
    Task DeleteRecentEntryAsync(string id);

    /// <summary>Clears all recent entries.</summary>
    Task ClearRecentEntriesAsync();

    /// <summary>Lists all saved network sources ordered by pinned state, last accessed time, and name.</summary>
    Task<List<NetworkSource>> ListNetworkSourcesAsync();

    /// <summary>Inserts or updates a durable network source entry (never persisting passwords).</summary>
    Task UpsertNetworkSourceAsync(NetworkSource source);

    /// <summary>Deletes a saved network source by identifier.</summary>
    Task DeleteNetworkSourceAsync(string id);

    /// <summary>Updates the pinned state of a saved network source.</summary>
    Task SetNetworkSourcePinnedAsync(string id, bool isPinned);
}
