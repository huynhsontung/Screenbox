using System;
using System.IO;
using System.Linq;
using System.Text;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;

namespace Screenbox.Core.Tests.Helpers;

public sealed class MatroskaClipWriterTests
{
    private const ulong Video = 1, English = 2, Japanese = 3, Ass = 4, Srt = 5;
    private const uint AttachmentsId = 0x1941A469, AttachedFileId = 0x61A7, ChaptersId = 0x1043A770;

    /// <summary>
    /// Ten seconds: a keyframe every two seconds, a frame every 100 ms on video and on both audio tracks, and a subtitle
    /// line every second on both subtitle tracks. Every payload names its track and time, so a test can tell them apart.
    /// </summary>
    private static MemoryStream Source(bool unknownSizeClusters = false)
    {
        MatroskaTestFile file = new MatroskaTestFile()
            .AddTrack(Video, "V_MPEG4/ISO/AVC", type: 1, defaultDurationNs: 100_000_000)
            .AddTrack(English, "A_OPUS", type: 2, language: "eng")
            .AddTrack(Japanese, "A_OPUS", type: 2, language: "jpn")
            .AddTrack(Ass, "S_TEXT/ASS", codecPrivate: "[Script Info]", isDefault: false)
            .AddTrack(Srt, "S_TEXT/UTF8", isDefault: false)
            .AddLeading(Ebml.Element(AttachmentsId,
                Ebml.Element(AttachedFileId, Ebml.String(0x466E, "LanternSans.ttf"), Ebml.String(0x4660, "font/ttf"), Ebml.Binary(0x465C, [1, 2, 3]), Ebml.Uint(0x46AE, 7)),
                Ebml.Element(AttachedFileId, Ebml.String(0x466E, "cover.jpg"), Ebml.String(0x4660, "image/jpeg"), Ebml.Binary(0x465C, [4, 5, 6]), Ebml.Uint(0x46AE, 8))))
            .AddLeading(Ebml.Element(ChaptersId, Ebml.Element(0x45B9, Ebml.Element(0xB6, Ebml.Uint(0x73C4, 1), Ebml.Uint(0x91, 0)))));

        for (int cluster = 0; cluster < 5; cluster++)
        {
            var blocks = new System.Collections.Generic.List<byte[]>();
            for (int i = 0; i < 20; i++)
            {
                short offset = (short)(i * 100);
                long time = cluster * 2000 + offset;
                blocks.Add(MatroskaTestFile.SimpleBlock(Video, offset, $"v{time}", flags: (byte)(i == 0 ? 0x80 : 0x00)));
                blocks.Add(MatroskaTestFile.SimpleBlock(English, offset, $"en{time}"));
                blocks.Add(MatroskaTestFile.SimpleBlock(Japanese, offset, $"ja{time}"));
                if (i % 10 == 0)
                {
                    blocks.Add(MatroskaTestFile.BlockGroup(Ass, offset, $"ass{time}", 900));
                    blocks.Add(MatroskaTestFile.BlockGroup(Srt, offset, $"srt{time}", 900));
                }
            }

            if (unknownSizeClusters) file.AddUnknownSizeCluster((ulong)(cluster * 2000), [.. blocks]);
            else file.AddCluster((ulong)(cluster * 2000), [.. blocks]);
        }

        return file.BuildStream();
    }

    private static string[] Payloads(MemoryStream clip, ulong track) =>
        MatroskaSubtitleReader.ReadTrack(clip, track)?.Blocks.Select(b => Encoding.UTF8.GetString(b.Payload)).ToArray() ?? [];

    private static long[] Times(MemoryStream clip, ulong track) =>
        MatroskaSubtitleReader.ReadTrack(clip, track)?.Blocks.Select(b => b.StartNs / 1_000_000).ToArray() ?? [];

    [Test]
    public async Task FindStart_MovesBackToTheKeyframe()
    {
        await Assert.That(MatroskaClipWriter.FindStart(Source(), TimeSpan.FromSeconds(5.3))).IsEqualTo(TimeSpan.FromSeconds(4));
        await Assert.That(MatroskaClipWriter.FindStart(Source(), TimeSpan.FromSeconds(6))).IsEqualTo(TimeSpan.FromSeconds(6));
        await Assert.That(MatroskaClipWriter.FindStart(Source(), TimeSpan.Zero)).IsEqualTo(TimeSpan.Zero);
    }

    /// <summary>A clip has Cues, so this finds the keyframes through them rather than by walking the clusters.</summary>
    [Test]
    public async Task FindStart_FindsTheSameKeyframesThroughTheCues()
    {
        MemoryStream clip = new();
        MatroskaClipWriter.Write(Source(), clip, TimeSpan.Zero, TimeSpan.FromSeconds(10), English, null);

        await Assert.That(MatroskaClipWriter.FindStart(clip, TimeSpan.FromSeconds(5.3))).IsEqualTo(TimeSpan.FromSeconds(4));
        await Assert.That(MatroskaClipWriter.FindStart(clip, TimeSpan.FromSeconds(6))).IsEqualTo(TimeSpan.FromSeconds(6));
        await Assert.That(MatroskaClipWriter.FindStart(clip, TimeSpan.FromSeconds(9.9))).IsEqualTo(TimeSpan.FromSeconds(8));
        await Assert.That(MatroskaClipWriter.FindStart(clip, TimeSpan.Zero)).IsEqualTo(TimeSpan.Zero);
    }

    [Test]
    public async Task Write_CopiesEveryFrameFromTheKeyframeToMarkOut_AndStartsAtZero()
    {
        using MemoryStream clip = new();

        ClipOutcome outcome = MatroskaClipWriter.Write(Source(), clip, TimeSpan.FromSeconds(5.3), TimeSpan.FromSeconds(7), English, Ass);

        await Assert.That(outcome).IsEqualTo(ClipOutcome.Saved);
        string[] expectedVideo = [.. Enumerable.Range(40, 30).Select(i => $"v{i * 100}")];
        await Assert.That(Payloads(clip, Video)).IsEquivalentTo(expectedVideo);
        await Assert.That(Times(clip, Video)).IsEquivalentTo(Enumerable.Range(0, 30).Select(i => (long)i * 100).ToArray());
        await Assert.That(Payloads(clip, English)).IsEquivalentTo(Enumerable.Range(40, 30).Select(i => $"en{i * 100}").ToArray());
        await Assert.That(Payloads(clip, Ass)).IsEquivalentTo(["ass4000", "ass5000", "ass6000"]);
        await Assert.That(Times(clip, Ass)).IsEquivalentTo([0L, 1000L, 2000L]);
    }

    [Test]
    public async Task Write_KeepsOnlyTheChosenTracks_TheFonts_AndNoChapters()
    {
        using MemoryStream clip = new();

        MatroskaClipWriter.Write(Source(), clip, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), Japanese, Ass);

        MatroskaHeader? header = MatroskaSubtitleReader.ReadHeader(clip);
        await Assert.That(header!.Tracks.Select(t => t.Number)).IsEquivalentTo([Video, Japanese, Ass]);
        await Assert.That(header.Tracks.Single(t => t.Number == Ass).IsDefault).IsTrue();
        string bytes = Encoding.Latin1.GetString(clip.ToArray());
        await Assert.That(bytes).Contains("LanternSans.ttf");
        await Assert.That(bytes).DoesNotContain("cover.jpg");
        await Assert.That(bytes).DoesNotContain(Encoding.Latin1.GetString([0x10, 0x43, 0xA7, 0x70]));
    }

    [Test]
    public async Task Write_WithTextSubtitlesOrNone_LeavesTheFontsOut()
    {
        using MemoryStream withSrt = new();
        using MemoryStream withNone = new();

        MatroskaClipWriter.Write(Source(), withSrt, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), English, Srt);
        MatroskaClipWriter.Write(Source(), withNone, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), English, null);

        await Assert.That(Encoding.Latin1.GetString(withSrt.ToArray())).DoesNotContain("LanternSans.ttf");
        await Assert.That(MatroskaSubtitleReader.ReadHeader(withNone)!.Tracks.Select(t => t.Number)).IsEquivalentTo([Video, English]);
        await Assert.That(Payloads(withSrt, Srt)).IsEquivalentTo(["srt2000", "srt3000"]);
    }

    [Test]
    public async Task Write_FindsSubtitlesAndAudioStoredAwayFromTheirVideo()
    {
        // Subtitles muxed 20 seconds late, and audio for 2.0 s placed before the keyframe in file order.
        MemoryStream source = new MatroskaTestFile()
            .AddTrack(Video, "V_MPEG4/ISO/AVC", type: 1)
            .AddTrack(English, "A_OPUS", type: 2)
            .AddTrack(Ass, "S_TEXT/ASS", codecPrivate: "[Script Info]")
            .AddCluster(0, MatroskaTestFile.SimpleBlock(Video, 0, "v0"), MatroskaTestFile.SimpleBlock(English, 2000, "en2000"))
            .AddCluster(2000, MatroskaTestFile.SimpleBlock(Video, 0, "v2000"), MatroskaTestFile.SimpleBlock(Video, 500, "v2500", flags: 0),
                MatroskaTestFile.SimpleBlock(Video, 1000, "v3000", flags: 0))
            .AddCluster(22000, MatroskaTestFile.SimpleBlock(Video, 0, "v22000"), MatroskaTestFile.BlockGroup(Ass, -19500, "ass2500", 900))
            .BuildStream();
        using MemoryStream clip = new();

        await Assert.That(MatroskaClipWriter.Write(source, clip, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3), English, Ass)).IsEqualTo(ClipOutcome.Saved);

        await Assert.That(Payloads(clip, Video)).IsEquivalentTo(["v2000", "v2500"]);
        await Assert.That(Payloads(clip, English)).IsEquivalentTo(["en2000"]);
        await Assert.That(Payloads(clip, Ass)).IsEquivalentTo(["ass2500"]);
        await Assert.That(Times(clip, Ass)).IsEquivalentTo([500L]);

        // Stored with the video of its own time, not 20 seconds later where the source kept it.
        string bytes = Encoding.Latin1.GetString(clip.ToArray());
        await Assert.That(bytes.IndexOf("ass2500", StringComparison.Ordinal)).IsLessThan(bytes.IndexOf("v2500", StringComparison.Ordinal));
    }

    [Test]
    public async Task Write_ReportsWhatItCannotCut()
    {
        using MemoryStream clip = new();
        using MemoryStream notMatroska = new(Encoding.ASCII.GetBytes("....ftypisom, an MP4 file"));

        await Assert.That(MatroskaClipWriter.Write(notMatroska, clip, TimeSpan.Zero, TimeSpan.FromSeconds(1), null, null)).IsEqualTo(ClipOutcome.NotSupported);
        await Assert.That(MatroskaClipWriter.Write(Source(unknownSizeClusters: true), clip, TimeSpan.Zero, TimeSpan.FromSeconds(1), null, null)).IsEqualTo(ClipOutcome.CannotCut);
        await Assert.That(MatroskaClipWriter.Write(Source(), clip, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(3), null, null)).IsEqualTo(ClipOutcome.NothingInRange);
    }
}
