using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.ViewModels;

public sealed class FindMatchViewModelTests
{
    private const string Folder = @"D:\Shows\Lantern Hours\Season 2";

    private static async Task<(FindMatchViewModel ViewModel, MetadataScrapeCoordinator Coordinator, DatabaseService Db)> CreateAsync(
        string directory, bool metadataEnabled, params MetadataMatch[] results)
    {
        var db = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = directory };
        await db.InitializeAsync();
        var settings = new LibrarySettingsContext(new MemorySettingsStorage()) { MetadataEnabled = metadataEnabled, MetadataUseAniList = true };
        var coordinator = new MetadataScrapeCoordinator(new FakeMetadataProviderFactory(new FakeMetadataProvider("anilist", results)),
            settings, db, new FakeArtworkService(), NullLogger<MetadataScrapeCoordinator>.Instance, TimeSpan.Zero);
        return (new FindMatchViewModel(coordinator, db, settings), coordinator, db);
    }

    [Test]
    public async Task Load_SearchesTheSeriesName_AndMarksTheCurrentMatch()
    {
        using var fixture = new TestDirectoryFixture();
        (FindMatchViewModel vm, MetadataScrapeCoordinator coordinator, _) = await CreateAsync(fixture.DirectoryPath, true,
            new MetadataMatch("1", "Lantern Hours", null, 2019, null), new MetadataMatch("2", "Lantern Hours", null, 2017, null));
        await coordinator.PinMatchAsync(Folder, new FoundMatch(new MetadataMatch("2", "Lantern Hours", null, 2017, null), "anilist"), default);

        await vm.LoadAsync(Folder, "Season 2");

        await Assert.That(vm.Query).IsEqualTo("Lantern Hours");
        await Assert.That(vm.IsPinned).IsTrue();
        await Assert.That(vm.Results.Count).IsEqualTo(2);
        await Assert.That(vm.Results[0].IsCurrent).IsFalse();
        await Assert.That(vm.Results[1].IsCurrent).IsTrue();
        await Assert.That(vm.HasChoice).IsFalse();
    }

    [Test]
    public async Task UseSelected_PinsIt_AndLetScansChoose_RemovesThePin()
    {
        using var fixture = new TestDirectoryFixture();
        (FindMatchViewModel vm, _, DatabaseService db) = await CreateAsync(fixture.DirectoryPath, true,
            new MetadataMatch("1", "Lantern Hours", null, 2019, null));
        await vm.LoadAsync(Folder, "Season 2");

        vm.Selected = vm.Results[0];
        await vm.UseSelectedAsync();

        await Assert.That((await db.LoadFolderMetadataAsync(Folder))?.ProviderPin).IsEqualTo("anilist:1");
        await Assert.That(vm.Changed).IsTrue();

        await vm.LetScansChooseCommand.ExecuteAsync(null);

        await Assert.That((await db.LoadFolderMetadataAsync(Folder))?.ProviderPin).IsNull();
        await Assert.That(vm.IsPinned).IsFalse();
    }

    [Test]
    public async Task NothingFound_ReadsAsNoMatches_AndMetadataOff_SearchesNothing()
    {
        using var fixture = new TestDirectoryFixture();
        (FindMatchViewModel empty, _, _) = await CreateAsync(fixture.DirectoryPath, true);
        await empty.LoadAsync(Folder, "Season 2");

        await Assert.That(empty.HasNoMatches).IsTrue();
        await Assert.That(empty.SearchedQuery).IsEqualTo("Lantern Hours");
        await Assert.That(empty.IsSearching).IsFalse();

        using var other = new TestDirectoryFixture();
        (FindMatchViewModel off, _, _) = await CreateAsync(other.DirectoryPath, false, new MetadataMatch("1", "Lantern Hours", null, null, null));
        await off.LoadAsync(Folder, "Season 2");

        await Assert.That(off.IsMetadataOff).IsTrue();
        await Assert.That(off.Results.Count).IsEqualTo(0);
        await Assert.That(off.HasNoMatches).IsFalse();
    }

    [Test]
    public async Task MetadataOnWithNoSourceTicked_SearchesNothing()
    {
        using var fixture = new TestDirectoryFixture();
        var db = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = fixture.DirectoryPath };
        await db.InitializeAsync();
        var settings = new LibrarySettingsContext(new MemorySettingsStorage()) { MetadataEnabled = true };
        var provider = new FakeMetadataProvider("anilist", [new MetadataMatch("1", "Lantern Hours", null, null, null)]);
        var coordinator = new MetadataScrapeCoordinator(new FakeMetadataProviderFactory(provider), settings, db,
            new FakeArtworkService(), NullLogger<MetadataScrapeCoordinator>.Instance, TimeSpan.Zero);
        var vm = new FindMatchViewModel(coordinator, db, settings);

        await vm.LoadAsync(Folder, "Season 2");

        await Assert.That(vm.IsMetadataOff).IsTrue();
        await Assert.That(vm.HasNoSources).IsTrue();
        await Assert.That(provider.CallCount).IsEqualTo(0);
    }
}
