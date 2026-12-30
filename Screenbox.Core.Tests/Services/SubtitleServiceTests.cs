using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Services;

public class SubtitleServiceTests
{
    private static SubtitleService CreateService() =>
        new(new FilesService(NullLogger<FilesService>.Instance), NullLogger<SubtitleService>.Instance);

    [Test]
    public async Task MatchSubtitleFileNames_StrictSkeletonMatch_FindsMatchingSubtitlesOnly()
    {
        string[] candidates =
        [
            "Iron.Man.2008.en.srt",
            "Iron Man 2008 (1080p).fr.ass",
            "Iron.Man.2008.mp4",
            "Other.Movie.2008.srt"
        ];

        IReadOnlyList<string> matches = SubtitleService.MatchSubtitleFileNames("Iron.Man.2008.mkv", candidates);

        await Assert.That(matches.Count).IsEqualTo(2);
        await Assert.That(matches).Contains("Iron.Man.2008.en.srt");
        await Assert.That(matches).Contains("Iron Man 2008 (1080p).fr.ass");
    }

    [Test]
    public async Task MatchSubtitleFileNames_WhenStrictFails_FallsBackToPartialTokens()
    {
        string[] candidates =
        [
            "Iron.Man.en.srt",
            "Something.Else.srt"
        ];

        IReadOnlyList<string> matches = SubtitleService.MatchSubtitleFileNames("Iron.Man.2008.mkv", candidates);

        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo("Iron.Man.en.srt");
    }

    [Test]
    [Arguments("My.Hero.Academia.S01E05.mkv", "My.Hero.Academia.S01E01.srt")]
    [Arguments("My.Hero.Academia.S01E05.mkv", "My.Hero.Academia.S02E05.srt")]
    [Arguments("Show 2.mkv", "Show 12.srt")]
    [Arguments("Show 2.mkv", "Show 20.srt")]
    [Arguments("Show 2.mkv", "Show 1.srt")]
    [Arguments("Show 5話.mkv", "Show 1話.srt")]
    [Arguments("Iron.Man.2008.mkv", "Iron.Man.2.srt")]
    [Arguments("Show 00.mkv", "Show 1.srt")]
    [Arguments("Show.5.1080p.mkv", "Show.15.srt")]
    [Arguments("Show.S01E05.1080p.DDP5.1.mkv", "Show.S01E01.1080p.DDP5.1.srt")]
    [Arguments("Show.5.mkv", "Show.6.1080p.DDP5.1.srt")]
    public async Task MatchSubtitleFileNames_SubtitleOfAnotherEpisode_IsNotMatched(string source, string candidate)
    {
        IReadOnlyList<string> matches = SubtitleService.MatchSubtitleFileNames(source, [candidate]);

        await Assert.That(matches.Count).IsEqualTo(0);
    }

    [Test]
    [Arguments("My.Hero.Academia.S01E05.1080p.mkv", "My.Hero.Academia.S01E05.srt")]
    [Arguments("My.Hero.Academia.S01E05.mkv", "My Hero Academia - 05.srt")]
    [Arguments("My.Hero.Academia.S01E05.mkv", "My Hero Academia 1x05.srt")]
    [Arguments("Show 5.mkv", "Show 05.srt")]
    [Arguments("Iron.Man.1080p.mkv", "Iron.Man.2008.srt")]
    [Arguments("Iron.Man.2008.1080p.BluRay.mkv", "Iron.Man.2008.720p.DD5.1.x264.srt")]
    [Arguments("Show.5.1080p.mkv", "Show.05.srt")]
    [Arguments("Show 05.mkv", "Show 5.en.srt")]
    [Arguments("Iron.Man.2008.1080p.DDP5.1.mkv", "Iron.Man.2008.720p.AAC2.0.srt")]
    [Arguments("Iron.Man.2008.1080p.TrueHD.7.1.4.H.265.mkv", "Iron.Man.2008.720p.AC-3.5.1.H.264.srt")]
    [Arguments("Iron.Man.2008.2160p.10-bit.mkv", "Iron.Man.2008.720p.8-bit.srt")]
    public async Task MatchSubtitleFileNames_SameVideoNamedDifferently_IsMatched(string source, string candidate)
    {
        IReadOnlyList<string> matches = SubtitleService.MatchSubtitleFileNames(source, [candidate]);

        await Assert.That(matches.Count).IsEqualTo(1);
    }

    [Test]
    public async Task MatchSubtitleFileNames_OnlyOtherEpisodesMatchStrictly_FallsBackToPartialTokens()
    {
        IReadOnlyList<string> matches = SubtitleService.MatchSubtitleFileNames("Show 2.mkv", ["Show 20.srt", "Show.en.srt"]);

        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo("Show.en.srt");
    }

    [Test]
    public async Task FindPreferredSubtitleIndex_EmptyPreferencesOrEmptyTracks_ReturnsNegativeOne()
    {
        SubtitleService service = CreateService();
        SubtitleTrack[] tracks = [new("1", "English", "en")];

        await Assert.That(service.FindPreferredSubtitleIndex(Array.Empty<SubtitleTrack>(), "en")).IsEqualTo(-1);
        await Assert.That(service.FindPreferredSubtitleIndex(tracks, string.Empty)).IsEqualTo(-1);
    }

    [Test]
    public async Task FindPreferredSubtitleIndex_SingleTrackWithPreference_SelectsZero()
    {
        SubtitleService service = CreateService();
        SubtitleTrack[] tracks = [new("1", "Track 1", "ja")];

        int index = service.FindPreferredSubtitleIndex(tracks, "en,English");

        await Assert.That(index).IsEqualTo(0);
    }

    [Test]
    public async Task FindPreferredSubtitleIndex_MultipleTracks_MatchesHighestPriorityLanguage()
    {
        SubtitleService service = CreateService();
        SubtitleTrack[] tracks =
        [
            new("1", "French", "fr"),
            new("2", "Spanish", "es"),
            new("3", "English", "en")
        ];

        int index = service.FindPreferredSubtitleIndex(tracks, "es,en");

        await Assert.That(index).IsEqualTo(1);
    }
}
