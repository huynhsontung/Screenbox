using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public sealed class Mp4ClipWriterTests
{
    private const ulong Video = 1, Audio = 2, Srt = 3;

    private static byte[][] VideoTrack(string codec) =>
    [
        Ebml.Uint(0xD7, Video), Ebml.Uint(0x83, 1), Ebml.String(0x86, codec), Ebml.Binary(0x63A2, [1, 0x64, 0, 0x28, 0xFF]),
        Ebml.Uint(0x23E383, 100_000_000),
        Ebml.Element(0xE0, Ebml.Uint(0xB0, 1440), Ebml.Uint(0xBA, 1080), Ebml.Uint(0x54B0, 1920), Ebml.Uint(0x54BA, 1080)),
    ];

    private static byte[][] AudioTrack(string codec) =>
    [
        Ebml.Uint(0xD7, Audio), Ebml.Uint(0x83, 2), Ebml.String(0x86, codec), Ebml.Binary(0x63A2, [0x11, 0x90]), Ebml.String(0x22B59C, "jpn"),
        Ebml.Element(0xE1, Ebml.Binary(0xB5, [0x47, 0x3B, 0x80, 0x00]), Ebml.Uint(0x9F, 2)),
    ];

    /// <summary>
    /// Ten seconds: a keyframe every two seconds, a frame every 100 ms on video and audio, and an SRT line every second
    /// lasting 900 ms. Payloads name their track and time.
    /// </summary>
    private static MemoryStream Source(string videoCodec = "V_MPEG4/ISO/AVC", string audioCodec = "A_AAC")
    {
        MatroskaTestFile file = new MatroskaTestFile()
            .AddRawTrack(VideoTrack(videoCodec))
            .AddRawTrack(AudioTrack(audioCodec))
            .AddTrack(Srt, "S_TEXT/UTF8", isDefault: false);
        for (int cluster = 0; cluster < 5; cluster++)
        {
            List<byte[]> blocks = [];
            for (int i = 0; i < 20; i++)
            {
                short offset = (short)(i * 100);
                long time = cluster * 2000 + offset;
                blocks.Add(MatroskaTestFile.SimpleBlock(Video, offset, $"v{time}", flags: (byte)(i == 0 ? 0x80 : 0x00)));
                blocks.Add(MatroskaTestFile.SimpleBlock(Audio, offset, $"a{time}"));
                if (i % 10 == 0) blocks.Add(MatroskaTestFile.BlockGroup(Srt, offset, $"<i>srt{time}</i>", 900));
            }

            file.AddCluster((ulong)(cluster * 2000), [.. blocks]);
        }

        return file.BuildStream();
    }

    private static byte[] Mp4(MemoryStream source, double markIn, double markOut, out ClipOutcome outcome, ulong? audio = Audio, ulong? subtitle = Srt)
    {
        using MemoryStream clip = new();
        outcome = MatroskaClipWriter.WriteMp4(source, clip, TimeSpan.FromSeconds(markIn), TimeSpan.FromSeconds(markOut), audio, subtitle);
        return clip.ToArray();
    }

    private static string[] Text(byte[] mp4, int track) => [.. Mp4Boxes.Samples(mp4, track).Select(s => Encoding.UTF8.GetString(s))];

    [Test]
    public async Task WriteMp4_CopiesTheSameFramesFromTheKeyframeToMarkOut()
    {
        byte[] mp4 = Mp4(Source(), 5.3, 7, out ClipOutcome outcome);

        await Assert.That(outcome).IsEqualTo(ClipOutcome.Saved);
        await Assert.That(Text(mp4, 1)).IsEquivalentTo(Enumerable.Range(40, 30).Select(i => $"v{i * 100}").ToArray());
        await Assert.That(Mp4Boxes.Durations(mp4, 1).Distinct().ToArray()).IsEquivalentTo(new long[] { 100_000 });
        await Assert.That(Mp4Boxes.Sync(mp4, 1)).IsEquivalentTo(new uint[] { 1, 21 });
        await Assert.That(Text(mp4, 2)).IsEquivalentTo(Enumerable.Range(40, 30).Select(i => $"a{i * 100}").ToArray());
        await Assert.That(Mp4Boxes.Handler(mp4, 3)).IsEqualTo("sbtl");
        string[] text = [.. Mp4Boxes.Samples(mp4, 3).Select(s => Encoding.UTF8.GetString(s, 2, s.Length - 2))];
        await Assert.That(text).IsEquivalentTo(new[] { "srt4000", "", "srt5000", "", "srt6000" });
        await Assert.That(Mp4Boxes.Durations(mp4, 3)).IsEquivalentTo(new long[] { 900_000, 100_000, 900_000, 100_000, 900_000 });
    }

    [Test]
    public async Task WriteMp4_KeepsAStretchedPicturesShape_AndTheLanguage()
    {
        byte[] mp4 = Mp4(Source(), 0, 1, out _);

        (int start, int end) = Mp4Boxes.Find(mp4, 1, "mdia", "minf", "stbl", "stsd");
        int pasp = mp4.AsSpan(start, end - start).IndexOf("pasp"u8);
        await Assert.That(pasp).IsGreaterThan(0);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(mp4.AsSpan(start + pasp + 4))).IsEqualTo(4u);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(mp4.AsSpan(start + pasp + 8))).IsEqualTo(3u);
        (int tkhd, _) = Mp4Boxes.Find(mp4, 1, "tkhd");
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(mp4.AsSpan(tkhd + 88)) >> 16).IsEqualTo(1920u);
        (int mdhd, _) = Mp4Boxes.Find(mp4, 2, "mdia", "mdhd");
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(mp4.AsSpan(mdhd + 32))).IsEqualTo(Mp4Writer.PackLanguage("jpn"));
    }

    [Test]
    public async Task WriteMp4_GivesDecodeTimesInOrder_AndOffsetsToWhenEachFrameIsShown()
    {
        MatroskaTestFile file = new MatroskaTestFile().AddRawTrack(VideoTrack("V_MPEG4/ISO/AVC"));
        short[] shown = [0, 300, 100, 200];
        file.AddCluster(0, [.. shown.Select((t, i) => MatroskaTestFile.SimpleBlock(Video, t, $"v{t}", flags: (byte)(i == 0 ? 0x80 : 0)))]);
        byte[] mp4 = Mp4(file.BuildStream(), 0, 1, out ClipOutcome outcome, null, null);

        await Assert.That(outcome).IsEqualTo(ClipOutcome.Saved);
        await Assert.That(Text(mp4, 1)).IsEquivalentTo(new[] { "v0", "v300", "v100", "v200" });
        await Assert.That(Mp4Boxes.Composition(mp4, 1)).IsEquivalentTo(new long[] { 100_000, 300_000, 0, 0 });
        (int elst, _) = Mp4Boxes.Find(mp4, 1, "edts", "elst");
        await Assert.That((long)BinaryPrimitives.ReadUInt64BigEndian(mp4.AsSpan(elst + 16))).IsEqualTo(100_000L);
    }

    [Test]
    public async Task WriteMp4_SplitsLacedAudioIntoFrames()
    {
        MatroskaTestFile file = new MatroskaTestFile().AddRawTrack(VideoTrack("V_MPEG4/ISO/AVC")).AddRawTrack(AudioTrack("A_AAC"));
        file.AddCluster(0,
            MatroskaTestFile.SimpleBlock(Video, 0, "v0"),
            MatroskaTestFile.SimpleBlock(Audio, 0, [2, 1, 2, .. "abbccc"u8], flags: 0x82),
            MatroskaTestFile.SimpleBlock(Audio, 100, [2, 0x81, 0xC0, .. "deefff"u8], flags: 0x86),
            MatroskaTestFile.SimpleBlock(Video, 500, "v500", flags: 0));
        byte[] mp4 = Mp4(file.BuildStream(), 0, 1, out ClipOutcome outcome, Audio, null);

        await Assert.That(outcome).IsEqualTo(ClipOutcome.Saved);
        await Assert.That(Text(mp4, 2)).IsEquivalentTo(new[] { "a", "bb", "ccc", "d", "ee", "fff" });
    }

    [Test]
    public async Task WriteMp4_SaysWhenACodecHasNoMp4Form()
    {
        Mp4(Source(videoCodec: "V_VP9"), 0, 1, out ClipOutcome video);
        Mp4(Source(audioCodec: "A_DTS"), 0, 1, out ClipOutcome audio);

        await Assert.That(video).IsEqualTo(ClipOutcome.CannotConvert);
        await Assert.That(audio).IsEqualTo(ClipOutcome.CannotConvert);
    }

    [Test]
    public async Task Mp4Source_SnapsToTheKeyframe_AndCopiesTheSameFrames()
    {
        using MemoryStream mp4 = new(Mp4(Source(), 0, 10, out _));
        using MemoryStream clip = new();

        await Assert.That(Mp4ClipWriter.FindStart(mp4, TimeSpan.FromSeconds(5.3))).IsEqualTo(TimeSpan.FromSeconds(4));
        ClipOutcome outcome = Mp4ClipWriter.Write(mp4, clip, TimeSpan.FromSeconds(5.3), TimeSpan.FromSeconds(7), 0);

        await Assert.That(outcome).IsEqualTo(ClipOutcome.Saved);
        byte[] bytes = clip.ToArray();
        await Assert.That(Text(bytes, 1)).IsEquivalentTo(Enumerable.Range(40, 30).Select(i => $"v{i * 100}").ToArray());
        await Assert.That(Text(bytes, 2)).IsEquivalentTo(Enumerable.Range(40, 30).Select(i => $"a{i * 100}").ToArray());
        await Assert.That(Mp4Boxes.Sync(bytes, 1)).IsEquivalentTo(new uint[] { 1, 21 });
    }

    [Test]
    public async Task AMarkInAHairBeforeAKeyframe_StartsAtThatKeyframe_NotTheOneBefore()
    {
        // A snapped mark in comes back through TimeSpan a tick early; the clip must not start a whole GOP earlier.
        TimeSpan hairBefore = TimeSpan.FromSeconds(4) - TimeSpan.FromTicks(1);
        using MemoryStream mp4 = new(Mp4(Source(), 0, 10, out _));
        using MemoryStream clip = new();

        await Assert.That(Mp4ClipWriter.FindStart(mp4, hairBefore)).IsEqualTo(TimeSpan.FromSeconds(4));
        await Assert.That(Mp4ClipWriter.Write(mp4, clip, hairBefore, TimeSpan.FromSeconds(5), 0)).IsEqualTo(ClipOutcome.Saved);
        await Assert.That(Text(clip.ToArray(), 1)[0]).IsEqualTo("v4000");
        await Assert.That(MatroskaClipWriter.FindStart(Source(), hairBefore)).IsEqualTo(TimeSpan.FromSeconds(4));
        await Assert.That(Text(Mp4(Source(), hairBefore.TotalSeconds, 5, out _), 1)[0]).IsEqualTo("v4000");
    }

    private static byte[] HvcC(params int[] types) =>
        [.. new byte[22], (byte)types.Length, .. types.SelectMany(t => new byte[] { (byte)(0x80 | t), 0, 1, 0, 2, 0xAA, 0xBB })];

    [Test]
    public async Task HevcIsLabelledHvc1_OnlyWhenItsConfigurationHasEveryParameterSet()
    {
        await Assert.That(Mp4Writer.HasParameterSets(HvcC(32, 33, 34))).IsTrue();
        await Assert.That(Mp4Writer.HasParameterSets(HvcC(33, 34))).IsFalse();
        await Assert.That(Mp4Writer.HasParameterSets([1, 2, 3])).IsFalse();

        byte[] entry = Mp4Writer.VisualEntry("hev1", 640, 360, Mp4Writer.Box("hvcC", HvcC(32, 33, 34)));
        await Assert.That(Encoding.ASCII.GetString(Mp4Writer.RetagHevc(entry), 4, 4)).IsEqualTo("hvc1");
        byte[] partial = Mp4Writer.VisualEntry("hev1", 640, 360, Mp4Writer.Box("hvcC", HvcC(33, 34)));
        await Assert.That(Encoding.ASCII.GetString(Mp4Writer.RetagHevc(partial), 4, 4)).IsEqualTo("hev1");
    }

    [Test]
    public async Task DolbyAndDtsAreNamed_OtherAudioIsNot()
    {
        await Assert.That(ClipTracks.LimitedAudioName("ec-3")).IsEqualTo("Dolby");
        await Assert.That(ClipTracks.LimitedAudioName("A_EAC3")).IsEqualTo("Dolby");
        await Assert.That(ClipTracks.LimitedAudioName("A_TRUEHD")).IsEqualTo("Dolby");
        await Assert.That(ClipTracks.LimitedAudioName("A_DTS/MA")).IsEqualTo("DTS");
        await Assert.That(ClipTracks.LimitedAudioName("dtsl")).IsEqualTo("DTS");
        await Assert.That(ClipTracks.LimitedAudioName("mp4a")).IsNull();
        await Assert.That(ClipTracks.LimitedAudioName("A_AAC")).IsNull();
        await Assert.That(ClipTracks.LimitedAudioName(null)).IsNull();
    }

    [Test]
    public async Task ReplacementAudio_SkipsThePriming_AndStartsWhereTheClipsAudioDid()
    {
        using MemoryStream m4a = new(Mp4(Source(), 0, 10, out _));
        Mp4Track? aac = Mp4ClipWriter.ReadAac(m4a, TimeSpan.FromMilliseconds(20), TimeSpan.FromSeconds(2));

        await Assert.That(aac).IsNotNull();
        await Assert.That(aac!.LeadIn).IsEqualTo(20L);
        await Assert.That(aac.MediaTime).IsEqualTo(1024L * 1_000_000 / 48000);
        await Assert.That(aac.Samples.All(s => s.Data is not null)).IsTrue();
        await Assert.That(Encoding.UTF8.GetString(aac.Samples[0].Data!)).IsEqualTo("a0");
        await Assert.That((aac.Samples[^1].Dts - aac.MediaTime) / 1_000_000.0).IsLessThan(2 - 0.02);
    }

    [Test]
    public async Task Mp4Source_ThatIsNotAnMp4_IsNotSupported()
    {
        using MemoryStream clip = new();

        await Assert.That(Mp4ClipWriter.Write(Source(), clip, TimeSpan.Zero, TimeSpan.FromSeconds(1), 0)).IsEqualTo(ClipOutcome.NotSupported);
    }
}

/// <summary>Reads an MP4's sample tables, independently of the code under test.</summary>
internal static class Mp4Boxes
{
    private static IEnumerable<(string Type, int Start, int End)> Children(byte[] data, int from, int to)
    {
        for (int position = from; position + 8 <= to;)
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position));
            int header = 8;
            if (size == 1)
            {
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(position + 8));
                header = 16;
            }

            yield return (Encoding.ASCII.GetString(data, position + 4, 4), position + header, position + (int)size);
            position += (int)size;
        }
    }

    /// <summary>The body of the box at <paramref name="path"/> inside the trak numbered <paramref name="track"/>.</summary>
    public static (int Start, int End) Find(byte[] data, int track, params string[] path)
    {
        (_, int start, int end) = Children(data, 0, data.Length).Single(b => b.Type == "moov");
        (_, start, end) = Children(data, start, end).Where(b => b.Type == "trak").ElementAt(track - 1);
        foreach (string type in path) (_, start, end) = Children(data, start, end).First(b => b.Type == type);
        return (start, end);
    }

    private static (int Start, int End) Table(byte[] data, int track, string type) => Find(data, track, "mdia", "minf", "stbl", type);

    private static uint U32(byte[] data, int at) => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at));

    public static string Handler(byte[] data, int track) => Encoding.ASCII.GetString(data, Find(data, track, "mdia", "hdlr").Start + 8, 4);

    public static long[] Durations(byte[] data, int track)
    {
        (int s, _) = Table(data, track, "stts");
        List<long> durations = [];
        for (int i = 0; i < U32(data, s + 4); i++) durations.AddRange(Enumerable.Repeat((long)U32(data, s + 12 + i * 8), (int)U32(data, s + 8 + i * 8)));
        return [.. durations];
    }

    public static long[] Composition(byte[] data, int track)
    {
        (int s, _) = Table(data, track, "ctts");
        List<long> offsets = [];
        for (int i = 0; i < U32(data, s + 4); i++) offsets.AddRange(Enumerable.Repeat((long)(int)U32(data, s + 12 + i * 8), (int)U32(data, s + 8 + i * 8)));
        return [.. offsets];
    }

    public static uint[] Sync(byte[] data, int track)
    {
        (int s, _) = Table(data, track, "stss");
        return [.. Enumerable.Range(0, (int)U32(data, s + 4)).Select(i => U32(data, s + 8 + i * 4))];
    }

    public static List<byte[]> Samples(byte[] data, int track)
    {
        (int stsz, _) = Table(data, track, "stsz");
        (int stsc, _) = Table(data, track, "stsc");
        (int co64, _) = Table(data, track, "co64");
        int count = (int)U32(data, stsz + 8);
        int[] sizes = [.. Enumerable.Range(0, count).Select(i => (int)U32(data, stsz + 12 + i * 4))];
        long[] chunks = [.. Enumerable.Range(0, (int)U32(data, co64 + 4)).Select(i => (long)BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(co64 + 8 + i * 8)))];
        int runs = (int)U32(data, stsc + 4);
        List<byte[]> samples = [];
        for (int c = 0; c < chunks.Length; c++)
        {
            int perChunk = 0;
            for (int r = 0; r < runs; r++)
            {
                if (U32(data, stsc + 8 + r * 12) <= c + 1) perChunk = (int)U32(data, stsc + 12 + r * 12);
            }

            long offset = chunks[c];
            for (int k = 0; k < perChunk; k++)
            {
                int size = sizes[samples.Count];
                samples.Add(data.AsSpan((int)offset, size).ToArray());
                offset += size;
            }
        }

        return samples;
    }
}
