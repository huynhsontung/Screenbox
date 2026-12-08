using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Screenbox.Core.Helpers;

/// <summary>One sample of an MP4 track: its bytes in the source, or its own bytes, and its timing in the track's units.</summary>
internal readonly record struct Mp4Sample(long Offset, int Size, long Dts, long CompositionOffset, bool IsSync, byte[]? Data = null);

/// <summary>A track to write: how it is described, its samples in decode order, and where it starts.</summary>
internal sealed class Mp4Track
{
    public required string Handler { get; init; }
    public required uint Timescale { get; init; }

    /// <summary>The packed ISO 639-2 language, as mdhd stores it.</summary>
    public ushort Language { get; init; } = Mp4Writer.PackLanguage("und");

    /// <summary>Width and height in 16.16 fixed point, as tkhd stores them.</summary>
    public uint Width { get; init; }

    public uint Height { get; init; }

    public byte[] Matrix { get; init; } = Mp4Writer.IdentityMatrix;

    /// <summary>The whole sample entry box, such as avc1 with its avcC.</summary>
    public required byte[] SampleEntry { get; init; }

    public List<Mp4Sample> Samples { get; } = [];

    /// <summary>The last sample's duration, in the track's units.</summary>
    public long LastDuration { get; set; }

    /// <summary>Time before the track starts, in milliseconds.</summary>
    public long LeadIn { get; set; }

    /// <summary>The media time the track's presentation starts at, in the track's units.</summary>
    public long MediaTime { get; set; }

    public long MediaDuration => Samples.Count == 0 ? 0 : Samples[^1].Dts + LastDuration;

    /// <summary>The time shown, in milliseconds.</summary>
    public long ShownDuration => Math.Max(0, (MediaDuration - MediaTime) * Mp4Writer.MovieTimescale / Timescale);
}

/// <summary>
/// Writes an MP4 file from tracks of samples: ftyp, then mdat with every sample interleaved by time, then moov.
/// Sample bytes are copied from the source unchanged.
/// </summary>
internal static class Mp4Writer
{
    public const uint MovieTimescale = 1000;

    public static readonly byte[] IdentityMatrix =
    [
        0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0x40, 0, 0, 0,
    ];

    public static ushort PackLanguage(string? code)
    {
        if (code is not { Length: 3 } || !code.All(c => c is >= 'a' and <= 'z')) code = "und";
        return (ushort)(((code[0] - 0x60) << 10) | ((code[1] - 0x60) << 5) | (code[2] - 0x60));
    }

    public static void Write(Stream source, Stream destination, IReadOnlyList<Mp4Track> tracks, CancellationToken cancellationToken)
    {
        destination.SetLength(0);
        Boxes ftyp = new();
        ftyp.Box("ftyp", () =>
        {
            ftyp.Ascii("isom");
            ftyp.U32(0x200);
            foreach (string brand in new[] { "isom", "iso2", "avc1", "mp41" }) ftyp.Ascii(brand);
        });
        destination.Write(ftyp.ToArray());

        long mdatStart = destination.Position;
        destination.Write([0, 0, 0, 1, (byte)'m', (byte)'d', (byte)'a', (byte)'t', 0, 0, 0, 0, 0, 0, 0, 0]);

        // Samples go in by time, so a player reading in order finds each track's frames together.
        List<List<(long Offset, int Count)>> chunks = tracks.Select(_ => new List<(long, int)>()).ToList();
        var order = tracks.SelectMany((track, t) => track.Samples.Select((sample, i) => (Track: t, Index: i,
                Time: (double)track.LeadIn / MovieTimescale + (double)(sample.Dts - track.MediaTime) / track.Timescale)))
            .OrderBy(s => s.Time).ThenBy(s => s.Track).ThenBy(s => s.Index);
        byte[] buffer = new byte[64 * 1024];
        int lastTrack = -1;
        foreach ((int t, int i, _) in order)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Mp4Sample sample = tracks[t].Samples[i];
            if (t != lastTrack) chunks[t].Add((destination.Position, 0));
            chunks[t][^1] = (chunks[t][^1].Offset, chunks[t][^1].Count + 1);
            lastTrack = t;
            if (sample.Data is { } data)
            {
                destination.Write(data);
                continue;
            }

            source.Position = sample.Offset;
            for (int left = sample.Size; left > 0;)
            {
                int read = source.Read(buffer, 0, Math.Min(left, buffer.Length));
                if (read <= 0) throw new EndOfStreamException("The source ended inside a sample.");
                destination.Write(buffer, 0, read);
                left -= read;
            }
        }

        long mdatEnd = destination.Position;
        Span<byte> size = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(size, mdatEnd - mdatStart);
        destination.Position = mdatStart + 8;
        destination.Write(size);
        destination.Position = mdatEnd;

        destination.Write(Moov(tracks, chunks));
        destination.Flush();
    }

    private static byte[] Moov(IReadOnlyList<Mp4Track> tracks, List<List<(long Offset, int Count)>> chunks)
    {
        Boxes b = new();
        long movieDuration = tracks.Max(t => t.LeadIn + t.ShownDuration);
        b.Box("moov", () =>
        {
            b.FullBox("mvhd", 1, 0, () =>
            {
                b.U64(0);
                b.U64(0);
                b.U32(MovieTimescale);
                b.U64((ulong)movieDuration);
                b.U32(0x00010000);
                b.U16(0x0100);
                b.Zeros(10);
                b.Bytes(IdentityMatrix);
                b.Zeros(24);
                b.U32((uint)tracks.Count + 1);
            });

            for (int t = 0; t < tracks.Count; t++)
            {
                Mp4Track track = tracks[t];
                b.Box("trak", () =>
                {
                    b.FullBox("tkhd", 1, 3, () =>
                    {
                        b.U64(0);
                        b.U64(0);
                        b.U32((uint)t + 1);
                        b.U32(0);
                        b.U64((ulong)(track.LeadIn + track.ShownDuration));
                        b.Zeros(8);
                        b.U16(0);
                        b.U16(track.Handler switch { "soun" => 1, "sbtl" => 2, _ => 0 });
                        b.U16(track.Handler == "soun" ? (ushort)0x0100 : (ushort)0);
                        b.U16(0);
                        b.Bytes(track.Matrix);
                        b.U32(track.Width);
                        b.U32(track.Height);
                    });

                    b.Box("edts", () => b.FullBox("elst", 1, 0, () =>
                    {
                        b.U32(track.LeadIn > 0 ? 2u : 1u);
                        if (track.LeadIn > 0)
                        {
                            b.U64((ulong)track.LeadIn);
                            b.U64(ulong.MaxValue);
                            b.U32(0x00010000);
                        }

                        b.U64((ulong)track.ShownDuration);
                        b.U64((ulong)track.MediaTime);
                        b.U32(0x00010000);
                    }));

                    b.Box("mdia", () =>
                    {
                        b.FullBox("mdhd", 1, 0, () =>
                        {
                            b.U64(0);
                            b.U64(0);
                            b.U32(track.Timescale);
                            b.U64((ulong)track.MediaDuration);
                            b.U16(track.Language);
                            b.U16(0);
                        });
                        b.FullBox("hdlr", 0, 0, () =>
                        {
                            b.U32(0);
                            b.Ascii(track.Handler);
                            b.Zeros(12);
                            b.Bytes(Encoding.ASCII.GetBytes("Screenbox\0"));
                        });
                        b.Box("minf", () =>
                        {
                            switch (track.Handler)
                            {
                                case "vide":
                                    b.FullBox("vmhd", 0, 1, () => b.Zeros(8));
                                    break;
                                case "soun":
                                    b.FullBox("smhd", 0, 0, () => b.Zeros(4));
                                    break;
                                default:
                                    b.FullBox("nmhd", 0, 0, () => { });
                                    break;
                            }

                            b.Box("dinf", () => b.FullBox("dref", 0, 0, () =>
                            {
                                b.U32(1);
                                b.FullBox("url ", 0, 1, () => { });
                            }));
                            SampleTable(b, track, chunks[t]);
                        });
                    });
                });
            }
        });
        return b.ToArray();
    }

    private static void SampleTable(Boxes b, Mp4Track track, List<(long Offset, int Count)> chunks)
    {
        List<Mp4Sample> samples = track.Samples;
        b.Box("stbl", () =>
        {
            b.FullBox("stsd", 0, 0, () =>
            {
                b.U32(1);
                b.Bytes(track.SampleEntry);
            });

            List<(uint Count, long Value)> durations = Runs(samples.Select((s, i) => i + 1 < samples.Count ? samples[i + 1].Dts - s.Dts : track.LastDuration));
            b.FullBox("stts", 0, 0, () =>
            {
                b.U32((uint)durations.Count);
                foreach ((uint count, long value) in durations)
                {
                    b.U32(count);
                    b.U32((uint)Math.Max(0, value));
                }
            });

            if (samples.Any(s => s.CompositionOffset != 0))
            {
                List<(uint Count, long Value)> offsets = Runs(samples.Select(s => s.CompositionOffset));
                b.FullBox("ctts", offsets.Any(o => o.Value < 0) ? (byte)1 : (byte)0, 0, () =>
                {
                    b.U32((uint)offsets.Count);
                    foreach ((uint count, long value) in offsets)
                    {
                        b.U32(count);
                        b.U32((uint)(int)value);
                    }
                });
            }

            if (samples.Any(s => !s.IsSync))
            {
                int[] sync = samples.Select((s, i) => (s, i)).Where(x => x.s.IsSync).Select(x => x.i + 1).ToArray();
                b.FullBox("stss", 0, 0, () =>
                {
                    b.U32((uint)sync.Length);
                    foreach (int number in sync) b.U32((uint)number);
                });
            }

            List<(int FirstChunk, int Count)> perChunk = [];
            for (int c = 0; c < chunks.Count; c++)
            {
                if (perChunk.Count == 0 || perChunk[^1].Count != chunks[c].Count) perChunk.Add((c + 1, chunks[c].Count));
            }

            b.FullBox("stsc", 0, 0, () =>
            {
                b.U32((uint)perChunk.Count);
                foreach ((int first, int count) in perChunk)
                {
                    b.U32((uint)first);
                    b.U32((uint)count);
                    b.U32(1);
                }
            });

            b.FullBox("stsz", 0, 0, () =>
            {
                b.U32(0);
                b.U32((uint)samples.Count);
                foreach (Mp4Sample sample in samples) b.U32((uint)(sample.Data?.Length ?? sample.Size));
            });

            b.FullBox("co64", 0, 0, () =>
            {
                b.U32((uint)chunks.Count);
                foreach ((long offset, _) in chunks) b.U64((ulong)offset);
            });
        });
    }

    private static List<(uint Count, long Value)> Runs(IEnumerable<long> values)
    {
        List<(uint Count, long Value)> runs = [];
        foreach (long value in values)
        {
            if (runs.Count > 0 && runs[^1].Value == value) runs[^1] = (runs[^1].Count + 1, value);
            else runs.Add((1, value));
        }

        return runs;
    }

    /// <summary>A box with its body, for sample entries and the boxes inside them.</summary>
    public static byte[] Box(string type, params byte[][] body)
    {
        Boxes b = new();
        b.Box(type, () =>
        {
            foreach (byte[] part in body) b.Bytes(part);
        });
        return b.ToArray();
    }

    /// <summary>
    /// Whether an HEVC configuration (hvcC) carries the VPS, SPS and PPS. Only then may the track be labelled hvc1, the
    /// form Apple's players and many apps need; hev1 allows them to be in the frames only.
    /// </summary>
    public static bool HasParameterSets(ReadOnlySpan<byte> hvcC)
    {
        if (hvcC.Length < 23) return false;
        HashSet<int> types = [];
        int position = 23;
        for (int i = 0; i < hvcC[22]; i++)
        {
            if (position + 3 > hvcC.Length) return false;
            int type = hvcC[position] & 0x3F;
            int count = BinaryPrimitives.ReadUInt16BigEndian(hvcC[(position + 1)..]);
            position += 3;
            for (int n = 0; n < count; n++)
            {
                if (position + 2 > hvcC.Length) return false;
                position += 2 + BinaryPrimitives.ReadUInt16BigEndian(hvcC[position..]);
            }

            if (count > 0) types.Add(type);
        }

        return position <= hvcC.Length && types.IsSupersetOf([32, 33, 34]);
    }

    /// <summary>An hev1 sample entry relabelled hvc1 when its configuration allows; any other entry unchanged.</summary>
    public static byte[] RetagHevc(byte[] entry)
    {
        if (entry.Length < 94 || !entry.AsSpan(4, 4).SequenceEqual("hev1"u8)) return entry;
        int at = entry.AsSpan(86).IndexOf("hvcC"u8) + 86;
        if (at < 90) return entry;
        int size = (int)BinaryPrimitives.ReadUInt32BigEndian(entry.AsSpan(at - 4));
        if (size < 8 || at - 4 + size > entry.Length || !HasParameterSets(entry.AsSpan(at + 4, size - 8))) return entry;
        byte[] retagged = (byte[])entry.Clone();
        "hvc1"u8.CopyTo(retagged.AsSpan(4));
        return retagged;
    }

    /// <summary>A visual sample entry, such as avc1, with the boxes that describe the codec.</summary>
    public static byte[] VisualEntry(string type, int width, int height, params byte[][] children)
    {
        Boxes b = new();
        b.Box(type, () =>
        {
            b.Zeros(6);
            b.U16(1);
            b.Zeros(16);
            b.U16((ushort)width);
            b.U16((ushort)height);
            b.U32(0x00480000);
            b.U32(0x00480000);
            b.U32(0);
            b.U16(1);
            b.Zeros(32);
            b.U16(0x18);
            b.U16(0xFFFF);
            foreach (byte[] child in children) b.Bytes(child);
        });
        return b.ToArray();
    }

    /// <summary>An audio sample entry, such as mp4a, with the boxes that describe the codec.</summary>
    public static byte[] AudioEntry(string type, int channels, int sampleRate, params byte[][] children)
    {
        Boxes b = new();
        b.Box(type, () =>
        {
            b.Zeros(6);
            b.U16(1);
            b.Zeros(8);
            b.U16((ushort)channels);
            b.U16(16);
            b.U32(0);
            b.U32(sampleRate is > 0 and <= ushort.MaxValue ? (uint)sampleRate << 16 : 0);
            foreach (byte[] child in children) b.Bytes(child);
        });
        return b.ToArray();
    }

    /// <summary>An esds box for MPEG-4 audio: AAC (0x40) with its AudioSpecificConfig, or MP3 (0x6B).</summary>
    public static byte[] Esds(byte objectType, byte[]? decoderSpecificInfo)
    {
        byte[] specific = decoderSpecificInfo is null ? [] : Descriptor(0x05, decoderSpecificInfo);
        byte[] config = Descriptor(0x04, [objectType, 0x15, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, .. specific]);
        byte[] es = Descriptor(0x03, [0, 0, 0, .. config, .. Descriptor(0x06, [0x02])]);
        return Box("esds", [0, 0, 0, 0], es);
    }

    private static byte[] Descriptor(byte tag, byte[] body)
    {
        int length = body.Length;
        return [tag, (byte)(0x80 | (length >> 21)), (byte)(0x80 | ((length >> 14) & 0x7F)), (byte)(0x80 | ((length >> 7) & 0x7F)), (byte)(length & 0x7F), .. body];
    }

    /// <summary>A 3GPP timed text sample entry: centred at the bottom, white, no box.</summary>
    public static byte[] TextEntry()
    {
        Boxes b = new();
        b.Box("tx3g", () =>
        {
            b.Zeros(6);
            b.U16(1);
            b.U32(0);
            b.Bytes([0x01, 0xFF]);
            b.Zeros(4);
            b.Zeros(8);
            b.U16(0);
            b.U16(0);
            b.U16(1);
            b.Bytes([0, 0x12, 0xFF, 0xFF, 0xFF, 0xFF]);
            b.Box("ftab", () =>
            {
                b.U16(1);
                b.U16(1);
                b.Bytes([5, .. "Serif"u8]);
            });
        });
        return b.ToArray();
    }

    /// <summary>A timed text sample: the text's length, then the text.</summary>
    public static byte[] TextSample(string text)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        byte[] sample = new byte[2 + utf8.Length];
        BinaryPrimitives.WriteUInt16BigEndian(sample, (ushort)Math.Min(utf8.Length, ushort.MaxValue));
        utf8.CopyTo(sample, 2);
        return sample;
    }

    /// <summary>Writes big-endian box contents into memory, sizing each box once its body is written.</summary>
    private sealed class Boxes
    {
        private readonly MemoryStream _stream = new();

        public byte[] ToArray() => _stream.ToArray();

        public void Bytes(ReadOnlySpan<byte> bytes) => _stream.Write(bytes);

        public void Zeros(int count) => _stream.Write(new byte[count]);

        public void Ascii(string text) => Bytes(Encoding.ASCII.GetBytes(text));

        public void U16(int value)
        {
            Span<byte> bytes = stackalloc byte[2];
            BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)value);
            Bytes(bytes);
        }

        public void U32(uint value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
            Bytes(bytes);
        }

        public void U64(ulong value)
        {
            Span<byte> bytes = stackalloc byte[8];
            BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
            Bytes(bytes);
        }

        public void Box(string type, Action body)
        {
            long start = _stream.Position;
            U32(0);
            Ascii(type);
            body();
            long end = _stream.Position;
            _stream.Position = start;
            U32((uint)(end - start));
            _stream.Position = end;
        }

        public void FullBox(string type, byte version, uint flags, Action body) => Box(type, () =>
        {
            U32(((uint)version << 24) | flags);
            body();
        });
    }
}
