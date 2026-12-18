using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;

namespace Screenbox.Core.Tests.Services;

public sealed class WatchStateServiceTests
{
    private static async Task<(WatchStateService service, DatabaseService db)> CreateAsync(string dir)
    {
        var db = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = dir };
        await db.InitializeAsync();
        var service = new WatchStateService(db, NullLogger<WatchStateService>.Instance);
        await service.LoadAsync();
        return (service, db);
    }

    [Test]
    public async Task RecordProgressAsync_MarksWatchedPastThreshold()
    {
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, _) = await CreateAsync(fixture.DirectoryPath);
        const string loc = @"D:\ep1.mkv";

        await service.RecordProgressAsync(loc, TimeSpan.FromMinutes(19), TimeSpan.FromMinutes(20));

        await Assert.That(service.IsWatched(loc)).IsTrue();
    }

    [Test]
    public async Task RecordProgressAsync_DoesNotMarkWatchedBelowThreshold()
    {
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, _) = await CreateAsync(fixture.DirectoryPath);
        const string loc = @"D:\ep2.mkv";

        await service.RecordProgressAsync(loc, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20));

        await Assert.That(service.IsWatched(loc)).IsFalse();
        await Assert.That(service.GetProgress(loc)).IsEqualTo(0.25);
    }

    [Test]
    public async Task WatchedStateNeverRegressesOnRewatch()
    {
        // Finishing an episode then restarting it must not clear the watched flag, otherwise
        // rewatching a series silently erases the user's history.
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, _) = await CreateAsync(fixture.DirectoryPath);
        const string loc = @"D:\ep3.mkv";

        await service.RecordProgressAsync(loc, TimeSpan.FromMinutes(19), TimeSpan.FromMinutes(20));
        await service.RecordProgressAsync(loc, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(20));

        await Assert.That(service.IsWatched(loc)).IsTrue();
    }

    [Test]
    public async Task SetWatchedAsync_CanClearTheFlagExplicitly()
    {
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, _) = await CreateAsync(fixture.DirectoryPath);
        const string loc = @"D:\ep4.mkv";
        await service.RecordProgressAsync(loc, TimeSpan.FromMinutes(19), TimeSpan.FromMinutes(20));

        await service.SetWatchedAsync(loc, watched: false);

        await Assert.That(service.IsWatched(loc)).IsFalse();
    }

    [Test]
    public async Task SetWatchedAsync_Clearing_StartsTheItemOverRatherThanLeavingItNearTheEnd()
    {
        // "Mark as unwatched" is how a user undoes an episode that was marked watched by seeking to
        // its end. A finished item's last position sits at the end, so clearing only the flag would
        // leave it at ~95% progress and list it under Continue Watching, still looking nearly done.
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, DatabaseService db) = await CreateAsync(fixture.DirectoryPath);
        const string loc = @"D:\ep4b.mkv";
        await service.RecordProgressAsync(loc, TimeSpan.FromMinutes(19), TimeSpan.FromMinutes(20));

        await service.SetWatchedAsync(loc, watched: false);

        await Assert.That(service.IsWatched(loc)).IsFalse();
        await Assert.That(service.GetProgress(loc)).IsEqualTo(0d);
        await Assert.That(service.GetContinueWatching(25)).IsEmpty();

        // And it is what was persisted, not just what is cached.
        var reloaded = new WatchStateService(db, NullLogger<WatchStateService>.Instance);
        await reloaded.LoadAsync();
        await Assert.That(reloaded.IsWatched(loc)).IsFalse();
        await Assert.That(reloaded.GetProgress(loc)).IsEqualTo(0d);
        await Assert.That(reloaded.GetContinueWatching(25)).IsEmpty();
    }

    [Test]
    public async Task SetWatchedAsync_ClearingAnItemThatWasNeverPlayed_DoesNotInventAContinueWatchingEntry()
    {
        // Marking something watched that was never played, then changing your mind, must leave it
        // exactly as it was: not partially watched at 0%.
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, _) = await CreateAsync(fixture.DirectoryPath);
        const string loc = @"D:\never-played.mkv";

        await service.SetWatchedAsync(loc, watched: true);
        await Assert.That(service.IsWatched(loc)).IsTrue();
        await service.SetWatchedAsync(loc, watched: false);

        await Assert.That(service.IsWatched(loc)).IsFalse();
        await Assert.That(service.GetContinueWatching(25)).IsEmpty();

        // Clearing the flag on something with no row at all must not create a started item either.
        await service.SetWatchedAsync(@"D:\no-row-at-all.mkv", watched: false);
        await Assert.That(service.GetContinueWatching(25)).IsEmpty();
    }

    [Test]
    public async Task SetWatchedAsync_Marking_KeepsTheProgressThatWasRecorded()
    {
        // Marking watched is the opposite direction: nothing about how far the user got is erased.
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, DatabaseService db) = await CreateAsync(fixture.DirectoryPath);
        const string loc = @"D:\ep4c.mkv";
        await service.RecordProgressAsync(loc, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20));

        await service.SetWatchedAsync(loc, watched: true);

        await Assert.That(service.IsWatched(loc)).IsTrue();
        await Assert.That(service.GetContinueWatching(25)).IsEmpty();

        WatchStateDto? row = (await db.ListWatchStateAsync()).SingleOrDefault(s => s.Location == loc.ToUpperInvariant());
        await Assert.That(row).IsNotNull();
        await Assert.That(row!.LastPosition).IsEqualTo(TimeSpan.FromMinutes(5));
        await Assert.That(row.Duration).IsEqualTo(TimeSpan.FromMinutes(20));
        await Assert.That(row.LastPlayed).IsNotNull();
    }

    [Test]
    public async Task State_SurvivesReload()
    {
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, DatabaseService db) = await CreateAsync(fixture.DirectoryPath);
        const string loc = @"D:\ep5.mkv";
        await service.RecordProgressAsync(loc, TimeSpan.FromMinutes(19), TimeSpan.FromMinutes(20));

        var reloaded = new WatchStateService(db, NullLogger<WatchStateService>.Instance);
        await reloaded.LoadAsync();

        await Assert.That(reloaded.IsWatched(loc)).IsTrue();
    }

    [Test]
    public async Task LoadAsync_CalledAgain_DoesNotReloadAndRegressCachedState()
    {
        // LoadAsync must guard itself so external callers (e.g. two SeekBarViewModel instances
        // both observing an unrelated "is loaded" flag as false) can call it more than once
        // without harm. Prove this discriminates a real reload: after the first LoadAsync (in
        // CreateAsync) and a RecordProgressAsync call, write a stale row directly to the
        // database that would regress the cached state if a second LoadAsync actually re-queried
        // it. A working guard leaves the cache untouched; a missing guard would flip it back.
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, DatabaseService db) = await CreateAsync(fixture.DirectoryPath);
        const string loc = @"D:\EP6.MKV";

        await service.RecordProgressAsync(loc, TimeSpan.FromMinutes(19), TimeSpan.FromMinutes(20));
        await Assert.That(service.IsWatched(loc)).IsTrue();

        await db.SaveWatchStateAsync(new WatchStateDto { Location = loc, Completed = false });

        await service.LoadAsync();

        await Assert.That(service.IsWatched(loc)).IsTrue();
    }

    [Test]
    public async Task GetContinueWatching_ReturnsPartiallyWatchedNewestFirstAndExcludesFinished()
    {
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, _) = await CreateAsync(fixture.DirectoryPath);
        var duration = TimeSpan.FromMinutes(20);

        await service.RecordProgressAsync(@"D:\older.mkv", TimeSpan.FromMinutes(5), duration);
        await service.RecordProgressAsync(@"D:\finished.mkv", TimeSpan.FromMinutes(19), duration);
        await service.RecordProgressAsync(@"D:\newer.mkv", TimeSpan.FromMinutes(8), duration);

        IReadOnlyList<WatchStateDto> result = service.GetContinueWatching(10);

        // Location is normalized (case-folded) at the service boundary so the cache and the
        // case-sensitive watch_state.location column can never disagree about identity — see
        // WatchStateService.NormalizeLocation. Count, order and filtering are unaffected.
        await Assert.That(result.Count).IsEqualTo(2);
        await Assert.That(result[0].Location).IsEqualTo(@"D:\NEWER.MKV");
        await Assert.That(result[1].Location).IsEqualTo(@"D:\OLDER.MKV");
    }

    [Test]
    public async Task GetContinueWatching_LeavesOutSongs()
    {
        // A song stopped part way is not something to pick up on Home, and three of them would fill the row.
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, _) = await CreateAsync(fixture.DirectoryPath);
        var duration = TimeSpan.FromMinutes(4);

        await service.RecordProgressAsync(@"D:\Music\Relay Garden.mp3", TimeSpan.FromMinutes(1), duration);
        await service.RecordProgressAsync(@"D:\Shows\Kestrel Road - S01E03.mkv", TimeSpan.FromMinutes(1), duration);
        await service.RecordProgressAsync(@"D:\Music\Hours Orchard.flac", TimeSpan.FromMinutes(2), duration);

        IReadOnlyList<WatchStateDto> result = service.GetContinueWatching(10);

        await Assert.That(result.Count).IsEqualTo(1);
        await Assert.That(result[0].Location).IsEqualTo(@"D:\SHOWS\KESTREL ROAD - S01E03.MKV");
    }

    [Test]
    public async Task GetContinueWatching_RespectsTheLimit()
    {
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, _) = await CreateAsync(fixture.DirectoryPath);
        var duration = TimeSpan.FromMinutes(20);

        for (int i = 0; i < 10; i++)
        {
            await service.RecordProgressAsync($@"D:\ep{i}.mkv", TimeSpan.FromMinutes(5), duration);
        }

        await Assert.That(service.GetContinueWatching(3).Count).IsEqualTo(3);
    }

    [Test]
    public async Task IsWatched_ReturnsFalseForUnknownLocation()
    {
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, _) = await CreateAsync(fixture.DirectoryPath);

        await Assert.That(service.IsWatched(@"D:\never-seen.mkv")).IsFalse();
        await Assert.That(service.GetProgress(@"D:\never-seen.mkv")).IsEqualTo(0d);
    }

    [Test]
    public async Task IsWatched_IsCaseInsensitiveForLocation()
    {
        // watch_state.location is a case-sensitive SQLite TEXT PRIMARY KEY while the in-memory
        // cache is case-insensitive; the service must normalize so the two never disagree about
        // whether a path recorded in one casing is the same item queried in another.
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, _) = await CreateAsync(fixture.DirectoryPath);

        await service.RecordProgressAsync(@"D:\Ep6.mkv", TimeSpan.FromMinutes(19), TimeSpan.FromMinutes(20));

        await Assert.That(service.IsWatched(@"d:\ep6.mkv")).IsTrue();
    }

    [Test]
    public async Task RecordProgressAsync_CaseVariantLocationsProduceExactlyOneRow()
    {
        using var fixture = new TestDirectoryFixture();
        (WatchStateService service, DatabaseService db) = await CreateAsync(fixture.DirectoryPath);

        await service.RecordProgressAsync(@"D:\Ep7.mkv", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20));
        await service.RecordProgressAsync(@"d:\EP7.mkv", TimeSpan.FromMinutes(8), TimeSpan.FromMinutes(20));

        List<WatchStateDto> rows = await db.ListWatchStateAsync();

        await Assert.That(rows.Count).IsEqualTo(1);
    }
}
