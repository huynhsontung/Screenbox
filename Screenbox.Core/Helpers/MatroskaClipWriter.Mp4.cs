using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Screenbox.Core.Helpers;

public static partial class MatroskaClipWriter
{
    private const uint CodecPrivateId = 0x63A2;
    private const uint LanguageId = 0x22B59C;
    private const uint ContentEncodingsId = 0x6D80;
    private const uint VideoId = 0xE0;
    private const uint PixelWidthId = 0xB0;
    private const uint PixelHeightId = 0xBA;
    private const uint DisplayWidthId = 0x54B0;
    private const uint DisplayHeightId = 0x54BA;
    private const uint AudioId = 0xE1;
    private const uint SamplingFrequencyId = 0xB5;
    private const uint ChannelsId = 0x9F;

    /// <summary>MP4 tracks are timed in microseconds, fine enough for Matroska's usual millisecond timestamps.</summary>
    private const uint Mp4Timescale = 1_000_000;

    /// <summary>
    /// Writes the same clip as <see cref="Write"/> into an MP4 instead: the same video and audio frames, unchanged, in a
    /// new container. A text subtitle goes in as plain timed text, because MP4 cannot hold ASS styling or fonts.
    /// </summary>
    /// <returns><see cref="ClipOutcome.CannotConvert"/> when the video or audio has no MP4 form without re-encoding.</returns>
    public static ClipOutcome WriteMp4(Stream source, Stream destination, TimeSpan markIn, TimeSpan markOut,
        ulong? audioTrack, ulong? subtitleTrack, CancellationToken cancellationToken = default) =>
        WriteMp4(source, destination, markIn, markOut, audioTrack, subtitleTrack, null, cancellationToken);

    /// <param name="replacementAudio">Audio to use in place of the source's, from <see cref="Mp4ClipWriter.ReadAac"/>, or null.</param>
    internal static ClipOutcome WriteMp4(Stream source, Stream destination, TimeSpan markIn, TimeSpan markOut,
        ulong? audioTrack, ulong? subtitleTrack, Mp4Track? replacementAudio, CancellationToken cancellationToken)
    {
        Source? file;
        try
        {
            file = Source.Open(source, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return ClipOutcome.CannotCut;
        }

        if (file is null) return ClipOutcome.NotSupported;
        if (file.HasUnknownSizeCluster) return ClipOutcome.CannotCut;
        if (file.Video is not { } video) return ClipOutcome.NothingInRange;

        long end = file.ToUnits(markOut);
        if (file.FindKeyframe(file.ToUnits(markIn)) is not { } start || end <= start.Time) return ClipOutcome.NothingInRange;

        Track? audio = file.Tracks.FirstOrDefault(t => t.Number == audioTrack && t.Type == AudioType);
        Track? subtitle = file.Tracks.FirstOrDefault(t => t.Number == subtitleTrack && t.Type == SubtitleType
            && t.CodecId is "S_TEXT/UTF8" or "S_TEXT/ASS" or "S_TEXT/SSA" or "S_ASS" or "S_SSA");
        long? audioFrameNs = audio is null ? null : audio.DefaultDurationNs ?? FrameDurationNs(audio);
        long Micro(long units) => (long)Math.Round(units * (double)file.TimestampScale / 1000);

        List<(long Time, long Offset, int Size, bool IsKey)> videoFrames = [];
        List<(long Time, long Offset, int Size)> audioFrames = [];
        List<(long Start, long End, string Text)> lines = [];
        byte[]? firstAudioFrame = null;
        bool videoDone = false;

        int first = Math.Min(start.Cluster, Math.Max(0, file.Clusters.FindIndex(c => c.Timestamp > start.Time - BlockReach)));
        int stop = file.Clusters.FindIndex(c => c.Timestamp >= end + BlockReach) is var after and >= 0 ? after : file.Clusters.Count;
        for (int i = first; i < stop; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Cluster cluster = file.Clusters[i];
            byte[] data = file.ReadRange(cluster.DataStart, cluster.End);
            foreach (Block block in ParseBlocks(data, cluster.Timestamp))
            {
                if (block.Track == video.Number)
                {
                    if (i < start.Cluster || (i == start.Cluster && block.Offset < start.Offset)) continue;
                    if (videoDone || block.Time < start.Time) continue;
                    if (block.Time >= end)
                    {
                        videoDone = true;
                        continue;
                    }

                    if (Frames(data, block) is not [var frame]) return ClipOutcome.CannotConvert;
                    videoFrames.Add((Micro(block.Time - start.Time), cluster.DataStart + frame.Start, frame.Length, block.IsKeyframe));
                }
                else if (block.Track == audio?.Number)
                {
                    // A laced block holds several frames, so each is kept or left by its own time.
                    if (block.Time >= end || Frames(data, block) is not { } frames) continue;
                    if (frames.Count > 1 && audioFrameNs is null) return ClipOutcome.CannotConvert;
                    long blockNs = (block.Time - start.Time) * file.TimestampScale;
                    for (int k = 0; k < frames.Count; k++)
                    {
                        long laceNs = blockNs + k * (audioFrameNs ?? 0);
                        if (laceNs < 0 || laceNs >= (end - start.Time) * file.TimestampScale) continue;
                        firstAudioFrame ??= data.AsSpan(frames[k].Start, frames[k].Length).ToArray();
                        audioFrames.Add(((long)Math.Round(laceNs / 1000.0), cluster.DataStart + frames[k].Start, frames[k].Length));
                    }
                }
                else if (block.Time < start.Time || block.Time >= end)
                {
                    continue;
                }
                else if (block.Track == subtitle?.Number && Frames(data, block) is [var line])
                {
                    long duration = block.Duration ?? (subtitle.DefaultDurationNs ?? 0) / file.TimestampScale;
                    string text = SubtitleText(subtitle.CodecId, Encoding.UTF8.GetString(data, line.Start, line.Length));
                    long lineEnd = Math.Min(block.Time + duration, end) - start.Time;
                    if (duration > 0 && text.Length > 0) lines.Add((Micro(block.Time - start.Time), Micro(lineEnd), text));
                }
            }
        }

        if (videoFrames.Count == 0) return ClipOutcome.NothingInRange;
        if (Describe(video, null) is not { } videoOut) return ClipOutcome.CannotConvert;

        // Frames are stored in decode order with the time each is shown. Decode times are those times in order, moved
        // back far enough that none comes after its frame is shown; the edit list hides the move.
        long[] shown = [.. videoFrames.Select(f => f.Time)];
        long[] decode = [.. shown.Order()];
        long delay = decode.Select((d, i) => d - shown[i]).Max();
        for (int i = 0; i < videoFrames.Count; i++)
        {
            videoOut.Samples.Add(new Mp4Sample(videoFrames[i].Offset, videoFrames[i].Size, decode[i], shown[i] + delay - decode[i], videoFrames[i].IsKey));
        }

        videoOut.MediaTime = delay;
        videoOut.LastDuration = video.DefaultDurationNs is { } frameNs ? frameNs / 1000 : decode.Length > 1 ? decode[^1] - decode[^2] : 0;
        List<Mp4Track> tracks = [videoOut];

        if (replacementAudio is not null)
        {
            tracks.Add(replacementAudio);
        }
        else if (audio is not null && audioFrames.Count > 0)
        {
            if (Describe(audio, firstAudioFrame) is not { } audioOut) return ClipOutcome.CannotConvert;
            long firstTime = audioFrames[0].Time;
            foreach ((long time, long offset, int size) in audioFrames) audioOut.Samples.Add(new Mp4Sample(offset, size, time - firstTime, 0, true));
            audioOut.LastDuration = audioFrameNs is { } ns ? ns / 1000 : audioFrames.Count > 1 ? audioFrames[^1].Time - audioFrames[^2].Time : 0;
            audioOut.LeadIn = (long)Math.Round(firstTime / 1000.0);
            tracks.Add(audioOut);
        }

        if (subtitle is not null && lines.Count > 0)
        {
            Mp4Track text = new()
            {
                Handler = "sbtl",
                Timescale = Mp4Timescale,
                Language = Mp4Writer.PackLanguage(Language(subtitle)),
                Width = videoOut.Width,
                Height = videoOut.Height,
                SampleEntry = Mp4Writer.TextEntry(),
            };
            AddTextSamples(text, lines);
            tracks.Add(text);
        }

        Mp4Writer.Write(source, destination, tracks, cancellationToken);
        return ClipOutcome.Saved;
    }

    /// <summary>
    /// Timed text runs without gaps: each sample shows the lines on screen until the next change, and an empty sample
    /// covers the time with none.
    /// </summary>
    private static void AddTextSamples(Mp4Track track, List<(long Start, long End, string Text)> lines)
    {
        long[] changes = [.. lines.SelectMany(l => new[] { l.Start, l.End }).Append(0).Distinct().Order()];
        for (int i = 0; i + 1 < changes.Length; i++)
        {
            long at = changes[i];
            string text = string.Join("\n", lines.Where(l => l.Start <= at && l.End > at).Select(l => l.Text));
            Mp4Sample sample = new(0, 0, at, 0, true, Mp4Writer.TextSample(text));
            if (track.Samples.Count > 0 && track.Samples[^1].Data!.AsSpan().SequenceEqual(sample.Data)) continue;
            track.Samples.Add(sample);
        }

        track.LastDuration = changes[^1] - track.Samples[^1].Dts;
    }

    /// <summary>The words of a subtitle line, without ASS fields, override tags or SRT markup.</summary>
    private static string SubtitleText(string codecId, string payload)
    {
        if (codecId is "S_TEXT/UTF8") return Regex.Replace(payload, "<[^>]*>", string.Empty).Trim();

        // ASS in Matroska: ReadOrder, Layer, Style, Name, MarginL, MarginR, MarginV, Effect, Text.
        string[] fields = payload.Split(',', 9);
        if (fields.Length < 9) return string.Empty;
        string text = fields[8];

        // A line that draws a shape has no words to show.
        if (Regex.IsMatch(text, @"\{[^}]*\\p[1-9]")) return string.Empty;
        text = Regex.Replace(text, @"\{[^}]*\}", string.Empty);
        return text.Replace("\\N", "\n").Replace("\\n", "\n").Replace("\\h", " ").Trim();
    }

    /// <summary>A frame's length in nanoseconds for codecs whose frames all last the same, or null.</summary>
    private static long? FrameDurationNs(Track track)
    {
        double rate = SampleRate(track);
        int? samples = track.CodecId switch
        {
            "A_AAC" => 1024,
            "A_MPEG/L3" => 1152,
            "A_AC3" => 1536,
            _ => null,
        };
        return samples is { } count && rate > 0 ? (long)Math.Round(count * 1e9 / rate) : null;
    }

    /// <summary>The MP4 track for a Matroska track, or null when its codec has no MP4 form without re-encoding.</summary>
    private static Mp4Track? Describe(Track track, byte[]? firstFrame)
    {
        if (Value(track.Children, ContentEncodingsId) is not null) return null;
        byte[]? codecPrivate = Value(track.Children, CodecPrivateId);
        ushort language = Mp4Writer.PackLanguage(Language(track));

        if (track.Type == VideoType)
        {
            (string Entry, string Config)? names = track.CodecId switch
            {
                "V_MPEG4/ISO/AVC" => ("avc1", "avcC"),
                "V_MPEGH/ISO/HEVC" => (codecPrivate is not null && Mp4Writer.HasParameterSets(codecPrivate) ? "hvc1" : "hev1", "hvcC"),
                "V_AV1" => ("av01", "av1C"),
                _ => null,
            };
            if (names is not { } box || codecPrivate is null) return null;

            List<(uint Id, byte[] Raw)> settings = ChildrenOf(Value(track.Children, VideoId));
            long width = (long)Uint(settings, PixelWidthId), height = (long)Uint(settings, PixelHeightId);
            long displayWidth = (long)Uint(settings, DisplayWidthId, (ulong)width), displayHeight = (long)Uint(settings, DisplayHeightId, (ulong)height);
            if (width <= 0 || height <= 0 || displayWidth <= 0 || displayHeight <= 0) return null;

            // pasp keeps a stretched picture's shape: each pixel is horizontal by vertical wide.
            long horizontal = displayWidth * height, vertical = displayHeight * width;
            long divisor = (long)System.Numerics.BigInteger.GreatestCommonDivisor(horizontal, vertical);
            (horizontal, vertical) = (horizontal / divisor, vertical / divisor);
            List<byte[]> boxes = [Mp4Writer.Box(box.Config, codecPrivate)];
            if (horizontal != vertical)
            {
                byte[] pasp = new byte[8];
                BinaryPrimitives.WriteUInt32BigEndian(pasp, (uint)horizontal);
                BinaryPrimitives.WriteUInt32BigEndian(pasp.AsSpan(4), (uint)vertical);
                boxes.Add(Mp4Writer.Box("pasp", pasp));
            }

            return new Mp4Track
            {
                Handler = "vide",
                Timescale = Mp4Timescale,
                Language = language,
                Width = (uint)(width * horizontal / vertical) << 16,
                Height = (uint)height << 16,
                SampleEntry = Mp4Writer.VisualEntry(box.Entry, (int)width, (int)height, [.. boxes]),
            };
        }

        int channels = (int)Uint(ChildrenOf(Value(track.Children, AudioId)), ChannelsId, 1);
        int rate = (int)Math.Round(SampleRate(track));
        byte[]? entry = track.CodecId switch
        {
            "A_AAC" when codecPrivate is not null => Mp4Writer.AudioEntry("mp4a", channels, rate, Mp4Writer.Esds(0x40, codecPrivate)),
            "A_MPEG/L3" => Mp4Writer.AudioEntry("mp4a", channels, rate, Mp4Writer.Esds(0x6B, null)),
            "A_AC3" when firstFrame is not null && Dac3(firstFrame) is { } dac3 => Mp4Writer.AudioEntry("ac-3", channels, rate, dac3),
            "A_OPUS" when codecPrivate is not null && Dops(codecPrivate) is { } dops => Mp4Writer.AudioEntry("Opus", channels, 48000, dops),
            _ => null,
        };
        return entry is null ? null : new Mp4Track { Handler = "soun", Timescale = Mp4Timescale, Language = language, SampleEntry = entry };
    }

    /// <summary>The dac3 box, read from the first AC-3 frame's header.</summary>
    private static byte[]? Dac3(byte[] frame)
    {
        if (frame.Length < 8 || frame[0] != 0x0B || frame[1] != 0x77) return null;
        int fscod = frame[4] >> 6, frmsizecod = frame[4] & 0x3F, bsid = frame[5] >> 3, bsmod = frame[5] & 7;
        int bit = 48;
        int Bits(int count)
        {
            int value = 0;
            for (int i = 0; i < count; i++, bit++) value = (value << 1) | ((frame[bit / 8] >> (7 - bit % 8)) & 1);
            return value;
        }

        int acmod = Bits(3);
        if ((acmod & 1) != 0 && acmod != 1) Bits(2);
        if ((acmod & 4) != 0) Bits(2);
        if (acmod == 2) Bits(2);
        int lfeon = Bits(1);
        int packed = (fscod << 22) | (bsid << 17) | (bsmod << 14) | (acmod << 11) | (lfeon << 10) | ((frmsizecod >> 1) << 5);
        return Mp4Writer.Box("dac3", [(byte)(packed >> 16), (byte)(packed >> 8), (byte)packed]);
    }

    /// <summary>The dOps box: Matroska's OpusHead with its numbers turned big-endian.</summary>
    private static byte[]? Dops(byte[] head)
    {
        if (head.Length < 19 || !head.AsSpan(0, 8).SequenceEqual("OpusHead"u8)) return null;
        byte[] body = new byte[head.Length - 8];
        body[0] = 0;
        body[1] = head[9];
        BinaryPrimitives.WriteUInt16BigEndian(body.AsSpan(2), BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(10)));
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(4), BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(12)));
        BinaryPrimitives.WriteInt16BigEndian(body.AsSpan(8), BinaryPrimitives.ReadInt16LittleEndian(head.AsSpan(16)));
        head.AsSpan(18).CopyTo(body.AsSpan(10));
        return Mp4Writer.Box("dOps", body);
    }

    /// <summary>The frames in a block, as (start, length) in the cluster data, with lacing undone. Null when malformed.</summary>
    private static List<(int Start, int Length)>? Frames(byte[] data, Block block)
    {
        try
        {
            int position = block.TimestampOffset + 2;
            int lacing = (data[position++] >> 1) & 3;
            if (lacing == 0) return [(position, block.DataEnd - position)];

            int count = data[position++] + 1;
            List<int> sizes = [];
            switch (lacing)
            {
                case 1:
                    for (int k = 0; k < count - 1; k++)
                    {
                        int size = 0;
                        byte value;
                        do
                        {
                            value = data[position++];
                            size += value;
                        } while (value == 255);
                        sizes.Add(size);
                    }

                    break;
                case 3:
                    if (!TryReadVint(data, ref position, out long firstSize, out _)) return null;
                    sizes.Add((int)firstSize);
                    for (int k = 1; k < count - 1; k++)
                    {
                        int before = position;
                        if (!TryReadVint(data, ref position, out long raw, out _)) return null;
                        int length = position - before;
                        sizes.Add(sizes[^1] + (int)(raw - ((1L << (7 * length - 1)) - 1)));
                    }

                    break;
                default:
                    int each = (block.DataEnd - position) / count;
                    sizes.AddRange(Enumerable.Repeat(each, count - 1));
                    break;
            }

            sizes.Add(block.DataEnd - position - sizes.Sum());
            if (sizes.Any(s => s < 0)) return null;
            List<(int, int)> frames = [];
            foreach (int size in sizes)
            {
                frames.Add((position, size));
                position += size;
            }

            return frames;
        }
        catch (IndexOutOfRangeException)
        {
            return null;
        }
    }

    private static string Language(Track track) =>
        Value(track.Children, LanguageId) is { } code ? Encoding.ASCII.GetString(code).TrimEnd('\0') : "eng";

    private static double SampleRate(Track track) => Value(ChildrenOf(Value(track.Children, AudioId)), SamplingFrequencyId) switch
    {
        { Length: 4 } value => BinaryPrimitives.ReadSingleBigEndian(value),
        { Length: 8 } value => BinaryPrimitives.ReadDoubleBigEndian(value),
        _ => 8000, // Matroska's default.
    };

    /// <summary>The data of the first child with <paramref name="id"/>, from raw elements with their headers.</summary>
    private static byte[]? Value(List<(uint Id, byte[] Raw)> children, uint id)
    {
        foreach ((uint childId, byte[] raw) in children)
        {
            int position = 0;
            if (childId == id && TryReadHeader(raw, ref position, out _, out long size) && size >= 0) return raw.AsSpan(position, (int)size).ToArray();
        }

        return null;
    }

    private static List<(uint Id, byte[] Raw)> ChildrenOf(byte[]? master) =>
        master is null ? [] : [.. Children(master, 0, master.Length).Select(c => (c.Id, master.AsSpan(c.Start, c.DataStart + c.Size - c.Start).ToArray()))];

    private static ulong Uint(List<(uint Id, byte[] Raw)> children, uint id, ulong fallback = 0) =>
        Value(children, id) is { Length: > 0 and <= 8 } value ? ReadUint(value) : fallback;
}
