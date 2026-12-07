using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.Contexts;

/// <summary>
/// Covers <see cref="WatchStateContext.RefreshAsync"/>, whose core job is resolving the
/// upper-invariant <see cref="WatchStateDto.Location"/> back to a real file so the UI shows the
/// file's actual display name, and skipping any location that no longer resolves (e.g. a deleted
/// episode) instead of throwing.
/// </summary>
public sealed class WatchStateContextTests
{
    private static async Task<WatchStateService> CreateWatchStateServiceAsync(string dir)
    {
        var db = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = dir };
        await db.InitializeAsync();
        var service = new WatchStateService(db, NullLogger<WatchStateService>.Instance);
        await service.LoadAsync();
        return service;
    }

    private static MediaViewModelFactory CreateMediaFactory() =>
        new(new MediaSourceFactory(new FilesService(NullLogger<FilesService>.Instance)), new LibraryContext());

    [Test]
    public async Task InitialState_ShouldBeEmptyAndNotLoaded()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);

        await Assert.That(context.ContinueWatching).IsEmpty();
        await Assert.That(context.IsLoaded).IsFalse();
    }

    [Test]
    public async Task RefreshAsync_SkipsLocationThatNoLongerResolvesToAFile()
    {
        // Simulates a deleted episode: watch state was recorded for it, but the file is gone.
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        string missingFile = Path.Combine(fixture.DirectoryPath, "deleted-episode.mkv");
        await service.RecordProgressAsync(missingFile, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20));
        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);

        await context.RefreshAsync();

        await Assert.That(context.ContinueWatching).IsEmpty();
        await Assert.That(context.IsLoaded).IsTrue();
    }

    [Test]
    public async Task RefreshAsync_ReusesKnownLibraryItemInsteadOfRenderingTheNormalizedLocation()
    {
        // WatchStateDto.Location is normalized upper-invariant for the cache/database key, and
        // StorageFile.GetFileFromPathAsync does not restore on-disk casing by itself - it just
        // echoes back whatever casing it was queried with. What actually recovers the real
        // display name is MediaViewModelFactory.GetOrCreate: for a file that is already known to
        // the library (the common case for episodes), it finds the existing, correctly-cased
        // MediaViewModel via a case-insensitive path match instead of building a new one from the
        // shouting-uppercase query path. This is the mechanism the "no SHOUTING FILENAMES"
        // requirement depends on.
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        string filePath = Path.Combine(fixture.DirectoryPath, "Episode 1.mkv");
        await File.WriteAllTextAsync(filePath, "fake media bytes");
        await service.RecordProgressAsync(filePath, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20));

        StorageFile file = await StorageFile.GetFileFromPathAsync(filePath);
        var playerContext = new PlayerContext();
        var testPlayerService = new TestPlayerService();
        var libraryContext = new LibraryContext
        {
            Videos = new VideosLibrary(new List<MediaViewModel>
            {
                new(new MediaSourceFactory(new FilesService(NullLogger<FilesService>.Instance)).Create(file))
            })
        };
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(new FilesService(NullLogger<FilesService>.Instance)), libraryContext);
        var context = new WatchStateContext(service, mediaFactory, new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);

        await context.RefreshAsync();

        await Assert.That(context.ContinueWatching.Count).IsEqualTo(1);
        await Assert.That(context.ContinueWatching[0].Name).IsEqualTo("Episode 1.mkv");
    }

    [Test]
    public async Task RefreshAsync_OrdersMostRecentlyPlayedFirstAndSkipsFinishedItems()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        var duration = TimeSpan.FromMinutes(20);

        string olderPath = Path.Combine(fixture.DirectoryPath, "older.mkv");
        string newerPath = Path.Combine(fixture.DirectoryPath, "newer.mkv");
        string finishedPath = Path.Combine(fixture.DirectoryPath, "finished.mkv");
        await File.WriteAllTextAsync(olderPath, "x");
        await File.WriteAllTextAsync(newerPath, "x");
        await File.WriteAllTextAsync(finishedPath, "x");

        await service.RecordProgressAsync(olderPath, TimeSpan.FromMinutes(5), duration);
        await service.RecordProgressAsync(finishedPath, TimeSpan.FromMinutes(19), duration);
        await service.RecordProgressAsync(newerPath, TimeSpan.FromMinutes(8), duration);

        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);
        await context.RefreshAsync();

        // Not asserting exact casing here (that is covered by the library-reuse test above);
        // this test is about ordering and filtering, so compare case-insensitively.
        await Assert.That(context.ContinueWatching.Count).IsEqualTo(2);
        await Assert.That(context.ContinueWatching[0].Location.ToUpperInvariant()).IsEqualTo(newerPath.ToUpperInvariant());
        await Assert.That(context.ContinueWatching[1].Location.ToUpperInvariant()).IsEqualTo(olderPath.ToUpperInvariant());
    }

    [Test]
    public async Task RefreshAsync_ReusesTheSameMediaViewModelInstanceAcrossRefreshes()
    {
        // MediaViewModel has no Equals/GetHashCode override, and the collection-sync helper
        // RefreshAsync uses diffs by reference equality. For a location that
        // MediaViewModelFactory.GetOrCreate does not already recognize from the library (this
        // test deliberately does not seed one, unlike the library-reuse test above), the factory
        // alone hands back a brand-new instance on every call - this test proves
        // WatchStateContext's own location-keyed cache prevents that churn by returning the SAME
        // instance (not merely an equal one) on a second refresh of the same underlying state.
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        string filePath = Path.Combine(fixture.DirectoryPath, "ep1.mkv");
        await File.WriteAllTextAsync(filePath, "x");
        await service.RecordProgressAsync(filePath, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20));
        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);

        await context.RefreshAsync();
        MediaViewModel first = context.ContinueWatching[0];

        await context.RefreshAsync();
        MediaViewModel second = context.ContinueWatching[0];

        await Assert.That(ReferenceEquals(first, second)).IsTrue();
    }

    [Test]
    public async Task RefreshAsync_DropsAnItemWhoseFileIsDeletedAfterBeingCached()
    {
        // The instance cache exists purely to hand back the SAME MediaViewModel instance across
        // refreshes (so a tile doesn't reload its thumbnail every time) - it must never be used
        // as a shortcut that skips re-checking whether the file still exists. This reproduces
        // exactly that regression: resolve successfully once (populating the cache), delete the
        // file, then refresh again and assert the item is dropped from the collection. The
        // never-existed-file test above does not catch this, because in that test the cache is
        // never populated in the first place.
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        string filePath = Path.Combine(fixture.DirectoryPath, "ep1.mkv");
        await File.WriteAllTextAsync(filePath, "x");
        await service.RecordProgressAsync(filePath, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20));
        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);

        await context.RefreshAsync();
        await Assert.That(context.ContinueWatching.Count).IsEqualTo(1);

        File.Delete(filePath);
        await context.RefreshAsync();

        await Assert.That(context.ContinueWatching).IsEmpty();
    }

    [Test]
    public async Task RefreshAsync_KeepsAllThirtyPartlyWatchedFiles()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        var duration = TimeSpan.FromMinutes(20);

        for (int i = 0; i < 30; i++)
        {
            string path = Path.Combine(fixture.DirectoryPath, $"ep{i}.mkv");
            await File.WriteAllTextAsync(path, "x");
            await service.RecordProgressAsync(path, TimeSpan.FromMinutes(5), duration);
        }

        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);
        await context.RefreshAsync();

        await Assert.That(context.ContinueWatching.Count).IsEqualTo(30);
    }

    [Test]
    public async Task RefreshAsync_ResolvesFileUsingOriginalCasedPathWhenAvailable()
    {
        // Regression test for: https://github.com/screenbastard/Screenbox/issues/XXX
        // WatchStateService normalizes paths to uppercase for cache/database key identity.
        // StorageFile.GetFileFromPathAsync is case-sensitive and respects UWP's granted scopes,
        // so an uppercase path fails to resolve even if the file exists under the original casing.
        // RefreshAsync must use the original (un-normalized) path for file resolution.
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        string filePath = Path.Combine(fixture.DirectoryPath, "Episode 1.mkv");
        await File.WriteAllTextAsync(filePath, "fake media bytes");

        // Record progress with the original-cased path.
        await service.RecordProgressAsync(filePath, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20));

        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);
        await context.RefreshAsync();

        // Should resolve successfully using the original casing.
        await Assert.That(context.ContinueWatching.Count).IsEqualTo(1);
        await Assert.That(context.ContinueWatching[0].Location).IsEqualTo(filePath);
    }

    [Test]
    public async Task RefreshAsync_FallsBackToNormalizedPathForPreExistingRows()
    {
        // Pre-existing rows written before the original_location column was added will have
        // OriginalLocation = null. RefreshAsync must still resolve them using the normalized
        // (uppercase) path when original is unavailable.
        // This simulates loading a database created by an older version.
        using var fixture = new TestDirectoryFixture();
        var db = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = fixture.DirectoryPath };
        await db.InitializeAsync();

        // Manually write a row with no original_location to simulate an old database.
        // We use a file that actually exists, but we'll have to work with the uppercase path.
        string filePath = Path.Combine(fixture.DirectoryPath, "old-episode.mkv");
        await File.WriteAllTextAsync(filePath, "x");

        // Save it with the uppercase path directly to the database (bypassing the service).
        var uppercase = filePath.ToUpperInvariant();
        await db.SaveWatchStateAsync(new WatchStateDto
        {
            Location = uppercase,
            Completed = false,
            LastPlayed = DateTimeOffset.UtcNow,
            LastPosition = TimeSpan.FromMinutes(5),
            Duration = TimeSpan.FromMinutes(20)
        });

        var service = new WatchStateService(db, NullLogger<WatchStateService>.Instance);
        await service.LoadAsync();
        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);

        await context.RefreshAsync();

        // Should still resolve using the normalized path as a fallback.
        await Assert.That(context.ContinueWatching.Count).IsEqualTo(1);
    }

    [Test]
    public async Task RefreshAsync_LoadsCacheIfNotYetLoaded()
    {
        // This test proves that RefreshAsync works correctly even when the service's cache
        // has not been explicitly loaded beforehand. Previously, if LoadAsync had not been called,
        // GetContinueWatching would return empty data from the in-memory cache, even though the
        // database contained valid rows. RefreshAsync should ensure the cache is loaded first,
        // guaranteeing the refresh works independently of initialization order. This is the
        // critical path for the Continue Watching row on app startup: HomePageViewModel.OnLoaded
        // -> RefreshContinueWatchingAsync -> RefreshAsync, without any prior LoadAsync call.
        using var fixture = new TestDirectoryFixture();
        var db = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = fixture.DirectoryPath };
        await db.InitializeAsync();

        // Create a service and seed the database, but DO NOT call LoadAsync yet.
        var service = new WatchStateService(db, NullLogger<WatchStateService>.Instance);

        // Record watch state with the service (this goes into the database).
        string filePath = Path.Combine(fixture.DirectoryPath, "unwatched-episode.mkv");
        await File.WriteAllTextAsync(filePath, "x");
        await service.RecordProgressAsync(filePath, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20));

        // Create context with the service whose cache is still empty (LoadAsync not called).
        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);

        // RefreshAsync should load the cache automatically before querying it.
        await context.RefreshAsync();

        // Should have populated the collection from the database, even without a prior LoadAsync call.
        await Assert.That(context.ContinueWatching.Count).IsEqualTo(1);
        await Assert.That(context.IsLoaded).IsTrue();
    }

    [Test]
    public async Task RefreshAsync_UpdatesContinueWatchingOnTheCallersContext()
    {
        // ContinueWatching is bound to the Home page, whose IsNullOrEmptyStateTrigger touches XAML
        // when the collection changes. Changing it from a background thread throws 0x8001010E
        // ("marshalled for a different thread"). By then the item is already in the collection, so
        // the row stayed blank until the page was rebuilt: Continue Watching empty on every cold
        // launch, populated on the next visit.
        //
        // The cause was a ConfigureAwait(false) on the file lookup. When a task completes on a
        // thread that has a UI context, .NET does not run a ConfigureAwait(false) continuation
        // inline there - it queues it to the thread pool, and everything after it ran off the UI
        // thread. The lookup here is forced to complete asynchronously, from the thread pool:
        // a local temp file resolves synchronously in the test host, which hid this the first time.
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        string filePath = Path.Combine(fixture.DirectoryPath, "Episode 1.mkv");
        await File.WriteAllTextAsync(filePath, "x");
        await service.RecordProgressAsync(filePath, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20));
        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance)
        {
            ResolveFileAsync = async path =>
            {
                await Task.Delay(20).ConfigureAwait(false);
                return await StorageFile.GetFileFromPathAsync(path);
            }
        };

        var uiContext = new MarkerSynchronizationContext();
        SynchronizationContext? observed = null;
        bool changed = false;
        context.ContinueWatching.CollectionChanged += (_, _) =>
        {
            changed = true;
            observed = SynchronizationContext.Current;
        };

        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try
        {
            await context.RefreshAsync();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await Assert.That(changed).IsTrue();
        await Assert.That(ReferenceEquals(observed, uiContext)).IsTrue();
    }

    // ------------------------------------------------------------------
    // RecordProgressAsync: the one place that reacts to an item's watch state changing. Playback
    // reports progress through it so the playing item, the folder statistics and Continue Watching
    // all follow what the database now says.
    // ------------------------------------------------------------------

    private static readonly TimeSpan Episode = TimeSpan.FromMinutes(20);

    private static MediaViewModel CreateMedia(string location) =>
        new(new UriMediaSource(new Uri(location)));

    private static async Task<MediaViewModel> CreateMediaForFileAsync(string dir, string fileName)
    {
        string path = Path.Combine(dir, fileName);
        await File.WriteAllTextAsync(path, "x");
        StorageFile file = await StorageFile.GetFileFromPathAsync(path);
        return new MediaViewModel(new MediaSourceFactory(new FilesService(NullLogger<FilesService>.Instance)).Create(file));
    }

    private static MediaViewModelFactory CreateLibraryFactory(params MediaViewModel[] videos)
    {
        var testPlayerService = new TestPlayerService();
        var libraryContext = new LibraryContext { Videos = new VideosLibrary(new List<MediaViewModel>(videos)) };
        return new MediaViewModelFactory(new MediaSourceFactory(new FilesService(NullLogger<FilesService>.Instance)), libraryContext);
    }

    [Test]
    public async Task RecordProgressAsync_RefreshesTheRecordedItemOnceItIsPastTheThreshold()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);
        MediaViewModel media = CreateMedia(@"D:\Anime\ep1.mkv");
        await Assert.That(media.IsWatched).IsFalse();

        await context.RecordProgressAsync(media, TimeSpan.FromMinutes(19), Episode);

        await Assert.That(media.IsWatched).IsTrue()
            .Because("The database now says watched, and the item on screen must follow without being rebuilt.");
        await Assert.That(media.WatchProgress).IsEqualTo(1d);
    }

    [Test]
    public async Task RecordProgressAsync_RefreshesProgressOfAnUnfinishedItem()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        var context = new WatchStateContext(service, CreateMediaFactory(), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);
        MediaViewModel media = CreateMedia(@"D:\Anime\ep1.mkv");

        await context.RecordProgressAsync(media, TimeSpan.FromMinutes(5), Episode);

        await Assert.That(media.IsWatched).IsFalse();
        await Assert.That(media.WatchProgress).IsEqualTo(0.25d)
            .Because("A stale progress bar is half of the bug: it must move as playback is recorded.");
    }

    [Test]
    public async Task RecordProgressAsync_InvalidatesFolderStatsWhenTheItemBecomesWatched()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        var stats = new FakeFolderStatsService();
        var context = new WatchStateContext(service, CreateMediaFactory(), stats, NullLogger<WatchStateContext>.Instance);
        MediaViewModel media = CreateMedia(@"D:\Anime\ep1.mkv");

        await context.RecordProgressAsync(media, TimeSpan.FromMinutes(19), Episode);

        await Assert.That(stats.InvalidateCount).IsEqualTo(1)
            .Because("\"Season 1 - 23 unwatched\" is cached per folder and must be recomputed once an episode is finished.");
    }

    [Test]
    public async Task RecordProgressAsync_DoesNotInvalidateFolderStatsOnOrdinaryProgress()
    {
        // Progress is recorded every few seconds. The unwatched count only changes when an item
        // crosses the threshold, so invalidating on every tick would throw the cache away for nothing.
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        var stats = new FakeFolderStatsService();
        var context = new WatchStateContext(service, CreateMediaFactory(), stats, NullLogger<WatchStateContext>.Instance);
        MediaViewModel media = CreateMedia(@"D:\Anime\ep1.mkv");

        await context.RecordProgressAsync(media, TimeSpan.FromMinutes(5), Episode);
        await context.RecordProgressAsync(media, TimeSpan.FromMinutes(6), Episode);
        await context.RecordProgressAsync(media, TimeSpan.FromMinutes(7), Episode);

        await Assert.That(stats.InvalidateCount).IsEqualTo(0);
    }

    [Test]
    public async Task RecordProgressAsync_DoesNotInvalidateAgainForAnItemThatWasAlreadyWatched()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        const string location = @"D:\Anime\ep1.mkv";
        await service.RecordProgressAsync(location, TimeSpan.FromMinutes(19), Episode);
        var stats = new FakeFolderStatsService();
        var context = new WatchStateContext(service, CreateMediaFactory(), stats, NullLogger<WatchStateContext>.Instance);
        MediaViewModel media = CreateMedia(location);

        // Rewatching a finished episode records progress again, but it stays watched.
        await context.RecordProgressAsync(media, TimeSpan.FromMinutes(2), Episode);

        await Assert.That(stats.InvalidateCount).IsEqualTo(0);
        await Assert.That(media.IsWatched).IsTrue();
    }

    [Test]
    public async Task RecordProgressAsync_InvalidatesFolderStatsOnlyAfterTheStateIsPersisted()
    {
        // Folder statistics are computed from the database, not from the in-memory cache. Dropping
        // them before the write lands would let the next request recompute from the old rows and
        // cache that stale answer all over again.
        using var fixture = new TestDirectoryFixture();
        WatchStateService inner = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        var service = new AsyncWatchStateService(inner);
        var stats = new FakeFolderStatsService();
        bool persistedWhenInvalidated = false;
        stats.OnInvalidate = () => persistedWhenInvalidated = service.WriteCompleted;
        var context = new WatchStateContext(service, CreateMediaFactory(), stats, NullLogger<WatchStateContext>.Instance);
        MediaViewModel media = CreateMedia(@"D:\Anime\ep1.mkv");

        await context.RecordProgressAsync(media, TimeSpan.FromMinutes(19), Episode);

        await Assert.That(stats.InvalidateCount).IsEqualTo(1);
        await Assert.That(persistedWhenInvalidated).IsTrue();
    }

    [Test]
    public async Task RecordProgressAsync_RefreshesTheItemOnTheCallersContext()
    {
        // IsWatched and WatchProgress are bound to the tile on screen, and changing a bound
        // property from a background thread throws 0x8001010E. The write below completes on a
        // thread-pool thread, so a ConfigureAwait(false) anywhere on this path would move the
        // refresh off the caller's context. The Continue Watching bug fixed earlier in this
        // project was exactly that, one method over.
        using var fixture = new TestDirectoryFixture();
        WatchStateService inner = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        var context = new WatchStateContext(
            new AsyncWatchStateService(inner), CreateMediaFactory(), new FakeFolderStatsService(),
            NullLogger<WatchStateContext>.Instance);
        MediaViewModel media = CreateMedia(@"D:\Anime\ep1.mkv");

        var uiContext = new MarkerSynchronizationContext();
        SynchronizationContext? observed = null;
        bool changed = false;
        media.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MediaViewModel.IsWatched)) return;
            changed = true;
            observed = SynchronizationContext.Current;
        };

        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try
        {
            await context.RecordProgressAsync(media, TimeSpan.FromMinutes(19), Episode);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await Assert.That(changed).IsTrue();
        await Assert.That(ReferenceEquals(observed, uiContext)).IsTrue();
    }

    [Test]
    public async Task RecordProgressAsync_WhenTheItemBecomesWatched_DropsItFromALoadedContinueWatching()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        MediaViewModel finishing = await CreateMediaForFileAsync(fixture.DirectoryPath, "finishing.mkv");
        MediaViewModel other = await CreateMediaForFileAsync(fixture.DirectoryPath, "other.mkv");
        await service.RecordProgressAsync(finishing.Location, TimeSpan.FromMinutes(5), Episode);
        await service.RecordProgressAsync(other.Location, TimeSpan.FromMinutes(6), Episode);
        var context = new WatchStateContext(service, CreateLibraryFactory(finishing, other), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);
        await context.RefreshAsync();
        await Assert.That(context.ContinueWatching.Count).IsEqualTo(2);

        await context.RecordProgressAsync(finishing, TimeSpan.FromMinutes(19), Episode);

        await Assert.That(context.ContinueWatching.Count).IsEqualTo(1)
            .Because("A finished episode leaves Continue Watching without the Home page having to be rebuilt.");
        await Assert.That(ReferenceEquals(context.ContinueWatching[0], other)).IsTrue();
    }

    [Test]
    public async Task RecordProgressAsync_DoesNotLoadContinueWatchingThatNothingHasAskedFor()
    {
        // Until the Home page has loaded the list there is nothing on screen to correct, and
        // resolving up to 25 files in the middle of playback would be work for no one.
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        MediaViewModel media = await CreateMediaForFileAsync(fixture.DirectoryPath, "ep1.mkv");
        await service.RecordProgressAsync(media.Location, TimeSpan.FromMinutes(5), Episode);
        var context = new WatchStateContext(service, CreateLibraryFactory(media), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);

        await context.RecordProgressAsync(media, TimeSpan.FromMinutes(19), Episode);

        await Assert.That(context.IsLoaded).IsFalse();
        await Assert.That(context.ContinueWatching).IsEmpty();
    }

    // ------------------------------------------------------------------
    // SetWatchedAsync: the same reaction, reached from the Mark as watched / unwatched menu item
    // instead of from playback.
    // ------------------------------------------------------------------

    [Test]
    public async Task SetWatchedAsync_MarkingWatched_UpdatesTheItemAndDropsItFromContinueWatching()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        MediaViewModel half = await CreateMediaForFileAsync(fixture.DirectoryPath, "half.mkv");
        MediaViewModel other = await CreateMediaForFileAsync(fixture.DirectoryPath, "other.mkv");
        await service.RecordProgressAsync(half.Location, TimeSpan.FromMinutes(5), Episode);
        await service.RecordProgressAsync(other.Location, TimeSpan.FromMinutes(6), Episode);
        var stats = new FakeFolderStatsService();
        var context = new WatchStateContext(service, CreateLibraryFactory(half, other), stats, NullLogger<WatchStateContext>.Instance);
        await context.RefreshAsync();
        await Assert.That(context.ContinueWatching.Count).IsEqualTo(2);

        await context.SetWatchedAsync(half, watched: true);

        await Assert.That(half.IsWatched).IsTrue();
        await Assert.That(half.ShouldShowProgress).IsFalse();
        await Assert.That(stats.InvalidateCount).IsEqualTo(1);
        await Assert.That(context.ContinueWatching.Count).IsEqualTo(1)
            .Because("Marking an episode watched is the way to clear it from Continue Watching.");
        await Assert.That(ReferenceEquals(context.ContinueWatching[0], other)).IsTrue();
    }

    [Test]
    public async Task SetWatchedAsync_MarkingUnwatched_UpdatesTheItemAndInvalidatesFolderStats()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        MediaViewModel media = CreateMedia(@"D:\Anime\ep1.mkv");
        await service.RecordProgressAsync(media.Location, TimeSpan.FromMinutes(19), Episode);
        media.RefreshWatchState(service);
        await Assert.That(media.IsWatched).IsTrue();
        var stats = new FakeFolderStatsService();
        var context = new WatchStateContext(service, CreateMediaFactory(), stats, NullLogger<WatchStateContext>.Instance);

        await context.SetWatchedAsync(media, watched: false);

        await Assert.That(media.IsWatched).IsFalse();
        await Assert.That(media.WatchProgress).IsEqualTo(0d);
        await Assert.That(stats.InvalidateCount).IsEqualTo(1);
    }

    [Test]
    public async Task SetWatchedAsync_MarkingUnwatched_DoesNotPutTheItemInContinueWatching()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        MediaViewModel finished = await CreateMediaForFileAsync(fixture.DirectoryPath, "finished.mkv");
        await service.RecordProgressAsync(finished.Location, TimeSpan.FromMinutes(19), Episode);
        var context = new WatchStateContext(service, CreateLibraryFactory(finished), new FakeFolderStatsService(), NullLogger<WatchStateContext>.Instance);
        await context.RefreshAsync();
        await Assert.That(context.ContinueWatching).IsEmpty();

        await context.SetWatchedAsync(finished, watched: false);

        await Assert.That(context.ContinueWatching).IsEmpty()
            .Because("An episode just marked unwatched has not been started; it is not something to continue.");
    }

    [Test]
    public async Task SetWatchedAsync_ToTheStateTheItemAlreadyHas_DoesNotInvalidateFolderStats()
    {
        using var fixture = new TestDirectoryFixture();
        WatchStateService service = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        MediaViewModel media = CreateMedia(@"D:\Anime\ep1.mkv");
        await service.SetWatchedAsync(media.Location, watched: true);
        var stats = new FakeFolderStatsService();
        var context = new WatchStateContext(service, CreateMediaFactory(), stats, NullLogger<WatchStateContext>.Instance);

        await context.SetWatchedAsync(media, watched: true);

        await Assert.That(stats.InvalidateCount).IsEqualTo(0);
        await Assert.That(media.IsWatched).IsTrue();
    }

    [Test]
    public async Task SetWatchedAsync_RefreshesTheItemOnTheCallersContext()
    {
        // Same constraint as RecordProgressAsync: the write completes on a thread-pool thread, and
        // the item's bound properties must still change on the caller's (UI) context.
        using var fixture = new TestDirectoryFixture();
        WatchStateService inner = await CreateWatchStateServiceAsync(fixture.DirectoryPath);
        var context = new WatchStateContext(
            new AsyncWatchStateService(inner), CreateMediaFactory(), new FakeFolderStatsService(),
            NullLogger<WatchStateContext>.Instance);
        MediaViewModel media = CreateMedia(@"D:\Anime\ep1.mkv");

        var uiContext = new MarkerSynchronizationContext();
        SynchronizationContext? observed = null;
        bool changed = false;
        media.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MediaViewModel.IsWatched)) return;
            changed = true;
            observed = SynchronizationContext.Current;
        };

        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try
        {
            await context.SetWatchedAsync(media, watched: true);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await Assert.That(changed).IsTrue();
        await Assert.That(ReferenceEquals(observed, uiContext)).IsTrue();
    }

    /// <summary>
    /// Stands in for the UI thread's context: runs posted continuations on the thread pool with
    /// itself installed as current, so code that resumes on its caller's context can be told
    /// apart from code that does not.
    /// </summary>
    private sealed class MarkerSynchronizationContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            ThreadPool.QueueUserWorkItem(_ =>
            {
                SetSynchronizationContext(this);
                try
                {
                    d(state);
                }
                finally
                {
                    SetSynchronizationContext(null);
                }
            });
    }
}
