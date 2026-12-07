using System.Collections.Generic;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;

namespace Screenbox.Core.Services;

/// <summary>
/// Manages the application's SQLite database.
/// Cache tables (<c>library_folders</c>, <c>media_records</c>, <c>playback_progress</c>, <c>folder_scrape_cache</c> and
/// <c>recent_entries</c>) are rebuildable. <c>playlists</c>, <c>playlist_items</c>, <c>folder_metadata</c> and the other
/// durable tables hold user data that cannot be reconstructed, so schema changes migrate them rather than dropping them.
/// Recovery from a corrupt file salvages only the playlists; the damaged file is kept as <c>screenbox.db.corrupt</c>.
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

    /// <summary>
    /// Saves durable, user-authored metadata for a single folder, replacing the whole row.
    /// Prefer <see cref="SetFolderPosterAsync"/> or <see cref="SetFolderCustomTitleAsync"/> when
    /// only some columns are owned by the caller: a full-row write built from a stale read
    /// silently discards whatever another writer changed in the meantime.
    /// </summary>
    Task SaveFolderMetadataAsync(FolderMetadataDto metadata);

    /// <summary>Loads folder metadata, or null when the folder has none.</summary>
    Task<FolderMetadataDto?> LoadFolderMetadataAsync(string path);

    /// <summary>Lists every stored folder metadata row, for maintenance such as evicting orphans.</summary>
    Task<List<FolderMetadataDto>> ListFolderMetadataAsync();

    /// <summary>
    /// Records a folder's poster without reading or rewriting any other column, creating the row
    /// when it does not exist. Returns the poster file name that was stored before, or null when
    /// there was none, so the caller can delete the superseded file. The poster's web address is written with it, so a
    /// poster from a local file always clears the address its predecessor had.
    /// </summary>
    /// <param name="path">The folder.</param>
    /// <param name="posterFile">The poster's file name in the artwork folder.</param>
    /// <param name="source">Where the poster came from.</param>
    /// <param name="posterUrl">Where the poster was downloaded from, or null for a local file.</param>
    Task<string?> SetFolderPosterAsync(string path, string posterFile, PosterSource source, string? posterUrl = null);

    /// <summary>
    /// Sets a folder's custom display title, or clears it when <paramref name="customTitle"/> is
    /// null, without touching any other column.
    /// </summary>
    Task SetFolderCustomTitleAsync(string path, string? customTitle);

    /// <summary>
    /// Sets the match the user chose for a folder ("provider:id"), or clears it when <paramref name="pin"/> is null,
    /// without touching any other column.
    /// </summary>
    Task SetFolderProviderPinAsync(string path, string? pin);

    /// <summary>
    /// Clears a folder's poster, but only when that poster is currently the user's own
    /// (<see cref="PosterSource.Manual"/>), and returns the file name that was cleared so the caller
    /// can delete it. Returns null, and changes nothing, when the folder has no row or its poster
    /// came from anywhere else: an automatic, convention or online poster is not the user's to remove
    /// and must survive.
    /// <para>
    /// The check and the clear are one immediate transaction. The poster could be replaced between
    /// a read and a later write (a scrape landing while the user is in the dialog), and a clear that
    /// trusted its own earlier read would wipe the newer poster. Only the poster columns change:
    /// the custom title shares the row and is left alone.
    /// </para>
    /// </summary>
    Task<string?> ClearManualFolderPosterAsync(string path);

    /// <summary>Removes folder metadata.</summary>
    Task DeleteFolderMetadataAsync(string path);

    /// <summary>
    /// Saves disposable, refetchable online-metadata cache for a single folder, replacing the whole
    /// row. Unlike <see cref="SaveFolderMetadataAsync"/>, nothing here is user-authored, so the
    /// backing table is dropped and recreated on schema drift rather than migrated in place.
    /// </summary>
    Task SaveScrapeCacheAsync(FolderScrapeCacheDto cache);

    /// <summary>Loads a folder's scrape cache entry, or null when the folder has none.</summary>
    Task<FolderScrapeCacheDto?> LoadScrapeCacheAsync(string path);

    /// <summary>
    /// Empties the entire scrape cache table. This never touches <c>folder_metadata</c>, which holds
    /// the durable, user-authored data (custom titles, manual posters) that a scrape must not clobber.
    /// </summary>
    Task ClearScrapeCacheAsync();

    /// <summary>Saves durable watched state for a media location.</summary>
    Task SaveWatchStateAsync(WatchStateDto state);

    /// <summary>Loads watched state, or null when the location has none.</summary>
    Task<WatchStateDto?> LoadWatchStateAsync(string location);

    /// <summary>Lists all watched state rows.</summary>
    Task<List<WatchStateDto>> ListWatchStateAsync();

    /// <summary>Removes watched state for a location.</summary>
    Task DeleteWatchStateAsync(string location);

    /// <summary>Returns aggregate media statistics for a library folder.</summary>
    Task<FolderStats> GetFolderStatsAsync(string folderPath);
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
}
