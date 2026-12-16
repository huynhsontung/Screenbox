using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Search;

namespace Screenbox.Core.Services;

/// <summary>
/// Stateless service for library management operations
/// </summary>
public sealed class LibraryService : ILibraryService
{
    private bool SearchRemovableStorage => _librarySettings.SearchRemovableStorage && SystemInformation.IsXbox;

    private static readonly string[] CustomPropertyKeys = { SystemProperties.Title };
    private readonly LibrarySettingsContext _librarySettings;
    private readonly ISourceMetadataService _sourceMetadataService;
    private readonly IDatabaseService _databaseService;
    private readonly IArtworkService _artworkService;
    private readonly MediaViewModelFactory _mediaFactory;
    private readonly ILogger<LibraryService> _logger;

    public LibraryService(
        LibrarySettingsContext librarySettings,
        ISourceMetadataService sourceMetadataService,
        IDatabaseService databaseService,
        IArtworkService artworkService,
        MediaViewModelFactory mediaFactory,
        ILogger<LibraryService> logger)
    {
        _librarySettings = librarySettings;
        _sourceMetadataService = sourceMetadataService;
        _databaseService = databaseService;
        _artworkService = artworkService;
        _mediaFactory = mediaFactory;
        _logger = logger;
    }

    public StorageFileQueryResult CreateMusicLibraryQuery(bool useIndexer)
    {
        // Uses the same query options as the service's fetch logic. Centralized to avoid duplication.
        // By name, because Windows refuses OrderByTitle on some folders it has not indexed and on network drives.
        QueryOptions queryOptions = new(CommonFileQuery.OrderByName, FilesHelpers.SupportedAudioFormats)
        {
            IndexerOption = useIndexer ? IndexerOption.UseIndexerWhenAvailable : IndexerOption.DoNotUseIndexer
        };
        queryOptions.SetPropertyPrefetch(
            PropertyPrefetchOptions.BasicProperties | PropertyPrefetchOptions.MusicProperties,
            CustomPropertyKeys);

        return KnownFolders.MusicLibrary.CreateFileQueryWithOptions(queryOptions);
    }

    public StorageFileQueryResult CreateVideosLibraryQuery(bool useIndexer)
    {
        // Uses the same query options as the service's fetch logic. Centralized to avoid duplication.
        QueryOptions queryOptions = new(CommonFileQuery.OrderByName, FilesHelpers.SupportedVideoFormats)
        {
            IndexerOption = useIndexer ? IndexerOption.UseIndexerWhenAvailable : IndexerOption.DoNotUseIndexer
        };
        queryOptions.SetPropertyPrefetch(
            PropertyPrefetchOptions.BasicProperties | PropertyPrefetchOptions.VideoProperties,
            CustomPropertyKeys);

        return KnownFolders.VideosLibrary.CreateFileQueryWithOptions(queryOptions);
    }

    public async Task<StorageLibrary> InitializeMusicLibraryAsync()
    {
        // No need to add handler for StorageLibrary.DefinitionChanged
        var library = await StorageLibrary.GetLibraryAsync(KnownLibraryId.Music);
        try
        {
            library.ChangeTracker.Enable();
        }
        catch (Exception)
        {
            // pass
        }

        return library;
    }

    public async Task<StorageLibrary> InitializeVideosLibraryAsync()
    {
        // No need to add handler for StorageLibrary.DefinitionChanged
        var library = await StorageLibrary.GetLibraryAsync(KnownLibraryId.Videos);
        try
        {
            library.ChangeTracker.Enable();
        }
        catch (Exception)
        {
            // pass
        }

        return library;
    }

    public async Task<MusicLibrary> FetchMusicAsync(
        StorageLibrary library,
        StorageFileQueryResult queryResult,
        bool useCache,
        CancellationToken cancellationToken,
        IProgress<MusicLibrary>? progress = null)
    {
        StorageFileQueryResult libraryQuery = queryResult;
        StorageLibraryChangeTracker? libraryChangeTracker = null;
        StorageLibraryChangeReader? changeReader = null;

        useCache = useCache && !SystemInformation.IsXbox;
        bool hasCache = false;
        bool scanFailed = false;

        List<MediaViewModel> cachedSongs = new();
        List<MediaViewModel> songs = new();
        if (useCache)
        {
            RawCacheLoadResultDto cacheResult = await LoadRawMusicCacheAsync(cancellationToken);
            List<string> folderPaths = cacheResult.FolderPaths;
            List<RawMediaRecordDto> rawRecords = cacheResult.Records;
            if (rawRecords.Count > 0)
            {
                songs = CreateSongsFromRawRecords(rawRecords);
                hasCache = !AreLibraryPathsChanged(folderPaths, library);

                if (hasCache)
                {
                    cachedSongs = new List<MediaViewModel>(songs);
                    try
                    {
                        libraryChangeTracker = library.ChangeTracker;
                        libraryChangeTracker.Enable();
                        changeReader = libraryChangeTracker.GetChangeReader();
                        hasCache = await TryResolveLibraryChangeAsync(songs, changeReader);
                    }
                    catch (Exception e)
                    {
                        _logger.LogError(e, "Failed to resolve music library changes from the change tracker.");
                    }

                    if (hasCache && !await IsCacheCurrentAsync(libraryQuery, library, songs))
                    {
                        hasCache = false;
                    }
                }
            }
        }

        var albumFactory = new AlbumViewModelFactory();
        var artistFactory = new ArtistViewModelFactory();

        if (!hasCache)
        {
            songs = new List<MediaViewModel>();
            scanFailed = !await BatchFetchMusicAsync(libraryQuery, songs, albumFactory, artistFactory, cancellationToken, progress);

            if (SearchRemovableStorage)
            {
                var hasAccess = true;
                if (SystemInformation.IsKnownFolderRequestAccessSupported)
                {
                    var accessStatus = await KnownFolders.RequestAccessAsync(KnownFolderId.RemovableDevices);
                    hasAccess = accessStatus == KnownFoldersAccessStatus.Allowed ||
                                (SystemInformation.IsKnownFolderAllowedPerAppFolderSupported &&
                                 accessStatus == KnownFoldersAccessStatus.AllowedPerAppFolder);
                }

                if (hasAccess)
                {
                    libraryQuery = CreateRemovableStorageMusicQuery();
                    await BatchFetchMusicAsync(libraryQuery, songs, albumFactory, artistFactory, cancellationToken, progress);
                }
            }

            songs = OrderByTitle(songs);
        }
        else
        {
            // Cache path: build associations in one pass (fast, no async detail loading needed)
            foreach (MediaViewModel song in songs)
            {
                song.IsFromLibrary = true;
                albumFactory.AddSong(song);
                artistFactory.AddSong(song);
                song.Album = albumFactory.SongsToAlbums[song];
                song.Artists = artistFactory.SongsToArtists[song].ToArray();
                song.Album.UpdateProperties();
            }
        }

        var result = new MusicLibrary(
            songs,
            albumFactory.Albums,
            artistFactory.Artists,
            ExtractGenres(songs),
            albumFactory.UnknownAlbum,
            artistFactory.UnknownArtist);

        // A scan that failed part way says nothing about what is gone, so the cache and the change tracker stay as they are.
        if (scanFailed) return result;

        if (!hasCache || !songs.SequenceEqual(cachedSongs))
        {
            await CacheSongsAsync(library, songs, cancellationToken);
        }

        if (hasCache && changeReader != null)
        {
            await changeReader.AcceptChangesAsync();
        }
        else
        {
            libraryChangeTracker?.Reset();
        }

        return result;
    }

    public async Task<VideosLibrary> FetchVideosAsync(
        StorageLibrary library,
        StorageFileQueryResult queryResult,
        bool useCache,
        CancellationToken cancellationToken,
        IProgress<VideosLibrary>? progress = null)
    {
        StorageFileQueryResult libraryQuery = queryResult;
        StorageLibraryChangeTracker? libraryChangeTracker = null;
        StorageLibraryChangeReader? changeReader = null;

        useCache = useCache && !SystemInformation.IsXbox;
        bool hasCache = false;
        bool scanFailed = false;

        List<MediaViewModel> cachedVideos = new();
        List<MediaViewModel> videos = new();
        if (useCache)
        {
            RawCacheLoadResultDto cacheResult = await LoadRawVideoCacheAsync(cancellationToken);
            List<string> folderPaths = cacheResult.FolderPaths;
            List<RawMediaRecordDto> rawRecords = cacheResult.Records;
            if (rawRecords.Count > 0)
            {
                videos = CreateVideosFromRawRecords(rawRecords);
                hasCache = !AreLibraryPathsChanged(folderPaths, library);

                if (hasCache)
                {
                    cachedVideos = new List<MediaViewModel>(videos);
                    try
                    {
                        libraryChangeTracker = library.ChangeTracker;
                        libraryChangeTracker.Enable();
                        changeReader = libraryChangeTracker.GetChangeReader();
                        hasCache = await TryResolveLibraryChangeAsync(videos, changeReader);
                    }
                    catch (Exception e)
                    {
                        _logger.LogError(e, "Failed to resolve video library changes from the change tracker.");
                    }

                    if (hasCache && !await IsCacheCurrentAsync(libraryQuery, library, videos))
                    {
                        hasCache = false;
                    }
                }
            }
        }

        if (!hasCache)
        {
            videos = new List<MediaViewModel>();
            scanFailed = !await BatchFetchVideosAsync(libraryQuery, videos, cancellationToken, progress);

            if (SearchRemovableStorage)
            {
                var hasAccess = true;
                if (SystemInformation.IsKnownFolderRequestAccessSupported)
                {
                    var accessStatus = await KnownFolders.RequestAccessAsync(KnownFolderId.RemovableDevices);
                    hasAccess = accessStatus == KnownFoldersAccessStatus.Allowed ||
                                (SystemInformation.IsKnownFolderAllowedPerAppFolderSupported &&
                                 accessStatus == KnownFoldersAccessStatus.AllowedPerAppFolder);
                }

                if (hasAccess)
                {
                    libraryQuery = CreateRemovableStorageVideosQuery();
                    await BatchFetchVideosAsync(libraryQuery, videos, cancellationToken, progress);
                }
            }
        }
        else
        {
            foreach (MediaViewModel video in videos)
            {
                video.IsFromLibrary = true;
            }
        }

        // A scan that failed part way says nothing about what is gone, so the cache and the change tracker stay as they are.
        if (scanFailed) return new VideosLibrary(videos);

        if (!hasCache || !videos.SequenceEqual(cachedVideos))
        {
            await CacheVideosAsync(library, videos, cancellationToken);
        }

        if (hasCache && changeReader != null)
        {
            await changeReader.AcceptChangesAsync();
        }
        else
        {
            libraryChangeTracker?.Reset();
        }

        return new VideosLibrary(videos);
    }

    private static void DetachMediaRelationships(MediaViewModel media)
    {
        if (media.Album != null)
        {
            media.Album.RelatedSongs.Remove(media);
            media.Album = null;
        }

        foreach (ArtistViewModel artist in media.Artists)
        {
            artist.RelatedSongs.Remove(media);
        }

        media.Artists = Array.Empty<ArtistViewModel>();
    }

    /// <summary>Reads raw music metadata from the SQLite cache. Runs on a background thread.</summary>
    private async Task<RawCacheLoadResultDto> LoadRawMusicCacheAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await _databaseService.LoadLibraryCacheAsync(MediaPlaybackType.Music);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to load the music library cache from the database.");
            return new RawCacheLoadResultDto();
        }
    }

    /// <summary>Reads raw video metadata from the SQLite cache. Runs on a background thread.</summary>
    private async Task<RawCacheLoadResultDto> LoadRawVideoCacheAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await _databaseService.LoadLibraryCacheAsync(MediaPlaybackType.Video);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to load the video library cache from the database.");
            return new RawCacheLoadResultDto();
        }
    }

    /// <summary>
    /// Converts raw music records from the database into <see cref="MediaViewModel"/> instances.
    /// Must be called on the UI thread so that <see cref="MediaViewModelFactory"/> has safe access
    /// to the existing library context collections.
    /// </summary>
    private List<MediaViewModel> CreateSongsFromRawRecords(List<RawMediaRecordDto> records)
    {
        var result = new List<MediaViewModel>(records.Count);
        foreach (var record in records)
        {
            try
            {
                MediaViewModel media = _mediaFactory.GetOrCreate(record.Path);
                media.IsFromLibrary = true;
                if (!media.DetailsLoaded)
                {
                    if (!string.IsNullOrEmpty(record.Title))
                        media.Name = record.Title;

                    media.MediaInfo = new MediaInfo(new MusicInfo
                    {
                        Title = record.Title,
                        Artist = record.Artist,
                        Album = record.Album,
                        AlbumArtist = record.AlbumArtist,
                        Composers = record.Composers,
                        Genre = record.Genre,
                        TrackNumber = record.TrackNumber,
                        Year = record.Year,
                        Duration = record.Duration,
                        Bitrate = record.Bitrate,
                    });
                }

                if (record.DateAdded != default)
                {
                    media.DateAdded = record.DateAdded.ToLocalTime();
                }

                result.Add(media);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to create a music MediaViewModel for file type '{FileType}'.", Path.GetExtension(record.Path));
            }
        }

        return result;
    }

    /// <summary>
    /// Converts raw video records from the database into <see cref="MediaViewModel"/> instances.
    /// Must be called on the UI thread.
    /// </summary>
    private List<MediaViewModel> CreateVideosFromRawRecords(List<RawMediaRecordDto> records)
    {
        var result = new List<MediaViewModel>(records.Count);
        foreach (var record in records)
        {
            try
            {
                MediaViewModel media = _mediaFactory.GetOrCreate(record.Path);
                media.IsFromLibrary = true;
                if (!media.DetailsLoaded)
                {
                    if (!string.IsNullOrEmpty(record.Title))
                        media.Name = record.Title;

                    media.MediaInfo = new MediaInfo(new VideoInfo
                    {
                        Title = record.Title,
                        Subtitle = record.Subtitle,
                        Producers = record.Producers,
                        Writers = record.Writers,
                        Year = record.Year,
                        Duration = record.Duration,
                        Width = record.Width,
                        Height = record.Height,
                        Bitrate = record.VideoBitrate,
                    });
                }

                if (record.DateAdded != default)
                {
                    media.DateAdded = record.DateAdded.ToLocalTime();
                }

                result.Add(media);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to create a video MediaViewModel for file type '{FileType}'.", Path.GetExtension(record.Path));
            }
        }

        return result;
    }

    private async Task CacheSongsAsync(StorageLibrary library, List<MediaViewModel> songs, CancellationToken cancellationToken)
    {
        var folderPaths = library.Folders.Select(f => f.Path).ToList();
        var snapshot = songs.Select(s => new MusicCacheRecordDto
        {
            Path = s.Location,
            Title = s.Name,
            DateAdded = s.DateAdded,
            Duration = s.MediaInfo.MusicProperties.Duration,
            Year = s.MediaInfo.MusicProperties.Year,
            Artist = s.MediaInfo.MusicProperties.Artist,
            Album = s.MediaInfo.MusicProperties.Album,
            AlbumArtist = s.MediaInfo.MusicProperties.AlbumArtist,
            Composers = s.MediaInfo.MusicProperties.Composers,
            Genre = s.MediaInfo.MusicProperties.Genre,
            TrackNumber = s.MediaInfo.MusicProperties.TrackNumber,
            Bitrate = s.MediaInfo.MusicProperties.Bitrate,
        }).ToList();

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await _databaseService.SaveMusicCacheAsync(folderPaths, snapshot);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _logger.LogError(e, "Failed to write the music library cache to the database.");
        }
    }

    private async Task CacheVideosAsync(StorageLibrary library, List<MediaViewModel> videos, CancellationToken cancellationToken)
    {
        var folderPaths = library.Folders.Select(f => f.Path).ToList();
        var snapshot = videos.Select(v => new VideoCacheRecordDto
        {
            Path = v.Location,
            Title = v.Name,
            DateAdded = v.DateAdded,
            Duration = v.MediaInfo.VideoProperties.Duration,
            Year = v.MediaInfo.VideoProperties.Year,
            Subtitle = v.MediaInfo.VideoProperties.Subtitle,
            Producers = v.MediaInfo.VideoProperties.Producers,
            Writers = v.MediaInfo.VideoProperties.Writers,
            Width = v.MediaInfo.VideoProperties.Width,
            Height = v.MediaInfo.VideoProperties.Height,
            VideoBitrate = v.MediaInfo.VideoProperties.Bitrate,
        }).ToList();

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await _databaseService.SaveVideoCacheAsync(folderPaths, snapshot);

            // The library has just been walked, so this is the one point where folders that are
            // gone can be told apart from folders that are merely not on screen. Folder metadata is
            // keyed on absolute path and would otherwise accumulate rows and artwork files forever.
            await _artworkService.PruneOrphanedArtworkAsync(folderPaths);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _logger.LogError(e, "Failed to write the video library cache to the database.");
        }
    }

    /// <summary>Adds everything the query finds to <paramref name="target"/>. False when the query failed before the end.</summary>
    private async Task<bool> BatchFetchMusicAsync(
        StorageFileQueryResult queryResult,
        List<MediaViewModel> target,
        AlbumViewModelFactory albumFactory,
        ArtistViewModelFactory artistFactory,
        CancellationToken cancellationToken,
        IProgress<MusicLibrary>? progress)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DateTime lastReport = DateTime.MinValue;
        while (true)
        {
            IReadOnlyList<StorageFile>? files = await FetchFilesFromStorage(queryResult, (uint)target.Count);
            if (files is null) return false;
            if (files.Count == 0) return true;

            foreach (StorageFile file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                MediaViewModel song = _mediaFactory.Create(file);
                song.IsFromLibrary = true;
                await song.LoadDetailsAsync(_sourceMetadataService, cancellationToken);
                albumFactory.AddSong(song);
                artistFactory.AddSong(song);
                song.Album = albumFactory.SongsToAlbums[song];
                song.Artists = artistFactory.SongsToArtists[song].ToArray();
                song.Album.UpdateProperties();
                (song.Source as IFileMediaSource)?.ReleaseStorageFile();
                target.Add(song);
            }

            if (progress != null && (DateTime.UtcNow - lastReport).TotalSeconds >= 5)
            {
                progress.Report(BuildMusicSnapshot(target, albumFactory, artistFactory));
                lastReport = DateTime.UtcNow;
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Adds everything the query finds to <paramref name="target"/>. False when the query failed before the end.</summary>
    private async Task<bool> BatchFetchVideosAsync(
        StorageFileQueryResult queryResult,
        List<MediaViewModel> target,
        CancellationToken cancellationToken,
        IProgress<VideosLibrary>? progress)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DateTime lastReport = DateTime.MinValue;
        while (true)
        {
            IReadOnlyList<StorageFile>? files = await FetchFilesFromStorage(queryResult, (uint)target.Count);
            if (files is null) return false;
            if (files.Count == 0) return true;

            foreach (StorageFile file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                MediaViewModel video = _mediaFactory.Create(file);
                video.IsFromLibrary = true;
                await video.LoadDetailsAsync(_sourceMetadataService, cancellationToken);
                (video.Source as IFileMediaSource)?.ReleaseStorageFile();
                target.Add(video);
            }

            if (progress != null && (DateTime.UtcNow - lastReport).TotalSeconds >= 5)
            {
                progress.Report(new VideosLibrary(new List<MediaViewModel>(target)));
                lastReport = DateTime.UtcNow;
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private static MusicLibrary BuildMusicSnapshot(
        List<MediaViewModel> songs,
        AlbumViewModelFactory albumFactory,
        ArtistViewModelFactory artistFactory)
    {
        return new MusicLibrary(
            OrderByTitle(songs),
            new Dictionary<string, AlbumViewModel>(albumFactory.Albums),
            new Dictionary<string, ArtistViewModel>(artistFactory.Artists),
            ExtractGenres(songs),
            albumFactory.UnknownAlbum,
            artistFactory.UnknownArtist);
    }

    /// <summary>The Songs page and search list songs in the order given here, and the query gives them by file name.</summary>
    private static List<MediaViewModel> OrderByTitle(IEnumerable<MediaViewModel> songs) =>
        songs.OrderBy(song => song.Name, StringComparer.CurrentCulture).ToList();

    private static IReadOnlyList<string> ExtractGenres(IEnumerable<MediaViewModel> songs)
    {
        return songs
            .SelectMany(s => GenreHelpers.SplitGenres(s.MediaInfo.MusicProperties.Genre))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => g, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>Reads one batch of files, empty at the end of the query, or null when it failed.</summary>
    private async Task<IReadOnlyList<StorageFile>?> FetchFilesFromStorage(StorageFileQueryResult queryResult, uint fetchIndex, uint batchSize = 50)
    {
        try
        {
            return await queryResult.GetFilesAsync(fetchIndex, batchSize);
        }
        catch (Exception e)
        {
            // System.Exception: The library, drive, or media pool is empty.
            if (e.HResult == unchecked((int)0x800710D2)) return Array.Empty<StorageFile>();

            e.Data[nameof(fetchIndex)] = fetchIndex;
            e.Data[nameof(batchSize)] = batchSize;
            _logger.LogError(e, "Failed to fetch files from storage.");
            return null;
        }
    }

    private Task<bool> TryResolveLibraryChangeAsync(List<MediaViewModel> items, StorageLibraryChangeReader changeReader)
    {
        if (SystemInformation.IsStorageLibraryLastChangeIdSupported)
        {
            var changeId = changeReader.GetLastChangeId();
            if (changeId == StorageLibraryLastChangeId.Unknown)
            {
                return Task.FromResult(false);
            }

            if (changeId > 0)
            {
                return TryResolveLibraryBatchChangeAsync(items, changeReader);
            }
        }
        else
        {
            return TryResolveLibraryBatchChangeAsync(items, changeReader);
        }

        return Task.FromResult(true);
    }

    [DynamicWindowsRuntimeCast(typeof(StorageFile))]
    private async Task<bool> TryResolveLibraryBatchChangeAsync(List<MediaViewModel> items, StorageLibraryChangeReader changeReader)
    {
        var changeBatch = await changeReader.ReadBatchAsync();
        foreach (StorageLibraryChange change in changeBatch)
        {
            // If this is a folder change then give up
            if (change.IsOfType(StorageItemTypes.Folder) &&
                change.ChangeType is not (StorageLibraryChangeType.IndexingStatusChanged
                    or StorageLibraryChangeType.EncryptionChanged)) return false;

            StorageFile file;
            MediaViewModel? existing;
            switch (change.ChangeType)
            {
                case StorageLibraryChangeType.Created:
                case StorageLibraryChangeType.MovedIntoLibrary:
                    file = (StorageFile)await change.GetStorageItemAsync();
                    items.Add(_mediaFactory.GetOrCreate(file));
                    break;

                case StorageLibraryChangeType.Deleted:
                case StorageLibraryChangeType.MovedOutOfLibrary:
                    existing = items.Find(s =>
                        s.Location.Equals(change.PreviousPath, StringComparison.OrdinalIgnoreCase));
                    if (existing != null)
                    {
                        DetachMediaRelationships(existing);
                        items.Remove(existing);
                    }

                    break;

                case StorageLibraryChangeType.MovedOrRenamed:
                    file = (StorageFile)await change.GetStorageItemAsync();
                    existing = items.Find(s =>
                        s.Location.Equals(change.PreviousPath, StringComparison.OrdinalIgnoreCase));

                    var newMedia = _mediaFactory.GetOrCreate(file);
                    if (existing != null)
                    {
                        var existingInfo = existing.MediaInfo;
                        DetachMediaRelationships(existing);
                        items.Remove(existing);
                        newMedia.MediaInfo = existingInfo;
                    }

                    items.Add(newMedia);
                    break;

                case StorageLibraryChangeType.ContentsChanged:
                case StorageLibraryChangeType.ContentsReplaced:
                    file = (StorageFile)await change.GetStorageItemAsync();
                    existing = items.Find(s =>
                        s.Location.Equals(file.Path, StringComparison.OrdinalIgnoreCase));
                    existing?.UpdateSource(file);
                    break;

                case StorageLibraryChangeType.EncryptionChanged:
                case StorageLibraryChangeType.IndexingStatusChanged:
                    break;
                case StorageLibraryChangeType.ChangeTrackingLost:
                    return false;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        return true;
    }

    /// <summary>
    /// Checks the cache against the library's actual file count, after the change tracker has had
    /// its say.
    /// </summary>
    /// <remarks>
    /// The change tracker can report no changes at all (<c>GetLastChangeId()</c> returns 0) when
    /// files were added: on an NTFS data drive, 29 new episodes in three new folders went
    /// unreported. Trusting that answer alone meant new media was never discovered for as long as
    /// a cache existed - no library entry, no folder statistics, no watch tracking. Counting the
    /// query is cheap next to a rescan, and catches any addition or deletion the tracker missed.
    /// Anything that prevents the check falls back to a rescan, which is the safe direction.
    /// </remarks>
    private async Task<bool> IsCacheCurrentAsync(
        StorageFileQueryResult libraryQuery, StorageLibrary library, IReadOnlyCollection<MediaViewModel> cached)
    {
        try
        {
            uint onDisk = await libraryQuery.GetItemCountAsync();
            int inCache = CountUnderFolders(library.Folders.Select(f => f.Path), cached.Select(m => m.Location));
            if (onDisk == inCache) return true;

            _logger.LogInformation(
                "Library cache is stale ({OnDisk} files on disk, {InCache} cached); rescanning.", onDisk, inCache);
            return false;
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Could not verify the library cache against the file system; rescanning.");
            return false;
        }
    }

    /// <summary>
    /// Counts the locations that sit inside at least one of <paramref name="folders"/>.
    /// </summary>
    /// <remarks>
    /// Removable-storage items share the cache but not the library query, so they must not count
    /// toward the comparison. Each folder is matched with a trailing separator so that
    /// <c>D:\Media\Anime</c> does not claim <c>D:\Media\Anime2</c>. Library folders can nest,
    /// so a location is counted once however many folders contain it.
    /// </remarks>
    internal static int CountUnderFolders(IEnumerable<string> folders, IEnumerable<string> locations)
    {
        string[] roots = folders
            .Where(folder => !string.IsNullOrEmpty(folder))
            .Select(folder => folder.TrimEnd('\\', '/') + "\\")
            .ToArray();
        return locations.Count(location => roots.Any(root => location.StartsWith(root, StringComparison.OrdinalIgnoreCase)));
    }

    private static bool AreLibraryPathsChanged(IReadOnlyCollection<string> cachedFolderPaths, StorageLibrary library)
    {
        var paths = library.Folders.Select(f => f.Path).ToList();
        if (cachedFolderPaths.Count != paths.Count) return true;
        return cachedFolderPaths.Any(cachedPath => !paths.Contains(cachedPath, StringComparer.OrdinalIgnoreCase));
    }

    private static StorageFileQueryResult CreateRemovableStorageMusicQuery()
    {
        // Removable storage does not support any other default queries.
        // Other than Default and SortByName, all other queries return empty results.
        QueryOptions queryOptions = new(CommonFileQuery.OrderByName, FilesHelpers.SupportedAudioFormats);
        queryOptions.SetPropertyPrefetch(
            PropertyPrefetchOptions.BasicProperties | PropertyPrefetchOptions.MusicProperties,
            CustomPropertyKeys);
        return KnownFolders.RemovableDevices.CreateFileQueryWithOptions(queryOptions);
    }

    private static StorageFileQueryResult CreateRemovableStorageVideosQuery()
    {
        // Removable storage does not support any other default queries.
        // Other than Default and SortByName, all other queries return empty results.
        QueryOptions queryOptions = new(CommonFileQuery.OrderByName, FilesHelpers.SupportedVideoFormats);
        queryOptions.SetPropertyPrefetch(
            PropertyPrefetchOptions.BasicProperties | PropertyPrefetchOptions.VideoProperties,
            CustomPropertyKeys);
        return KnownFolders.RemovableDevices.CreateFileQueryWithOptions(queryOptions);
    }
}

