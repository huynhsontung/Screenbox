using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

// Every file and folder name here is invented. The patterns are the ones a real library showed.
public sealed class DiscordActivityBuilderTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 20, 0, 0, TimeSpan.Zero);
    private static readonly DiscordActivityLabels Labels = new("Film", "Extra", "Playing", "Paused", p => "Paused at " + p, "Music", "Browsing files");
    private static readonly DiscordPlayback Playing = new(true, TimeSpan.FromMinutes(11) + TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(23));

    private static DiscordActivity Build(
        string fileName, string[]? folders = null, string? customTitle = null, string? posterUrl = null,
        DiscordPlayback? playback = null, bool showArtwork = true, bool showEpisodeTitle = true, bool inLibrary = true) =>
        DiscordActivityBuilder.Build(
            new DiscordMediaSource(fileName, folders ?? [], inLibrary, customTitle, posterUrl),
            playback ?? Playing, showArtwork, showEpisodeTitle, Labels, Now);

    [Test]
    public async Task ReleaseGroupAndTags_AreDropped()
    {
        DiscordActivity activity = Build(
            "[Grp] Lantern Hours - S01E01 (BD 1080p HEVC Opus) [Dual Audio] [64178EF5].mkv", inLibrary: false);

        await Assert.That(activity.Details).IsEqualTo("Lantern Hours, S1 E1");
    }

    [Test]
    public async Task AbsoluteNumber_HasNoSeason_AndItsTitleIsTheState()
    {
        DiscordActivity activity = Build("Paper Moon - 056 - Harbour Lights, Part 3.mkv", inLibrary: false);

        await Assert.That(activity.Details).IsEqualTo("Paper Moon, E56");
        await Assert.That(activity.State).IsEqualTo("Harbour Lights, Part 3");
    }

    [Test]
    public async Task LibraryFolder_NamesTheSeries_OverTheFileName()
    {
        DiscordActivity activity = Build("[Grp] Edge - S02E06.mkv", ["Edge Runners Story"]);

        await Assert.That(activity.Details).IsEqualTo("Edge Runners Story, S2 E6");
        await Assert.That(activity.LargeText).IsEqualTo("Edge Runners Story");
    }

    [Test]
    public async Task CustomTitle_WinsOverTheFolderName()
    {
        DiscordActivity activity = Build("[Grp] Edge - S02E06.mkv", ["Season 2", "Edge"], customTitle: "Edge Runners Story");

        await Assert.That(activity.Details).IsEqualTo("Edge Runners Story, S2 E6");
    }

    [Test]
    public async Task SceneStyleFilm_IsCleanedToItsTitleAndYear()
    {
        DiscordActivity activity = Build("Paper.Lanterns.2016.1080p.BluRay.x264-[YTS].mkv", inLibrary: false);

        await Assert.That(activity.Details).IsEqualTo("Paper Lanterns (2016)");
        await Assert.That(activity.State).IsEqualTo("Film");
    }

    [Test]
    public async Task FilmInItsOwnFolder_TakesTheFolderName()
    {
        // A film alone in a folder of the library's own is named by that folder, which the owner chose.
        DiscordActivity activity = Build("[Grp]Kami no Kaze_-_(Dual Audio_10bit_BD1080p_x265).mkv", ["Wind of the Gods"]);

        await Assert.That(activity.Details).IsEqualTo("Wind of the Gods");
        await Assert.That(activity.State).IsEqualTo("Film");
    }

    [Test]
    public async Task FilmsGroupedInAFolder_KeepTheirFileTitles()
    {
        DiscordActivity activity = Build("[Grp] Wall Story Movie 02 - Wings.mkv", ["Wall Story Movies", "Wall Story"]);

        await Assert.That(activity.Details).IsEqualTo("Wall Story Movie 02 - Wings");
    }

    [Test]
    public async Task NumberedSpecial_IsAnEpisodeOfSeasonZero()
    {
        DiscordActivity activity = Build("Blade Hunter Full Name - S00E02 - Blade Hunter Movie Night Train.mkv", ["Specials", "Blade Hunter"]);

        await Assert.That(activity.Details).IsEqualTo("Blade Hunter, S0 E2");
        await Assert.That(activity.State).IsEqualTo("Blade Hunter Movie Night Train");
    }

    [Test]
    public async Task Playing_SendsStartAndEndFromThePosition()
    {
        DiscordActivity activity = Build("Show - 01.mkv");

        long start = (Now - Playing.Position).ToUnixTimeMilliseconds();
        await Assert.That(activity.Start).IsEqualTo(start);
        await Assert.That(activity.End).IsEqualTo(start + (long)Playing.Length.TotalMilliseconds);
        await Assert.That(activity.SmallImage).IsEqualTo("play");
        await Assert.That(activity.SmallText).IsEqualTo("Playing");
    }

    [Test]
    public async Task Paused_SaysWhere_AndSendsNoTimes()
    {
        DiscordActivity activity = Build("Show - 01 - The Title.mkv", playback: Playing with { IsPlaying = false });

        await Assert.That(activity.State).IsEqualTo("Paused at 11:20");
        await Assert.That(activity.Start).IsNull();
        await Assert.That(activity.End).IsNull();
        await Assert.That(activity.SmallImage).IsEqualTo("pause");
        await Assert.That(activity.SmallText).IsEqualTo("Paused");
    }

    [Test]
    public async Task NoPosterAddress_ShowsTheScreenboxImage()
    {
        await Assert.That(Build("Show - 01.mkv").LargeImage).IsEqualTo("screenbox");
        await Assert.That(Build("Show - 01.mkv", posterUrl: "http://img.example/plain-http.jpg").LargeImage).IsEqualTo("screenbox");
    }

    [Test]
    public async Task PosterAddress_IsSentOnlyWhileShowArtworkIsOn()
    {
        const string poster = "https://img.example/poster.jpg";

        await Assert.That(Build("Show - 01.mkv", posterUrl: poster).LargeImage).IsEqualTo(poster);
        await Assert.That(Build("Show - 01.mkv", posterUrl: poster, showArtwork: false).LargeImage).IsEqualTo("screenbox");
    }

    [Test]
    public async Task EpisodeTitleOff_SendsOnlyTheShowAndNumber()
    {
        DiscordActivity activity = Build("Show - 03 - The Title.mkv", ["Show"], showEpisodeTitle: false);

        await Assert.That(activity.Details).IsEqualTo("Show, E3");
        await Assert.That(activity.State).IsNull();
    }

    [Test]
    public async Task LongName_IsTrimmedTo128Characters()
    {
        string name = new('a', 300);

        DiscordActivity activity = Build(name + ".mkv", inLibrary: false);

        await Assert.That(activity.Details.Length).IsEqualTo(128);
        await Assert.That(activity.LargeText!.Length).IsEqualTo(128);
    }

    [Test]
    public async Task JapaneseName_IsKept()
    {
        DiscordActivity activity = Build("[Grp] 月の庭 - 05 [1080p].mkv", inLibrary: false);

        await Assert.That(activity.Details).IsEqualTo("月の庭, E5");
        await Assert.That(DiscordActivityBuilder.ToJson(activity)).Contains("月の庭");
    }

    [Test]
    public async Task SeasonAndExtrasFolders_TakeTheSeriesFromTheFolderAbove()
    {
        DiscordActivity episode = Build("Show - S01E04.mkv", ["Season 1", "Show"]);
        DiscordActivity extra = Build("Creditless Ending 2.mkv", ["Extras", "Season 1", "Show"]);
        DiscordActivity opening = Build("Show - OP1 - A Song.mkv", ["Season 2", "NCOP & NCED", "Show"]);

        await Assert.That(episode.LargeText).IsEqualTo("Show");
        await Assert.That(extra.Details).IsEqualTo("Show, Creditless Ending 2");
        await Assert.That(opening.Details).IsEqualTo("Show, OP1 - A Song");
    }

    [Test]
    public async Task SeasonSuffix_IsDroppedFromTheFolderName()
    {
        DiscordActivity activity = Build("[Grp] Show - 38.mkv", ["Show Season 3", "Show"]);

        await Assert.That(activity.Details).IsEqualTo("Show, E38");
    }

    [Test]
    public async Task Extras_AreNeverNumberedAsEpisodesOfTheSeries()
    {
        DiscordActivity mini = Build("[Grp] Show Mini - S01E01.mkv", ["Extras", "Season 1", "Show"]);
        DiscordActivity trailer = Build("Show - Season 2 - Trailer 2.mkv", ["Trailers", "Show"]);
        DiscordActivity other = Build("Show - (S1) NCED - A Song.mkv", ["Other", "Show"]);

        await Assert.That(mini.Details).IsEqualTo("Show, Show Mini - S01E01");
        await Assert.That(mini.State).IsEqualTo("Extra");
        await Assert.That(trailer.Details).IsEqualTo("Show, Season 2 - Trailer 2");
        await Assert.That(trailer.State).IsEqualTo("Extra");
        await Assert.That(other.Details).IsEqualTo("Show, NCED - A Song");
    }

    [Test]
    public async Task ExtraNamedAfterAnotherSpellingOfTheSeries_DropsThatName()
    {
        DiscordActivity activity = Build("[Grp]Showname 2nd Season_-_NCED_(10bit_BD1080p_x265).mkv", ["Extras", "Season 2", "Show Name"]);

        await Assert.That(activity.Details).IsEqualTo("Show Name, S2 NCED");
    }

    [Test]
    public async Task FileWithNoNameOfItsOwn_TakesItsSeasonFromItsFolder()
    {
        DiscordActivity activity = Build("Episode 3.mkv", ["Season 2", "Show"]);

        await Assert.That(activity.Details).IsEqualTo("Show, S2 E3");
    }

    [Test]
    public async Task FileThatNamesItsShow_KeepsItsOwnNumbering()
    {
        DiscordActivity activity = Build("Show - 025 - A Title.mkv", ["Season 2", "Show"]);

        await Assert.That(activity.Details).IsEqualTo("Show, E25");
    }

    [Test]
    public async Task OutsideTheLibrary_TheFileNamesTheSeries()
    {
        DiscordActivity activity = Build("[Grp] Edge - S02E06.mkv", ["Downloads"], customTitle: "Ignored", inLibrary: false);

        await Assert.That(activity.Details).IsEqualTo("Edge, S2 E6");
    }

    [Test]
    public async Task ToCommand_WrapsTheActivityForDiscord()
    {
        string json = DiscordActivityBuilder.ToJson(Build("Show - 01.mkv", ["Show"], playback: Playing with { IsPlaying = false }));

        string set = DiscordActivityBuilder.ToCommand(json, 42, "n1");
        string clear = DiscordActivityBuilder.ToCommand(null, 42, "n2");

        await Assert.That(set).StartsWith("{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":42,\"activity\":{\"type\":3,\"details\":\"Show, E1\"");
        await Assert.That(set).EndsWith("},\"nonce\":\"n1\"}");
        await Assert.That(clear).IsEqualTo("{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":42},\"nonce\":\"n2\"}");
    }

    [Test]
    [Arguments("03. Harbour Lights [320kbps].mp3", "Harbour Lights")]
    [Arguments("Northfold - Glass Weather (Official Audio).m4a", "Northfold - Glass Weather")]
    [Arguments("1-07 Paper_Kites_(2019)_WEB_FLAC.flac", "Paper Kites")]
    [Arguments("Placeholder Choir - Lantern Song (feat. Ada Vale).ogg", "Placeholder Choir - Lantern Song (feat. Ada Vale)")]
    [Arguments("07 - Quiet Harbour (Official Music Video).mp3", "Quiet Harbour")]
    [Arguments("99 Lanterns.mp3", "99 Lanterns")]
    [Arguments("1984 - Paper Moon.mp3", "1984 - Paper Moon")]
    [Arguments("Web of Lanterns.flac", "Web of Lanterns")]
    [Arguments("Lantern Song 24-bit 96kHz.flac", "Lantern Song")]
    [Arguments("Lantern Song (24bit 44.1 kHz).flac", "Lantern Song")]
    [Arguments("[FLAC].flac", "[FLAC]")]
    public async Task CleanTrackName_DropsNumbersTagsAndFormats_AndKeepsTheTitle(string fileName, string expected)
    {
        await Assert.That(DiscordActivityBuilder.CleanTrackName(fileName)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("glass-weather-northfold.mp3", "Glass Weather", "Glass Weather")]
    [Arguments("glass-weather-northfold.mp3", "Glass Weather (Slowed)", "Glass Weather")]
    [Arguments("paper-kites-acoustic.mp3", null, "Paper Kites Acoustic")]
    [Arguments("paper-kites-acoustic.mp3", "paper-kites-acoustic", "Paper Kites Acoustic")]
    [Arguments("03-lantern-song-live.mp3", null, "Lantern Song Live")]
    [Arguments("Ada-Vale.flac", "Something Else", "Ada-Vale")]
    [Arguments("Northfold - Glass Weather (Official Audio).m4a", "Glass Weather", "Northfold - Glass Weather")]
    public async Task CleanTrackName_UsesTheTitleTagOnlyForDashNames(string fileName, string? titleTag, string expected)
    {
        await Assert.That(DiscordActivityBuilder.CleanTrackName(fileName, titleTag)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("Harbour Lights (Slowed + Reverb).mp3", "Harbour Lights")]
    [Arguments("Lantern Song (Slowed and Reverb).mp3", "Lantern Song")]
    [Arguments("harbour-lights-slowed-reverb.mp3", "Harbour Lights")]
    [Arguments("glass-weather-sped-up.mp3", "Glass Weather")]
    [Arguments("Paper Kites - Nightcore.mp3", "Paper Kites")]
    [Arguments("Paper Kites (sped up).mp3", "Paper Kites")]
    [Arguments("Lantern Song [Bass Boosted].mp3", "Lantern Song")]
    [Arguments("Lantern Song 8D Audio.mp3", "Lantern Song")]
    [Arguments("Lantern Song (Remix).mp3", "Lantern Song (Remix)")]
    [Arguments("Never Give Up.mp3", "Never Give Up")]
    [Arguments("Speed Up the Night.mp3", "Speed Up the Night")]
    [Arguments("Speed Up.mp3", "Speed Up")]
    [Arguments("Reverb.mp3", "Reverb")]
    public async Task CleanTrackName_DropsEffects_AndKeepsOtherVersions(string fileName, string expected)
    {
        await Assert.That(DiscordActivityBuilder.CleanTrackName(fileName)).IsEqualTo(expected);
    }

    [Test]
    public async Task Music_UsesTheTitleTag_ForADashName()
    {
        DiscordActivity activity = DiscordActivityBuilder.BuildMusic("glass-weather-northfold.mp3", Playing, Labels, Now, "Glass Weather");

        await Assert.That(activity.Details).IsEqualTo("Glass Weather");
    }

    [Test]
    public async Task Music_IsListening_WithTheCleanNameAndTheIcon()
    {
        DiscordActivity activity = DiscordActivityBuilder.BuildMusic("03. Harbour Lights [320kbps].mp3", Playing, Labels, Now);

        await Assert.That(activity.Type).IsEqualTo(DiscordActivityBuilder.ListeningType);
        await Assert.That(activity.Details).IsEqualTo("Harbour Lights");
        await Assert.That(activity.State).IsEqualTo("Music");
        await Assert.That(activity.LargeImage).IsEqualTo(DiscordActivityBuilder.FallbackImage);
        await Assert.That(activity.SmallImage).IsEqualTo("play");
        await Assert.That(activity.Start).IsEqualTo((Now - Playing.Position).ToUnixTimeSeconds() * 1000);
        await Assert.That(activity.End).IsEqualTo(activity.Start + (long)Playing.Length.TotalMilliseconds);
        await Assert.That(DiscordActivityBuilder.ToJson(activity)).StartsWith("{\"type\":2,");
    }

    [Test]
    public async Task PausedMusic_SaysWhere_AndStopsTheTime()
    {
        DiscordActivity activity = DiscordActivityBuilder.BuildMusic("Harbour Lights.mp3", Playing with { IsPlaying = false }, Labels, Now);

        await Assert.That(activity.State).IsEqualTo("Paused at 11:20");
        await Assert.That(activity.SmallImage).IsEqualTo("pause");
        await Assert.That(activity.Start).IsNull();
        await Assert.That(activity.End).IsNull();
    }

    [Test]
    public async Task Browsing_IsPlaying_CountsFromWhenItBegan_WithNoSmallImage()
    {
        DateTimeOffset since = Now.AddMinutes(-4).AddMilliseconds(-310);
        DiscordActivity activity = DiscordActivityBuilder.BuildBrowsing(Labels, since);
        string json = DiscordActivityBuilder.ToJson(activity);

        await Assert.That(activity.Type).IsEqualTo(DiscordActivityBuilder.PlayingType);
        await Assert.That(activity.Details).IsEqualTo("Browsing files");
        await Assert.That(activity.Start).IsEqualTo(since.ToUnixTimeSeconds() * 1000);
        await Assert.That(activity.End).IsNull();
        await Assert.That(json).StartsWith("{\"type\":0,\"details\":\"Browsing files\"");
        await Assert.That(json).DoesNotContain("small_image");
        await Assert.That(json).DoesNotContain("\"end\"");
    }

    [Test]
    public async Task Browsing_DescribedTwice_IsTheSameText()
    {
        DateTimeOffset since = Now.AddSeconds(-30);

        await Assert.That(DiscordActivityBuilder.ToJson(DiscordActivityBuilder.BuildBrowsing(Labels, since)))
            .IsEqualTo(DiscordActivityBuilder.ToJson(DiscordActivityBuilder.BuildBrowsing(Labels, since)))
            .Because("The throttle drops a repeat, so an idle app sends Browsing once.");
    }
}
