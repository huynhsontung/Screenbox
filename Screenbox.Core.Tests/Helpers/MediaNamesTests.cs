using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

// Every file and folder name here is invented.
public sealed class MediaNamesTests
{
    private const string Root = @"D:\Library\Videos";
    private static readonly HashSet<string> Roots = new(StringComparer.OrdinalIgnoreCase) { Root };
    private static readonly Dictionary<string, string> NoTitles = new(StringComparer.OrdinalIgnoreCase);

    [Test]
    public async Task Episode_IsShowAndNumber_WithoutTheFileName()
    {
        MediaName name = MediaNames.Describe($@"{Root}\Kestrel Road\Season 1\Kestrel Road - S01E03.mkv", Roots, NoTitles);

        await Assert.That(name.Kind).IsEqualTo(MediaNameKind.Episode);
        await Assert.That(name.Line).IsEqualTo("Kestrel Road, S1 E3");
        await Assert.That(name.EpisodeTitle).IsNull();
    }

    [Test]
    public async Task EpisodeTitle_IsKeptApartFromTheLine()
    {
        MediaName name = MediaNames.Describe(
            $@"{Root}\Lantern Hours\Season 2\Lantern Hours - S02E14 - The Quiet Signal.mkv", Roots, NoTitles);

        await Assert.That(name.Line).IsEqualTo("Lantern Hours, S2 E14");
        await Assert.That(name.EpisodeTitle).IsEqualTo("The Quiet Signal");
    }

    [Test]
    public async Task ReleaseName_LosesItsGroupTagsAndExtension()
    {
        MediaName name = MediaNames.Describe($@"{Root}\Iron Salt\[Hoshi] Iron_Salt - 01 [1080p] [DBB8D36B].mkv", Roots, NoTitles);

        await Assert.That(name.Line).IsEqualTo("Iron Salt, E1");
    }

    [Test]
    public async Task BareEpisodeFile_TakesItsShowAndSeasonFromItsFolders()
    {
        MediaName name = MediaNames.Describe($@"{Root}\Basalt Kestrel\Season 2\Episode 4.mkv", Roots, NoTitles);

        await Assert.That(name.Line).IsEqualTo("Basalt Kestrel, S2 E4");
    }

    [Test]
    public async Task CustomTitle_OfTheSeriesFolder_NamesTheShow()
    {
        Dictionary<string, string> titles = new(StringComparer.OrdinalIgnoreCase)
        {
            [$@"{Root.ToUpperInvariant()}\HARBOUR.LIGHTS.2019"] = "Harbour Lights"
        };

        MediaName name = MediaNames.Describe($@"{Root}\harbour.lights.2019\Season 1\Episode 2.mkv", Roots, titles);

        await Assert.That(name.Line).IsEqualTo("Harbour Lights, S1 E2");
    }

    [Test]
    public async Task Film_AloneInItsFolder_TakesTheFolderName()
    {
        MediaName name = MediaNames.Describe($@"{Root}\Northline\northline.2019.1080p.web.mkv", Roots, NoTitles);

        await Assert.That(name.Kind).IsEqualTo(MediaNameKind.Film);
        await Assert.That(name.Line).IsEqualTo("Northline");
    }

    [Test]
    public async Task Film_NamedByItsFile_KeepsItsReleaseYear()
    {
        // Remakes share a title, so without the year three films read the same.
        await Assert.That(MediaNames.Describe($@"{Root}\Lantern Hours (1981).mkv", Roots, NoTitles).Line).IsEqualTo("Lantern Hours (1981)");
        await Assert.That(MediaNames.Describe($@"{Root}\Lantern Hours (2013).mkv", Roots, NoTitles).Line).IsEqualTo("Lantern Hours (2013)");
        await Assert.That(MediaNames.Describe($@"{Root}\Paper.Lanterns.2016.1080p.BluRay.x264-[YTS].mkv", Roots, NoTitles).Line)
            .IsEqualTo("Paper Lanterns (2016)");
        await Assert.That(MediaNames.Describe($@"{Root}\Orbit 2049.mkv", Roots, NoTitles).Line).IsEqualTo("Orbit 2049");
    }

    [Test]
    public async Task FileOutsideTheLibrary_NeverShowsItsExtension()
    {
        MediaName name = MediaNames.Describe(@"E:\Downloads\Copper Hours - 07.mp4", Roots, NoTitles);

        await Assert.That(name.Line).IsEqualTo("Copper Hours, E7");
    }

    [Test]
    public async Task Extra_IsSeriesAndLabel()
    {
        MediaName name = MediaNames.Describe($@"{Root}\Kestrel Road\Extras\Kestrel Road - NCOP 1.mkv", Roots, NoTitles);

        await Assert.That(name.Kind).IsEqualTo(MediaNameKind.Extra);
        await Assert.That(name.Line).IsEqualTo("Kestrel Road, NCOP 1");
    }

    [Test]
    public async Task Extra_NamedForItsSeason_KeepsTheSeason()
    {
        // Each season has its own ending, and without the season the two read the same.
        await Assert.That(MediaNames.Describe($@"{Root}\Kestrel Road\Season 1\Extras\Kestrel Road - NCED.mkv", Roots, NoTitles).Line)
            .IsEqualTo("Kestrel Road, NCED");
        await Assert.That(MediaNames.Describe($@"{Root}\Kestrel Road\Season 2\Extras\[Grp]Kestrel Road 2nd Season_-_NCED_(1080p).mkv", Roots, NoTitles).Line)
            .IsEqualTo("Kestrel Road, S2 NCED");
    }

    [Test]
    public async Task Episode_NamedForItsSeason_TakesTheSeasonFromItsFolder()
    {
        // A season with a title of its own starts again at 1, so without the season every season's first episode reads "E1".
        await Assert.That(MediaNames.Describe($@"{Root}\Kestrel Road\Kestrel Road Season 2\[Grp]Kestrel Road Afterglow_-_01_(1080p).mkv", Roots, NoTitles).Line)
            .IsEqualTo("Kestrel Road, S2 E1");
        await Assert.That(MediaNames.Describe($@"{Root}\Kestrel Road\Season 3\Kestrel Road 3rd Season - 01.mkv", Roots, NoTitles).Line)
            .IsEqualTo("Kestrel Road, S3 E1");
    }

    [Test]
    public async Task Episode_NamedForTheSeries_KeepsItsCountAcrossSeasons()
    {
        await Assert.That(MediaNames.Describe($@"{Root}\Kestrel Road\Kestrel Road Season 2\Kestrel Road - 26.mkv", Roots, NoTitles).Line)
            .IsEqualTo("Kestrel Road, E26");
        await Assert.That(MediaNames.Describe($@"{Root}\Kestrel Road\Season 2\Kestrel Road - 025 - Night Market.mkv", Roots, NoTitles).Line)
            .IsEqualTo("Kestrel Road, E25");
    }
}
