using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;

namespace Screenbox.Core.Tests.Database;

public sealed class FolderMetadataTests
{
    private static async Task<DatabaseService> CreateServiceAsync(string dir)
    {
        var db = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = dir };
        await db.InitializeAsync();
        return db;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using SqliteCommand cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static SqliteConnection OpenRaw(string dir)
    {
        var connection = new SqliteConnection($"Data Source={Path.Combine(dir, "screenbox.db")}");
        connection.Open();
        return connection;
    }

    [Test]
    public async Task LoadFolderMetadataAsync_ReturnsNullForUnknownPath()
    {
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);

        FolderMetadataDto? loaded = await db.LoadFolderMetadataAsync(@"D:\does\not\exist");

        await Assert.That(loaded).IsNull();
    }

    [Test]
    public async Task FolderMetadata_SurvivesReinitialization()
    {
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        await db.SetFolderCustomTitleAsync(@"D:\Media\Anime\Gachiakuta", "Gachiakuta");

        // A second service over the same folder simulates an app restart.
        DatabaseService db2 = await CreateServiceAsync(fixture.DirectoryPath);
        FolderMetadataDto? loaded = await db2.LoadFolderMetadataAsync(@"D:\Media\Anime\Gachiakuta");

        await Assert.That(loaded).IsNotNull();
        await Assert.That(loaded!.CustomTitle).IsEqualTo("Gachiakuta");
    }

    [Test]
    public async Task FolderMetadata_SurvivesAdditiveSchemaMigration()
    {
        // The load-bearing property of the whole feature: adding a column in a later build must
        // migrate the table, not drop it. Custom titles and manual poster choices cannot be
        // reconstructed from anything else, so losing them is permanent data loss.
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        await db.SetFolderCustomTitleAsync(@"D:\Media\Anime\Frieren", "Frieren: Beyond Journey's End");
        await db.SetFolderPosterAsync(@"D:\Media\Anime\Frieren", "m_beefcafe_1a2b.jpg", PosterSource.Manual);
        await db.SetFolderProviderPinAsync(@"D:\Media\Anime\Frieren", "anilist:154587");

        // Roll the stored table back to an older shape that predates provider_pin and sort_order,
        // keeping the row. Re-initialising must then add those columns around the existing data.
        using (SqliteConnection connection = OpenRaw(fixture.DirectoryPath))
        {
            Execute(connection, "ALTER TABLE folder_metadata DROP COLUMN provider_pin;");
            Execute(connection, "ALTER TABLE folder_metadata DROP COLUMN sort_order;");
        }

        DatabaseService migrated = await CreateServiceAsync(fixture.DirectoryPath);
        FolderMetadataDto? loaded = await migrated.LoadFolderMetadataAsync(@"D:\Media\Anime\Frieren");

        await Assert.That(loaded).IsNotNull()
            .Because("An added column must migrate folder_metadata in place, never drop it.");
        await Assert.That(loaded!.CustomTitle).IsEqualTo("Frieren: Beyond Journey's End");
        await Assert.That(loaded.PosterFile).IsEqualTo("m_beefcafe_1a2b.jpg");
        await Assert.That(loaded.PosterSource).IsEqualTo(PosterSource.Manual);
        // The re-added columns hold no value for a row written before they existed.
        await Assert.That(loaded.ProviderPin).IsNull();
        await Assert.That(loaded.SortOrder).IsNull();
    }

    [Test]
    public async Task FolderMetadata_SurvivesNonAdditiveSchemaDrift()
    {
        // Drift that ALTER TABLE ADD COLUMN cannot express (here, a column the current build knows
        // nothing about) still has to preserve the rows by copying them into the new shape.
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        await db.SetFolderCustomTitleAsync(@"D:\Media\Anime\Gachiakuta", "Gachiakuta");
        await db.SetFolderPosterAsync(@"D:\Media\Anime\Gachiakuta", "m_0badf00d_2c3d.png", PosterSource.Manual);

        using (SqliteConnection connection = OpenRaw(fixture.DirectoryPath))
        {
            // Nothing in the app writes sort_order yet, so it is seeded directly.
            Execute(connection, @"UPDATE folder_metadata SET sort_order = 2 WHERE path = 'D:\Media\Anime\Gachiakuta';");
            Execute(connection, "ALTER TABLE folder_metadata ADD COLUMN retired_column TEXT;");
        }

        DatabaseService migrated = await CreateServiceAsync(fixture.DirectoryPath);
        FolderMetadataDto? loaded = await migrated.LoadFolderMetadataAsync(@"D:\Media\Anime\Gachiakuta");

        await Assert.That(loaded).IsNotNull()
            .Because("Unsupported drift must rebuild the table from the existing rows, not drop them.");
        await Assert.That(loaded!.CustomTitle).IsEqualTo("Gachiakuta");
        await Assert.That(loaded.PosterFile).IsEqualTo("m_0badf00d_2c3d.png");
        await Assert.That(loaded.PosterSource).IsEqualTo(PosterSource.Manual);
        await Assert.That(loaded.SortOrder).IsEqualTo(2);

        // The rebuild must leave the table on the expected shape, with no staging table behind.
        using SqliteConnection verify = OpenRaw(fixture.DirectoryPath);
        using SqliteCommand cmd = verify.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='folder_metadata_migrating';";
        await Assert.That((long)(cmd.ExecuteScalar() ?? 0L)).IsEqualTo(0L);
    }

    [Test]
    public async Task SetFolderPosterAsync_PreservesTheCustomTitleAndReportsTheSupersededFile()
    {
        // The artwork writer and the title editor share one row. A full-row write built from a
        // stale read used to blank whichever column the other side had just set.
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        const string path = @"D:\Media\Anime\Ranma";

        await db.SetFolderCustomTitleAsync(path, "Ranma 1/2");
        string? supersededOnFirstWrite = await db.SetFolderPosterAsync(path, "g_1111_aa.jpg", PosterSource.AutoFrame);
        string? supersededOnSecondWrite = await db.SetFolderPosterAsync(path, "m_1111_bb.png", PosterSource.Manual);

        await Assert.That(supersededOnFirstWrite).IsNull().Because("There was no poster to replace.");
        await Assert.That(supersededOnSecondWrite).IsEqualTo("g_1111_aa.jpg")
            .Because("The caller has to know which file to delete so replaced artwork is not orphaned.");

        FolderMetadataDto? loaded = await db.LoadFolderMetadataAsync(path);
        await Assert.That(loaded!.CustomTitle).IsEqualTo("Ranma 1/2");
        await Assert.That(loaded.PosterFile).IsEqualTo("m_1111_bb.png");
        await Assert.That(loaded.PosterSource).IsEqualTo(PosterSource.Manual);
    }

    [Test]
    public async Task SetFolderPosterAsync_KeepsAWebAddressUntilALocalPosterReplacesIt()
    {
        // Discord can only show a poster it can fetch, so the address must never outlive its poster.
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        const string path = @"D:\Media\Anime\Lantern Hours";

        await db.SetFolderPosterAsync(path, "g_5555_aa.jpg", PosterSource.Scraped, "https://img.example/lantern.jpg");
        FolderMetadataDto? scraped = await db.LoadFolderMetadataAsync(path);
        await db.SetFolderPosterAsync(path, "m_5555_bb.png", PosterSource.Manual);
        FolderMetadataDto? local = await db.LoadFolderMetadataAsync(path);

        await Assert.That(scraped!.PosterUrl).IsEqualTo("https://img.example/lantern.jpg");
        await Assert.That(local!.PosterUrl).IsNull();
    }

    [Test]
    public async Task ClearManualFolderPosterAsync_ClearsThePostersWebAddress()
    {
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        const string path = @"D:\Media\Anime\Lantern Hours";
        await db.SetFolderPosterAsync(path, "m_6666_aa.jpg", PosterSource.Manual, "https://img.example/pasted.jpg");

        await db.ClearManualFolderPosterAsync(path);

        FolderMetadataDto? row = await db.LoadFolderMetadataAsync(path);
        await Assert.That(row!.PosterUrl).IsNull();
    }

    [Test]
    public async Task FolderMetadata_GainsPosterUrlWithoutLosingRows()
    {
        // A database from before poster_url existed: the column is added in place, around the user's own titles.
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        await db.SetFolderCustomTitleAsync(@"D:\Media\Anime\Lantern Hours", "The Lantern Hours");
        await db.SetFolderPosterAsync(@"D:\Media\Anime\Lantern Hours", "m_7777_aa.jpg", PosterSource.Manual, "https://img.example/lantern.jpg");
        using (SqliteConnection connection = OpenRaw(fixture.DirectoryPath))
        {
            Execute(connection, "ALTER TABLE folder_metadata DROP COLUMN poster_url;");
        }

        DatabaseService migrated = await CreateServiceAsync(fixture.DirectoryPath);
        FolderMetadataDto? loaded = await migrated.LoadFolderMetadataAsync(@"D:\Media\Anime\Lantern Hours");

        await Assert.That(loaded).IsNotNull();
        await Assert.That(loaded!.CustomTitle).IsEqualTo("The Lantern Hours");
        await Assert.That(loaded.PosterFile).IsEqualTo("m_7777_aa.jpg");
        await Assert.That(loaded.PosterUrl).IsNull();
    }

    [Test]
    public async Task SetFolderCustomTitleAsync_PreservesThePosterColumns()
    {
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        const string path = @"D:\Media\Anime\Kaiju No 8";

        await db.SetFolderPosterAsync(path, "m_2222_cc.jpg", PosterSource.Manual);
        await db.SetFolderCustomTitleAsync(path, "Kaiju No. 8");

        FolderMetadataDto? loaded = await db.LoadFolderMetadataAsync(path);
        await Assert.That(loaded!.PosterFile).IsEqualTo("m_2222_cc.jpg");
        await Assert.That(loaded.PosterSource).IsEqualTo(PosterSource.Manual);
        await Assert.That(loaded.CustomTitle).IsEqualTo("Kaiju No. 8");

        // Clearing the title back to the folder name must not take the poster with it.
        await db.SetFolderCustomTitleAsync(path, null);
        FolderMetadataDto? cleared = await db.LoadFolderMetadataAsync(path);
        await Assert.That(cleared!.CustomTitle).IsNull();
        await Assert.That(cleared.PosterFile).IsEqualTo("m_2222_cc.jpg");
    }

    // ------------------------------------------------------------------
    // ClearManualFolderPosterAsync: how a user takes back a poster they once chose. Every assertion
    // is made on the persisted row, since it is the row - not any reader - that decides which
    // artwork a folder can ever have again.
    // ------------------------------------------------------------------

    [Test]
    public async Task ClearManualFolderPosterAsync_ManualPoster_ClearsTheRowAndReturnsTheFile()
    {
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        const string path = @"D:\Media\Anime\Dan Da Dan";
        await db.SetFolderPosterAsync(path, "m_aaaa_01.jpg", PosterSource.Manual);

        string? removed = await db.ClearManualFolderPosterAsync(path);

        await Assert.That(removed).IsEqualTo("m_aaaa_01.jpg")
            .Because("The caller deletes the artwork file, so it must be told which one.");
        FolderMetadataDto? row = await db.LoadFolderMetadataAsync(path);
        await Assert.That(row).IsNotNull();
        await Assert.That(row!.PosterFile).IsNull();
        await Assert.That(row.PosterSource).IsEqualTo(PosterSource.None);
    }

    [Test]
    public async Task ClearManualFolderPosterAsync_TouchesNoColumnOtherThanThePoster()
    {
        // The custom title shares the row with the poster. Removing the image must not rename the
        // folder back, and a row rewritten whole from stale values would also lose the pin and order.
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        const string path = @"D:\Media\Anime\Frieren";
        await db.SetFolderCustomTitleAsync(path, "Frieren: Beyond Journey's End");
        await db.SetFolderPosterAsync(path, "m_bbbb_02.png", PosterSource.Manual);
        await db.SetFolderProviderPinAsync(path, "anilist:154587");
        using (SqliteConnection connection = OpenRaw(fixture.DirectoryPath))
        {
            // Nothing in the app writes sort_order yet, so it is seeded directly.
            Execute(connection, @"UPDATE folder_metadata SET sort_order = 7 WHERE path = 'D:\Media\Anime\Frieren';");
        }

        await db.ClearManualFolderPosterAsync(path);

        FolderMetadataDto? row = await db.LoadFolderMetadataAsync(path);
        await Assert.That(row).IsNotNull();
        await Assert.That(row!.CustomTitle).IsEqualTo("Frieren: Beyond Journey's End");
        await Assert.That(row.ProviderPin).IsEqualTo("anilist:154587");
        await Assert.That(row.SortOrder).IsEqualTo(7);
        await Assert.That(row.PosterFile).IsNull();
        await Assert.That(row.PosterSource).IsEqualTo(PosterSource.None);
    }

    [Test]
    public async Task ClearManualFolderPosterAsync_NeverClearsAPosterThatIsNotManual()
    {
        // Automatic, convention and online artwork are not the user's to remove. Clearing them
        // would also orphan nothing and fix nothing: the next resolve simply recreates them.
        foreach (PosterSource source in new[] { PosterSource.AutoFrame, PosterSource.Convention, PosterSource.Scraped })
        {
            using var fixture = new TestDirectoryFixture();
            DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
            const string path = @"D:\Media\Anime\Gachiakuta";
            await db.SetFolderCustomTitleAsync(path, "Gachiakuta");
            await db.SetFolderPosterAsync(path, "g_cccc_03.jpg", source);

            string? removed = await db.ClearManualFolderPosterAsync(path);

            await Assert.That(removed).IsNull().Because($"A {source} poster is not a manual one.");
            FolderMetadataDto? row = await db.LoadFolderMetadataAsync(path);
            await Assert.That(row!.PosterFile).IsEqualTo("g_cccc_03.jpg");
            await Assert.That(row.PosterSource).IsEqualTo(source);
            await Assert.That(row.CustomTitle).IsEqualTo("Gachiakuta");
        }
    }

    [Test]
    public async Task ClearManualFolderPosterAsync_FolderWithNoRow_ReturnsNullAndCreatesNone()
    {
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);

        string? removed = await db.ClearManualFolderPosterAsync(@"D:\Media\Anime\Unknown");

        await Assert.That(removed).IsNull();
        await Assert.That(await db.LoadFolderMetadataAsync(@"D:\Media\Anime\Unknown")).IsNull();
    }

    [Test]
    public async Task ClearManualFolderPosterAsync_PosterReplacedWhileItWaits_LeavesTheNewPosterAlone()
    {
        // The guarantee is "only if the poster is STILL Manual", not "was Manual when we looked". A
        // scrape can land a poster after the user opens the dialog, so the check has to be made in the
        // same transaction as the clear. Another connection holds the write lock and replaces the
        // poster; the clear is started while it is held, and so can only run after that commit. A
        // clear that read the row first, or wrote unconditionally afterwards, wipes the new poster.
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        const string path = @"D:\Media\Anime\Suzume";
        await db.SetFolderPosterAsync(path, "m_dddd_04.jpg", PosterSource.Manual);

        using SqliteConnection other = OpenRaw(fixture.DirectoryPath);
        using SqliteTransaction replacing = other.BeginTransaction(deferred: false);
        using (SqliteCommand replace = other.CreateCommand())
        {
            replace.Transaction = replacing;
            replace.CommandText =
                "UPDATE folder_metadata SET poster_file = 'g_eeee_05.jpg', poster_source = 4 WHERE path = @path;";
            replace.Parameters.AddWithValue("@path", path);
            replace.ExecuteNonQuery();
        }

        // Task.Run: the database service does its SQLite work inline, so starting the clear from this
        // thread would block here, holding the lock it is waiting for, until the timeout.
        Task<string?> clear = Task.Run(() => db.ClearManualFolderPosterAsync(path));
        await Task.Delay(300);
        replacing.Commit();
        string? removed = await clear;

        await Assert.That(removed).IsNull()
            .Because("By the time the clear ran, the poster was no longer a manual one.");
        FolderMetadataDto? row = await db.LoadFolderMetadataAsync(path);
        await Assert.That(row!.PosterFile).IsEqualTo("g_eeee_05.jpg");
        await Assert.That(row.PosterSource).IsEqualTo(PosterSource.Scraped);
    }

    [Test]
    public async Task ListFolderMetadataAsync_ReturnsEveryStoredRow()
    {
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        await db.SetFolderCustomTitleAsync(@"D:\Media\A", "A");
        await db.SetFolderPosterAsync(@"D:\Media\B", "g_3333_dd.jpg", PosterSource.AutoFrame);

        List<FolderMetadataDto> rows = await db.ListFolderMetadataAsync();

        await Assert.That(rows.Count).IsEqualTo(2);
        await Assert.That(rows.Any(r => r.Path == @"D:\Media\A" && r.CustomTitle == "A")).IsTrue();
        await Assert.That(rows.Any(r => r.Path == @"D:\Media\B" && r.PosterFile == "g_3333_dd.jpg")).IsTrue();
    }

    [Test]
    public async Task DeleteFolderMetadataAsync_RemovesTheRecord()
    {
        using var fixture = new TestDirectoryFixture();
        DatabaseService db = await CreateServiceAsync(fixture.DirectoryPath);
        const string path = @"D:\Media\Anime\Suzume";
        await db.SetFolderCustomTitleAsync(path, "Suzume");

        await db.DeleteFolderMetadataAsync(path);

        await Assert.That(await db.LoadFolderMetadataAsync(path)).IsNull();
    }
}
