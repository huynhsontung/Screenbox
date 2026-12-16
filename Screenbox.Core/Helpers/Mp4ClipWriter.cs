using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Cuts a stretch out of an MP4 file without re-encoding, into an MP4. It follows <see cref="MatroskaClipWriter"/>'s
/// rules: the clip starts on the last video sync sample at or before mark in, video stops at the first frame in decode
/// order timed at or after mark out, and audio is kept by time. It keeps the first video track and one audio track.
/// </summary>
public static class Mp4ClipWriter
{
    /// <summary>
    /// Where a clip marked in at <paramref name="markIn"/> really starts: the last video sync sample at or before it.
    /// Null when the file cannot be cut.
    /// </summary>
    public static TimeSpan? FindStart(Stream source, TimeSpan markIn)
    {
        Movie? movie = Movie.Open(source);
        if (movie?.Video is not { } video || movie.CannotCut) return null;
        return video.FindSync(markIn.TotalSeconds) is { } start ? TimeSpan.FromSeconds(video.Time(start)) : null;
    }

    /// <summary>Writes the clip into <paramref name="destination"/>, which is emptied first.</summary>
    /// <param name="audioPosition">Which audio track to keep, counted in track ID order, or null for none.</param>
    public static ClipOutcome Write(Stream source, Stream destination, TimeSpan markIn, TimeSpan markOut,
        int? audioPosition, CancellationToken cancellationToken = default) =>
        Write(source, destination, markIn, markOut, audioPosition, null, cancellationToken);

    /// <param name="replacementAudio">Audio to use in place of the source's, from <see cref="ReadAac"/>, or null.</param>
    internal static ClipOutcome Write(Stream source, Stream destination, TimeSpan markIn, TimeSpan markOut,
        int? audioPosition, Mp4Track? replacementAudio, CancellationToken cancellationToken)
    {
        Movie? movie;
        try
        {
            movie = Movie.Open(source);
        }
        catch (InvalidDataException)
        {
            return ClipOutcome.CannotCut;
        }

        if (movie is null) return ClipOutcome.NotSupported;
        if (movie.CannotCut) return ClipOutcome.CannotCut;
        if (movie.Video is not { } video || video.FindSync(markIn.TotalSeconds) is not { } start) return ClipOutcome.NothingInRange;

        double from = video.Time(start), end = markOut.TotalSeconds;
        if (end <= from) return ClipOutcome.NothingInRange;

        Mp4Track videoOut = video.Copy();
        int last = start;
        for (int i = start; i < video.Count; i++)
        {
            double time = video.Time(i);
            if (time >= end) break;

            // A frame shown before the keyframe may depend on frames left out.
            if (time < from) continue;
            videoOut.Samples.Add(video.Sample(i, video.Dts[start]));
            last = i;
        }

        videoOut.MediaTime = video.Composition[start];
        videoOut.LastDuration = video.Duration(last);

        List<Mp4Track> tracks = [videoOut];
        Trak[] audioTracks = [.. movie.Tracks.Where(t => t.Handler == "soun").OrderBy(t => t.Id)];
        if (replacementAudio is not null)
        {
            tracks.Add(replacementAudio);
        }
        else if (audioPosition is { } position && position >= 0 && position < audioTracks.Length)
        {
            Trak audio = audioTracks[position];
            int[] kept = Enumerable.Range(0, audio.Count).Where(i => audio.Time(i) >= from && audio.Time(i) < end).ToArray();
            if (kept.Length > 0)
            {
                Mp4Track audioOut = audio.Copy();
                foreach (int i in kept) audioOut.Samples.Add(audio.Sample(i, audio.Dts[kept[0]]));
                audioOut.MediaTime = audio.Composition[kept[0]];
                audioOut.LastDuration = audio.Duration(kept[^1]);
                audioOut.LeadIn = (long)Math.Round((audio.Time(kept[0]) - from) * Mp4Writer.MovieTimescale);
                tracks.Add(audioOut);
            }
        }

        Mp4Writer.Write(source, destination, tracks, cancellationToken);
        return ClipOutcome.Saved;
    }

    /// <summary>The sample entry type of the audio track at <paramref name="position"/> in track ID order, such as "ec-3".</summary>
    public static string? AudioCodec(Stream source, int position)
    {
        Movie? movie = Movie.Open(source);
        Trak[] audio = movie is null ? [] : [.. movie.Tracks.Where(t => t.Handler == "soun").OrderBy(t => t.Id)];
        return position >= 0 && position < audio.Length && audio[position].SampleEntry.Length >= 8
            ? Encoding.ASCII.GetString(audio[position].SampleEntry, 4, 4)
            : null;
    }

    /// <summary>When a clip's first audio sample is shown, or null when it has no audio.</summary>
    public static TimeSpan? AudioStart(Stream clip) =>
        Movie.Open(clip)?.Tracks.FirstOrDefault(t => t.Handler == "soun") is { } audio ? TimeSpan.FromSeconds(audio.Time(0)) : null;

    /// <summary>
    /// The audio of an AAC encoder's output, ready to go into a clip in place of the clip's own. The encoder begins with
    /// 1024 samples of priming, which the edit list skips. <paramref name="leadIn"/> is when the audio starts in the clip
    /// and <paramref name="length"/> is where the clip ends.
    /// </summary>
    internal static Mp4Track? ReadAac(Stream m4a, TimeSpan leadIn, TimeSpan length)
    {
        if (Movie.Open(m4a)?.Tracks.FirstOrDefault(t => t.Handler == "soun") is not { } audio) return null;
        Mp4Track track = audio.Copy();
        track.MediaTime = audio.MediaTime > 0 ? audio.MediaTime : 1024L * audio.Timescale / 48000;
        track.LeadIn = (long)Math.Round(leadIn.TotalMilliseconds);
        double until = (length - leadIn).TotalSeconds;
        int last = -1;
        for (int i = 0; i < audio.Count && (double)(audio.Dts[i] - track.MediaTime) / audio.Timescale < until; i++)
        {
            byte[] data = new byte[audio.Sizes[i]];
            m4a.Position = audio.Offsets[i];
            m4a.ReadExactly(data);
            track.Samples.Add(audio.Sample(i, 0) with { Data = data });
            last = i;
        }

        if (last < 0) return null;
        track.LastDuration = audio.Duration(last);
        return track;
    }

    /// <summary>One track's description and sample tables, read from moov.</summary>
    private sealed class Trak
    {
        public uint Id;
        public string Handler = string.Empty;
        public uint Timescale;
        public ushort Language;
        public uint Width, Height;
        public byte[] Matrix = Mp4Writer.IdentityMatrix;
        public byte[] SampleEntry = [];
        public long[] Dts = [];
        public long[] Composition = [];
        public long[] Offsets = [];
        public int[] Sizes = [];
        public bool[] Sync = [];
        public long LastDuration;

        /// <summary>When the track's presentation starts: the empty edit's length in seconds and the media time shown first.</summary>
        public double LeadIn;
        public long MediaTime;

        public int Count => Dts.Length;

        /// <summary>When sample <paramref name="i"/> is shown, in seconds of the movie.</summary>
        public double Time(int i) => LeadIn + (double)(Dts[i] + Composition[i] - MediaTime) / Timescale;

        public long Duration(int i) => i + 1 < Count ? Dts[i + 1] - Dts[i] : LastDuration;

        /// <summary>The last sync sample shown at or before <paramref name="seconds"/>, or the first one.</summary>
        public int? FindSync(double seconds)
        {
            int? found = null, first = null;
            for (int i = 0; i < Count; i++)
            {
                if (!Sync[i]) continue;
                first ??= i;
                // A microsecond of slack: a snapped mark in comes back through TimeSpan a tick early.
                if (Time(i) <= seconds + 1e-6 && (found is not { } f || Time(i) >= Time(f))) found = i;
            }

            return found ?? first;
        }

        public Mp4Sample Sample(int i, long dtsZero) => new(Offsets[i], Sizes[i], Dts[i] - dtsZero, Composition[i], Sync[i]);

        public Mp4Track Copy() => new()
        {
            Handler = Handler,
            Timescale = Timescale,
            Language = Language,
            Width = Width,
            Height = Height,
            Matrix = Matrix,
            SampleEntry = Mp4Writer.RetagHevc(SampleEntry),
        };
    }

    private sealed class Movie
    {
        public List<Trak> Tracks { get; } = [];

        /// <summary>The file is an MP4 this cannot copy: fragmented, or with edit lists of more than one part.</summary>
        public bool CannotCut { get; private set; }

        public Trak? Video => Tracks.Where(t => t.Handler == "vide").OrderBy(t => t.Id).FirstOrDefault();

        /// <summary>Null when the stream is not an MP4.</summary>
        public static Movie? Open(Stream stream)
        {
            if (!stream.CanRead || !stream.CanSeek) return null;
            Movie movie = new();
            byte[]? moov = null;
            bool sawFtyp = false;
            long position = 0;
            while (position + 8 <= stream.Length)
            {
                if (!TryReadHeader(stream, position, out string type, out long size, out int headerLength)) break;
                if (position == 0 && type != "ftyp") return null;
                sawFtyp = true;
                if (type == "moov")
                {
                    if (size > 256 * 1024 * 1024) throw new InvalidDataException("The movie header is too large.");
                    moov = new byte[size - headerLength];
                    stream.Position = position + headerLength;
                    stream.ReadExactly(moov);
                }

                if (type is "moof" or "mvex") movie.CannotCut = true;
                position += size;
            }

            if (!sawFtyp || moov is null) return null;
            uint movieTimescale = 1000;
            foreach ((string type, int start, int end) in Children(moov, 0, moov.Length))
            {
                if (type == "mvhd") movieTimescale = moov[start] == 1 ? Be32(moov, start + 20) : Be32(moov, start + 12);
                if (type == "mvex") movie.CannotCut = true;
            }

            foreach ((string type, int start, int end) in Children(moov, 0, moov.Length))
            {
                if (type == "trak" && movie.ReadTrak(moov, start, end, movieTimescale) is { } trak) movie.Tracks.Add(trak);
            }

            return movie;
        }

        private Trak? ReadTrak(byte[] data, int start, int end, uint movieTimescale)
        {
            Trak trak = new();
            (int Start, int End)? stblRange = null;
            List<(long Duration, long MediaTime)> edits = [];
            foreach ((string type, int s, int e) in Children(data, start, end))
            {
                switch (type)
                {
                    case "tkhd":
                        int at = s + 4 + (data[s] == 1 ? 16 : 8);
                        trak.Id = Be32(data, at);
                        int matrix = at + 4 + 4 + (data[s] == 1 ? 8 : 4) + 8 + 8;
                        trak.Matrix = data.AsSpan(matrix, 36).ToArray();
                        trak.Width = Be32(data, matrix + 36);
                        trak.Height = Be32(data, matrix + 40);
                        break;
                    case "edts":
                        foreach ((string t, int es, _) in Children(data, s, e))
                        {
                            if (t != "elst") continue;
                            bool v1 = data[es] == 1;
                            uint count = Be32(data, es + 4);
                            int entry = es + 8;
                            for (uint n = 0; n < count; n++)
                            {
                                long duration = v1 ? (long)Be64(data, entry) : Be32(data, entry);
                                long media = v1 ? (long)Be64(data, entry + 8) : (int)Be32(data, entry + 4);
                                edits.Add((duration, media));
                                entry += v1 ? 20 : 12;
                            }
                        }

                        break;
                    case "mdia":
                        foreach ((string t, int ms, int me) in Children(data, s, e))
                        {
                            if (t == "mdhd")
                            {
                                bool v1 = data[ms] == 1;
                                trak.Timescale = Be32(data, ms + (v1 ? 20 : 12));
                                trak.Language = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(ms + (v1 ? 32 : 20)));
                            }

                            if (t == "hdlr") trak.Handler = Encoding.ASCII.GetString(data, ms + 8, 4);
                            if (t != "minf") continue;
                            foreach ((string mt, int ns, int ne) in Children(data, ms, me))
                            {
                                if (mt == "stbl") stblRange = (ns, ne);
                            }
                        }

                        break;
                }
            }

            if (trak.Handler is not ("vide" or "soun") || trak.Timescale == 0 || stblRange is not { } range) return null;

            // Only an edit list that shows one stretch of the media, maybe after a pause, maps to a single offset.
            List<(long Duration, long MediaTime)> shown = edits.Where(e => e.MediaTime >= 0).ToList();
            if (shown.Count > 1 || (edits.Count > 0 && edits[^1].MediaTime < 0)) CannotCut = true;
            trak.LeadIn = edits.TakeWhile(e => e.MediaTime < 0).Sum(e => (double)e.Duration) / movieTimescale;
            trak.MediaTime = shown.Count > 0 ? shown[0].MediaTime : 0;

            ReadSampleTable(trak, data, range.Start, range.End);
            return trak.Count > 0 ? trak : null;
        }

        private void ReadSampleTable(Trak trak, byte[] data, int start, int end)
        {
            List<(uint Count, uint Delta)> stts = [];
            List<(uint Count, int Offset)> ctts = [];
            HashSet<uint>? stss = null;
            List<(uint FirstChunk, uint PerChunk)> stsc = [];
            int[] sizes = [];
            long[] chunks = [];
            foreach ((string type, int s, int e) in Children(data, start, end))
            {
                uint count = s + 8 <= e ? Be32(data, s + 4) : 0;
                int entries = s + 8;
                switch (type)
                {
                    case "stsd":
                        if (count != 1) CannotCut = true;
                        int entrySize = (int)Be32(data, entries);
                        trak.SampleEntry = data.AsSpan(entries, entrySize).ToArray();
                        break;
                    case "stts":
                        for (uint i = 0; i < count; i++) stts.Add((Be32(data, entries + (int)i * 8), Be32(data, entries + (int)i * 8 + 4)));
                        break;
                    case "ctts":
                        for (uint i = 0; i < count; i++) ctts.Add((Be32(data, entries + (int)i * 8), (int)Be32(data, entries + (int)i * 8 + 4)));
                        break;
                    case "stss":
                        stss = [];
                        for (uint i = 0; i < count; i++) stss.Add(Be32(data, entries + (int)i * 4));
                        break;
                    case "stsc":
                        for (uint i = 0; i < count; i++) stsc.Add((Be32(data, entries + (int)i * 12), Be32(data, entries + (int)i * 12 + 4)));
                        break;
                    case "stsz":
                        uint fixedSize = Be32(data, s + 4);
                        uint sampleCount = Be32(data, s + 8);
                        sizes = new int[sampleCount];
                        for (int i = 0; i < sampleCount; i++) sizes[i] = (int)(fixedSize != 0 ? fixedSize : Be32(data, s + 12 + i * 4));
                        break;
                    case "stz2":
                        CannotCut = true;
                        break;
                    case "stco":
                        chunks = new long[count];
                        for (int i = 0; i < count; i++) chunks[i] = Be32(data, entries + i * 4);
                        break;
                    case "co64":
                        chunks = new long[count];
                        for (int i = 0; i < count; i++) chunks[i] = (long)Be64(data, entries + i * 8);
                        break;
                }
            }

            int n = sizes.Length;
            trak.Sizes = sizes;
            trak.Dts = new long[n];
            trak.Composition = new long[n];
            trak.Offsets = new long[n];
            trak.Sync = new bool[n];

            long dts = 0;
            int sample = 0;
            foreach ((uint count, uint delta) in stts)
            {
                for (uint i = 0; i < count && sample < n; i++, sample++)
                {
                    trak.Dts[sample] = dts;
                    dts += delta;
                }

                trak.LastDuration = delta;
            }

            if (sample != n) throw new InvalidDataException("The sample tables disagree.");

            sample = 0;
            foreach ((uint count, int offset) in ctts)
            {
                for (uint i = 0; i < count && sample < n; i++) trak.Composition[sample++] = offset;
            }

            for (int i = 0; i < n; i++) trak.Sync[i] = stss is null || stss.Contains((uint)i + 1);

            sample = 0;
            for (int c = 0; c < stsc.Count && sample < n; c++)
            {
                int lastChunk = c + 1 < stsc.Count ? (int)stsc[c + 1].FirstChunk - 1 : chunks.Length;
                for (int chunk = (int)stsc[c].FirstChunk - 1; chunk < lastChunk && sample < n; chunk++)
                {
                    if (chunk < 0 || chunk >= chunks.Length) throw new InvalidDataException("A chunk is missing.");
                    long offset = chunks[chunk];
                    for (uint i = 0; i < stsc[c].PerChunk && sample < n; i++, sample++)
                    {
                        trak.Offsets[sample] = offset;
                        offset += sizes[sample];
                    }
                }
            }

            if (sample != n) throw new InvalidDataException("The sample tables disagree.");
        }
    }

    private static bool TryReadHeader(Stream stream, long position, out string type, out long size, out int headerLength)
    {
        Span<byte> header = stackalloc byte[16];
        stream.Position = position;
        int read = stream.ReadAtLeast(header, 16, throwOnEndOfStream: false);
        type = read >= 8 ? Encoding.ASCII.GetString(header[4..8]) : string.Empty;
        size = read >= 8 ? BinaryPrimitives.ReadUInt32BigEndian(header) : 0;
        headerLength = 8;
        if (size == 1 && read >= 16)
        {
            size = (long)BinaryPrimitives.ReadUInt64BigEndian(header[8..]);
            headerLength = 16;
        }
        else if (size == 0)
        {
            size = stream.Length - position;
        }

        return read >= 8 && size >= headerLength && position + size <= stream.Length;
    }

    /// <summary>The child boxes of a box held in memory, as (type, body start, end). A full box's body starts at its version byte.</summary>
    private static IEnumerable<(string Type, int Start, int End)> Children(byte[] data, int from, int to)
    {
        int position = from;
        while (position + 8 <= to)
        {
            long size = Be32(data, position);
            int header = 8;
            if (size == 1 && position + 16 <= to)
            {
                size = (long)Be64(data, position + 8);
                header = 16;
            }

            if (size < header || position + size > to) yield break;
            yield return (Encoding.ASCII.GetString(data, position + 4, 4), position + header, position + (int)size);
            position += (int)size;
        }
    }

    private static uint Be32(byte[] data, int at) => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at, 4));

    private static ulong Be64(byte[] data, int at) => BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(at, 8));
}
