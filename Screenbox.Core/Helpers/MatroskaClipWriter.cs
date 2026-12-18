using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Screenbox.Core.Helpers;

/// <summary>What saving a clip came to.</summary>
public enum ClipOutcome
{
    /// <summary>The clip was written.</summary>
    Saved,

    /// <summary>The source is not a Matroska, WebM or MP4 file, so it cannot be cut without re-encoding.</summary>
    NotSupported,

    /// <summary>The source is Matroska but laid out in a way this cannot copy, such as clusters of unknown size.</summary>
    CannotCut,

    /// <summary>Nothing lies between the marks, or the file has no video keyframe to start from.</summary>
    NothingInRange,

    /// <summary>The clip's video or audio cannot go into the chosen container without re-encoding.</summary>
    CannotConvert,
}

/// <summary>
/// Cuts a stretch out of a Matroska file without re-encoding. Every frame in the clip is the source's own bytes; only
/// the block timestamps are rewritten so the clip starts at zero.
/// </summary>
/// <remarks>
/// <para>
/// A clip can only start on a video keyframe, so it starts at the last keyframe at or before mark in
/// (<see cref="FindStart"/>). It keeps the first video track, the audio track and the subtitle track it is given, and
/// the font attachments when that subtitle is ASS or SSA, so the subtitles look as they did while watching. Chapters,
/// tags and every other track are left out. The subtitle is flagged default, so players show it.
/// </para>
/// <para>
/// Video stops at the first frame, in file order, timed at or after mark out: a frame after that point could depend on
/// it, so stopping there keeps every frame in the clip decodable. A subtitle line already on screen at the start is
/// left out, as other lossless cutters do.
/// </para>
/// </remarks>
public static partial class MatroskaClipWriter
{
    private const uint EbmlHeaderId = 0x1A45DFA3;
    private const uint DocTypeId = 0x4282;
    private const uint SegmentId = 0x18538067;
    private const uint SeekHeadId = 0x114D9B74;
    private const uint SeekId = 0x4DBB;
    private const uint SeekIdId = 0x53AB;
    private const uint SeekPositionId = 0x53AC;
    private const uint InfoId = 0x1549A966;
    private const uint TimestampScaleId = 0x2AD7B1;
    private const uint DurationId = 0x4489;
    private const uint TitleId = 0x7BA9;
    private const uint MuxingAppId = 0x4D80;
    private const uint WritingAppId = 0x5741;
    private const uint TracksId = 0x1654AE6B;
    private const uint TrackEntryId = 0xAE;
    private const uint TrackNumberId = 0xD7;
    private const uint TrackTypeId = 0x83;
    private const uint CodecIdId = 0x86;
    private const uint FlagDefaultId = 0x88;
    private const uint DefaultDurationId = 0x23E383;
    private const uint AttachmentsId = 0x1941A469;
    private const uint AttachedFileId = 0x61A7;
    private const uint FileNameId = 0x466E;
    private const uint FileMimeTypeId = 0x4660;
    private const uint ClusterId = 0x1F43B675;
    private const uint ClusterTimestampId = 0xE7;
    private const uint SimpleBlockId = 0xA3;
    private const uint BlockGroupId = 0xA0;
    private const uint BlockId = 0xA1;
    private const uint ReferenceBlockId = 0xFB;
    private const uint BlockDurationId = 0x9B;
    private const uint CuesId = 0x1C53BB6B;
    private const uint CuePointId = 0xBB;
    private const uint CueTimeId = 0xB3;
    private const uint CueTrackPositionsId = 0xB7;
    private const uint CueTrackId = 0xF7;
    private const uint CueClusterPositionId = 0xF1;
    private const long BlockReach = 32768;
    private const ulong VideoType = 1;
    private const ulong AudioType = 2;
    private const ulong SubtitleType = 0x11;

    /// <summary>
    /// Where a clip marked in at <paramref name="markIn"/> really starts: the last video keyframe at or before it.
    /// Null when the file cannot be cut.
    /// </summary>
    public static TimeSpan? FindStart(Stream source, TimeSpan markIn, CancellationToken cancellationToken = default)
    {
        // The Cues lead straight to the keyframe. Walking every cluster instead took 20 seconds on a film read cold.
        Source? file = Source.Open(source, cancellationToken, headerOnly: true);
        if (file?.Video is not null && file.FindKeyframeFromCues(file.ToUnits(markIn)) is { } cued) return file.ToTime(cued);

        file = Source.Open(source, cancellationToken);
        if (file?.Video is null) return null;
        return file.FindKeyframe(file.ToUnits(markIn)) is { } start ? file.ToTime(start.Time) : null;
    }

    /// <summary>
    /// Writes the clip from the keyframe at or before <paramref name="markIn"/> to <paramref name="markOut"/> into
    /// <paramref name="destination"/>, which is emptied first.
    /// </summary>
    /// <param name="audioTrack">The Matroska TrackNumber of the audio to keep, or null for none.</param>
    /// <param name="subtitleTrack">The Matroska TrackNumber of the subtitle to keep, or null for none.</param>
    public static ClipOutcome Write(Stream source, Stream destination, TimeSpan markIn, TimeSpan markOut,
        ulong? audioTrack, ulong? subtitleTrack, CancellationToken cancellationToken = default)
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
        Track? subtitle = file.Tracks.FirstOrDefault(t => t.Number == subtitleTrack && t.Type == SubtitleType);
        Track[] kept = new[] { video, audio, subtitle }.OfType<Track>().ToArray();
        bool keepFonts = subtitle?.CodecId is "S_TEXT/ASS" or "S_TEXT/SSA" or "S_ASS" or "S_SSA";

        destination.SetLength(0);
        Writer output = new(destination);
        output.Raw(file.ReadRange(0, file.HeaderEnd));

        output.Id(SegmentId);
        long segmentSize = output.Position;
        output.Raw([0x01, 0, 0, 0, 0, 0, 0, 0]);
        long segmentStart = output.Position;

        // The seek head points at what follows; the positions are filled in once they are known.
        uint[] sought = keepFonts && file.Attachments is not null ? [InfoId, TracksId, AttachmentsId, CuesId] : [InfoId, TracksId, CuesId];
        Dictionary<uint, long> seekSlots = [];
        output.Master(SeekHeadId, () =>
        {
            foreach (uint id in sought)
            {
                output.Master(SeekId, () =>
                {
                    output.Binary(SeekIdId, IdBytes(id));
                    output.Id(SeekPositionId);
                    output.Size(8);
                    seekSlots[id] = output.Position;
                    output.Raw(new byte[8]);
                });
            }
        });

        output.Patch(seekSlots[InfoId], output.Position - segmentStart);
        long durationSlot = 0;
        output.Master(InfoId, () =>
        {
            output.Uint(TimestampScaleId, (ulong)file.TimestampScale);
            output.Id(DurationId);
            output.Size(8);
            durationSlot = output.Position;
            output.Raw(new byte[8]);
            if (file.Title is { Length: > 0 } title) output.Binary(TitleId, title);
            output.Binary(MuxingAppId, Encoding.UTF8.GetBytes("Screenbox"));
            output.Binary(WritingAppId, Encoding.UTF8.GetBytes("Screenbox"));
        });

        output.Patch(seekSlots[TracksId], output.Position - segmentStart);
        output.Master(TracksId, () =>
        {
            foreach (Track track in kept)
            {
                output.Master(TrackEntryId, () =>
                {
                    bool isSubtitle = track == subtitle;
                    foreach ((uint id, byte[] raw) in track.Children)
                    {
                        if (!isSubtitle || id != FlagDefaultId) output.Raw(raw);
                    }

                    // The subtitle was showing while the clip was marked, so players should show it too. The video and
                    // audio are the clip's only tracks of their kind and keep the source's flags.
                    if (isSubtitle) output.Uint(FlagDefaultId, 1);
                });
            }
        });

        if (keepFonts && file.Attachments is { } attachments)
        {
            output.Patch(seekSlots[AttachmentsId], output.Position - segmentStart);
            output.Master(AttachmentsId, () =>
            {
                foreach ((long offset, long length) in file.FontAttachments(attachments))
                {
                    output.Raw(file.ReadRange(offset, offset + length));
                }
            });
        }

        HashSet<ulong> keptNumbers = kept.Select(t => t.Number).ToHashSet();
        List<(long Time, long ClusterPosition)> cues = [];
        long lastVideo = 0;
        bool videoDone = false;

        // A block may sit up to 32768 units either side of its cluster's time, and muxers do place subtitles and audio
        // well away from the video around them, so every cluster that could hold a block in range is read.
        int first = Math.Min(start.Cluster, Math.Max(0, file.Clusters.FindIndex(c => c.Timestamp > start.Time - BlockReach)));
        int stop = file.Clusters.FindIndex(c => c.Timestamp >= end + BlockReach) is var after and >= 0 ? after : file.Clusters.Count;

        // Subtitles are gathered first and placed in the clip by their own time: a muxer may store them half a minute
        // from the video around them, and a player drops a subtitle it reaches after its time has passed.
        List<(long Time, byte[] Raw, int TimestampOffset)> subtitles = [];
        for (int i = first; subtitle is not null && i < stop; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] data = file.ReadRange(file.Clusters[i].DataStart, file.Clusters[i].End);
            foreach (Block block in ParseBlocks(data, file.Clusters[i].Timestamp))
            {
                if (block.Track != subtitle.Number || block.Time < start.Time || block.Time >= end) continue;
                subtitles.Add((block.Time - start.Time, data.AsSpan(block.Offset, block.Length).ToArray(), block.TimestampOffset - block.Offset));
            }
        }

        subtitles = [.. subtitles.OrderBy(s => s.Time)];
        int nextSubtitle = 0;

        // Writes one cluster: the subtitles due by its last block, then its own blocks. False when a time cannot be stored.
        bool WriteCluster(long clusterTime, byte[] data, List<(int Offset, int Length, long Time, bool IsVideoKey)> blocks, long upTo)
        {
            int from = nextSubtitle;
            while (nextSubtitle < subtitles.Count && subtitles[nextSubtitle].Time <= upTo) nextSubtitle++;
            if (blocks.Count == 0 && from == nextSubtitle) return true;
            for (int s = from; s < nextSubtitle; s++)
            {
                long relative = subtitles[s].Time - clusterTime;
                if (relative is < short.MinValue or > short.MaxValue) return false;
                BinaryPrimitives.WriteInt16BigEndian(subtitles[s].Raw.AsSpan(subtitles[s].TimestampOffset, 2), (short)relative);
            }

            long clusterPosition = output.Position - segmentStart;
            output.Master(ClusterId, () =>
            {
                output.Uint(ClusterTimestampId, (ulong)clusterTime);
                for (int s = from; s < nextSubtitle; s++) output.Raw(subtitles[s].Raw);
                foreach ((int offset, int length, _, _) in blocks) output.Raw(data.AsSpan(offset, length));
            });
            cues.AddRange(blocks.Where(b => b.IsVideoKey).Select(b => (b.Time, clusterPosition)));
            return true;
        }

        for (int i = first; i < stop; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Cluster cluster = file.Clusters[i];
            byte[] data = file.ReadRange(cluster.DataStart, cluster.End);
            long clusterTime = Math.Max(0, cluster.Timestamp - start.Time);
            List<(int Offset, int Length, long Time, bool IsVideoKey)> blocks = [];
            foreach (Block block in ParseBlocks(data, cluster.Timestamp))
            {
                if (!keptNumbers.Contains(block.Track) || block.Track == subtitle?.Number) continue;
                if (block.Track == video.Number)
                {
                    // Video starts at the keyframe in file order: anything before it may depend on frames left out.
                    if (i < start.Cluster || (i == start.Cluster && block.Offset < start.Offset)) continue;
                    if (videoDone || block.Time < start.Time) continue;
                    if (block.Time >= end)
                    {
                        videoDone = true;
                        continue;
                    }

                    lastVideo = Math.Max(lastVideo, block.Time - start.Time);
                }
                else if (block.Time < start.Time || block.Time >= end)
                {
                    continue;
                }

                long relative = block.Time - start.Time - clusterTime;
                if (relative is < short.MinValue or > short.MaxValue) return ClipOutcome.CannotCut;
                BinaryPrimitives.WriteInt16BigEndian(data.AsSpan(block.TimestampOffset, 2), (short)relative);
                blocks.Add((block.Offset, block.Length, block.Time - start.Time, block.Track == video.Number && block.IsKeyframe));
            }

            if (!WriteCluster(clusterTime, data, blocks, blocks.Count == 0 ? -1 : blocks.Max(b => b.Time))) return ClipOutcome.CannotCut;
        }

        // Subtitles timed after the last frame, each run in a cluster of its own time.
        while (nextSubtitle < subtitles.Count)
        {
            long clusterTime = subtitles[nextSubtitle].Time;
            WriteCluster(clusterTime, [], [], clusterTime + short.MaxValue);
        }

        if (cues.Count == 0) return ClipOutcome.NothingInRange;

        output.Patch(seekSlots[CuesId], output.Position - segmentStart);
        output.Master(CuesId, () =>
        {
            foreach ((long time, long position) in cues)
            {
                output.Master(CuePointId, () =>
                {
                    output.Uint(CueTimeId, (ulong)time);
                    output.Master(CueTrackPositionsId, () =>
                    {
                        output.Uint(CueTrackId, video.Number);
                        output.Uint(CueClusterPositionId, (ulong)position);
                    });
                });
            }
        });

        long frame = video.DefaultDurationNs is { } ns ? ns / file.TimestampScale : 0;
        output.PatchDouble(durationSlot, lastVideo + frame);
        output.Patch(segmentSize, output.Position - segmentStart, sizeMarker: true);
        destination.Flush();
        return ClipOutcome.Saved;
    }

    private static byte[] IdBytes(uint id)
    {
        int length = id > 0xFFFFFF ? 4 : id > 0xFFFF ? 3 : id > 0xFF ? 2 : 1;
        byte[] bytes = new byte[length];
        for (int i = 0; i < length; i++) bytes[i] = (byte)(id >> (8 * (length - 1 - i)));
        return bytes;
    }

    /// <summary>Reads an element header from <paramref name="data"/>. Size is -1 for "unknown".</summary>
    private static bool TryReadHeader(ReadOnlySpan<byte> data, ref int position, out uint id, out long size)
    {
        id = 0;
        size = 0;
        if (position >= data.Length || data[position] == 0) return false;
        int idLength = System.Numerics.BitOperations.LeadingZeroCount((uint)data[position]) - 23;
        if (idLength > 4 || position + idLength > data.Length) return false;
        for (int i = 0; i < idLength; i++) id = (id << 8) | data[position + i];
        position += idLength;
        if (!TryReadVint(data, ref position, out size, out bool unknown)) return false;
        if (unknown) size = -1;
        return true;
    }

    private static bool TryReadVint(ReadOnlySpan<byte> data, ref int position, out long value, out bool unknown)
    {
        value = 0;
        unknown = false;
        if (position >= data.Length || data[position] == 0) return false;
        int length = System.Numerics.BitOperations.LeadingZeroCount((uint)data[position]) - 23;
        if (position + length > data.Length) return false;
        value = data[position] & (0xFF >> length);
        bool allOnes = value == 0xFF >> length;
        for (int i = 1; i < length; i++)
        {
            value = (value << 8) | data[position + i];
            allOnes &= data[position + i] == 0xFF;
        }

        position += length;
        unknown = allOnes;
        return true;
    }

    private static ulong ReadUint(ReadOnlySpan<byte> data)
    {
        ulong value = 0;
        foreach (byte b in data) value = (value << 8) | b;
        return value;
    }

    /// <summary>The children of a master element held in memory, each with its raw bytes.</summary>
    private static IEnumerable<(uint Id, int DataStart, int Size, int Start)> Children(byte[] data, int from, int to)
    {
        int position = from;
        while (position < to)
        {
            int start = position;
            if (!TryReadHeader(data, ref position, out uint id, out long size) || size < 0 || position + size > to) yield break;
            yield return (id, position, (int)size, start);
            position += (int)size;
        }
    }

    /// <param name="DataEnd">Where the block's frame data ends.</param>
    /// <param name="Duration">The BlockDuration, when the block has one.</param>
    private readonly record struct Block(ulong Track, long Time, bool IsKeyframe, int Offset, int Length, int TimestampOffset, int DataEnd, long? Duration);

    /// <summary>The blocks in a cluster's data, in file order.</summary>
    private static IEnumerable<Block> ParseBlocks(byte[] data, long clusterTimestamp)
    {
        foreach ((uint id, int dataStart, int size, int start) in Children(data, 0, data.Length))
        {
            int blockStart = dataStart, blockEnd = dataStart + size;
            long? duration = null;
            bool isKeyframe;
            if (id == SimpleBlockId)
            {
                if (size < 4) continue;
                isKeyframe = false;
            }
            else if (id == BlockGroupId)
            {
                blockStart = -1;
                bool referencesOthers = false;
                foreach ((uint childId, int childData, int childSize, _) in Children(data, dataStart, dataStart + size))
                {
                    if (childId == BlockId && childSize >= 4) (blockStart, blockEnd) = (childData, childData + childSize);
                    if (childId == BlockDurationId && childSize <= 8) duration = (long)ReadUint(data.AsSpan(childData, childSize));
                    referencesOthers |= childId == ReferenceBlockId;
                }

                if (blockStart < 0) continue;
                isKeyframe = !referencesOthers;
            }
            else
            {
                continue;
            }

            int position = blockStart;
            if (!TryReadVint(data, ref position, out long track, out _) || position + 3 > data.Length) continue;
            short relative = BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(position, 2));
            if (id == SimpleBlockId) isKeyframe = (data[position + 2] & 0x80) != 0;
            yield return new Block((ulong)track, clusterTimestamp + relative, isKeyframe, start, dataStart + size - start, position, blockEnd, duration);
        }
    }

    private sealed record Track(ulong Number, ulong Type, string CodecId, long? DefaultDurationNs, List<(uint Id, byte[] Raw)> Children);

    private sealed record Cluster(long DataStart, long End, long Timestamp);

    private sealed record Keyframe(int Cluster, int Offset, long Time);

    /// <summary>The parts of the source a clip needs, read once.</summary>
    private sealed class Source
    {
        private readonly Stream _stream;

        private Source(Stream stream) => _stream = stream;

        public long HeaderEnd { get; private set; }
        public long TimestampScale { get; private set; } = 1_000_000;
        public byte[]? Title { get; private set; }
        public List<Track> Tracks { get; } = [];
        public Track? Video => Tracks.Where(t => t.Type == VideoType).OrderBy(t => t.Number).FirstOrDefault();
        public (long Start, long End)? Attachments { get; private set; }
        public List<Cluster> Clusters { get; } = [];
        public bool HasUnknownSizeCluster { get; private set; }
        private long _segmentStart;
        private long? _cuesPosition;

        // Rounded, so a time from ToTime, or a tick short of one, comes back to the same unit.
        public long ToUnits(TimeSpan time) => (long)Math.Round(time.Ticks * 100 / (double)TimestampScale);

        public TimeSpan ToTime(long units) => TimeSpan.FromTicks((long)(units * (double)TimestampScale / 100));

        /// <summary>Null when the stream is not Matroska or WebM.</summary>
        /// <param name="headerOnly">Whether to stop at the first cluster, which leaves <see cref="Clusters"/> empty.</param>
        public static Source? Open(Stream stream, CancellationToken cancellationToken, bool headerOnly = false)
        {
            if (!stream.CanRead || !stream.CanSeek) return null;
            Source source = new(stream);
            if (!source.TryReadHeaderAt(0, out uint id, out long size, out long dataStart) || id != EbmlHeaderId || size < 0) return null;

            byte[] header = source.ReadRange(dataStart, dataStart + size);
            string? docType = Children(header, 0, header.Length).Where(c => c.Id == DocTypeId)
                .Select(c => Encoding.ASCII.GetString(header, c.DataStart, c.Size).TrimEnd('\0')).FirstOrDefault();
            if (docType is not ("matroska" or "webm")) return null;
            source.HeaderEnd = dataStart + size;

            if (!source.TryReadHeaderAt(source.HeaderEnd, out id, out size, out long segmentStart) || id != SegmentId) return null;
            long segmentEnd = size < 0 ? stream.Length : Math.Min(stream.Length, segmentStart + size);
            source._segmentStart = segmentStart;

            long position = segmentStart;
            while (position < segmentEnd && source.TryReadHeaderAt(position, out id, out size, out dataStart))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (size < 0)
                {
                    if (id == ClusterId) source.HasUnknownSizeCluster = true;
                    break;
                }

                long end = dataStart + size;
                if (headerOnly && id == ClusterId) break;
                switch (id)
                {
                    case SeekHeadId:
                        source.ReadSeekHead(source.ReadRange(dataStart, end));
                        break;
                    case CuesId:
                        source._cuesPosition = position;
                        break;
                    case InfoId:
                        source.ReadInfo(source.ReadRange(dataStart, end));
                        break;
                    case TracksId:
                        source.ReadTracks(source.ReadRange(dataStart, end));
                        break;
                    case AttachmentsId:
                        source.Attachments = (dataStart, end);
                        break;
                    case ClusterId:
                        source.Clusters.Add(new Cluster(dataStart, end, source.ReadClusterTimestamp(dataStart, end)));
                        break;
                }

                position = end;
            }

            return source.Tracks.Count > 0 ? source : null;
        }

        /// <summary>The last video keyframe at or before <paramref name="time"/>, or the first one when none is.</summary>
        public Keyframe? FindKeyframe(long time)
        {
            if (Video is not { } video) return null;
            int last = Clusters.FindLastIndex(c => c.Timestamp <= time);
            for (int i = Math.Max(0, last); i >= 0; i--)
            {
                Block? found = null;
                foreach (Block block in ParseBlocks(ReadRange(Clusters[i].DataStart, Clusters[i].End), Clusters[i].Timestamp))
                {
                    if (block.Track == video.Number && block.IsKeyframe && block.Time <= time) found = block;
                }

                if (found is { } key) return new Keyframe(i, key.Offset, key.Time);
            }

            for (int i = 0; i < Clusters.Count; i++)
            {
                foreach (Block block in ParseBlocks(ReadRange(Clusters[i].DataStart, Clusters[i].End), Clusters[i].Timestamp))
                {
                    if (block.Track == video.Number && block.IsKeyframe) return new Keyframe(i, block.Offset, block.Time);
                }
            }

            return null;
        }

        /// <summary>
        /// The time of the last video keyframe at or before <paramref name="time"/>, found through the Cues. Null when the
        /// file has no Cues for the video, or none that early.
        /// </summary>
        public long? FindKeyframeFromCues(long time)
        {
            if (_cuesPosition is not { } at || Video is not { } video) return null;
            if (!TryReadHeaderAt(at, out uint id, out long size, out long dataStart) || id != CuesId || size < 0) return null;
            byte[] cues = ReadRange(dataStart, dataStart + size);
            long? cueTime = null, cluster = null;
            foreach ((uint _, int pointStart, int pointSize, int _) in Children(cues, 0, cues.Length).Where(c => c.Id == CuePointId))
            {
                long? pointTime = null, position = null;
                foreach ((uint childId, int childStart, int childSize, int _) in Children(cues, pointStart, pointStart + pointSize))
                {
                    if (childId == CueTimeId) pointTime = (long)ReadUint(cues.AsSpan(childStart, childSize));
                    if (childId != CueTrackPositionsId) continue;
                    ulong track = 0;
                    long? clusterPosition = null;
                    foreach ((uint fieldId, int fieldStart, int fieldSize, int _) in Children(cues, childStart, childStart + childSize))
                    {
                        if (fieldId == CueTrackId) track = ReadUint(cues.AsSpan(fieldStart, fieldSize));
                        if (fieldId == CueClusterPositionId) clusterPosition = (long)ReadUint(cues.AsSpan(fieldStart, fieldSize));
                    }

                    if (track == video.Number) position = clusterPosition;
                }

                if (pointTime <= time && position is not null && !(pointTime < cueTime)) (cueTime, cluster) = (pointTime, position);
            }

            if (cueTime is not { } found || cluster is not { } offset) return null;

            // A keyframe later in the same cluster may still come before the mark.
            if (!TryReadHeaderAt(_segmentStart + offset, out id, out size, out dataStart) || id != ClusterId || size < 0) return found;
            long end = dataStart + size;
            foreach (Block block in ParseBlocks(ReadRange(dataStart, end), ReadClusterTimestamp(dataStart, end)))
            {
                if (block.Track == video.Number && block.IsKeyframe && block.Time <= time && block.Time > found) found = block.Time;
            }

            return found;
        }

        /// <summary>The AttachedFile elements that are fonts, as offsets in the source.</summary>
        public IEnumerable<(long Offset, long Length)> FontAttachments((long Start, long End) attachments)
        {
            long position = attachments.Start;
            while (position < attachments.End && TryReadHeaderAt(position, out uint id, out long size, out long dataStart) && size >= 0)
            {
                long end = dataStart + size;
                if (id == AttachedFileId && IsFont(dataStart, end)) yield return (position, end - position);
                position = end;
            }
        }

        public byte[] ReadRange(long start, long end)
        {
            if (end - start > int.MaxValue) throw new InvalidDataException("Element is too large to copy.");
            byte[] data = new byte[end - start];
            _stream.Position = start;
            _stream.ReadExactly(data);
            return data;
        }

        private bool IsFont(long start, long end)
        {
            string name = string.Empty, mime = string.Empty;
            long position = start;
            while (position < end && TryReadHeaderAt(position, out uint id, out long size, out long dataStart) && size >= 0)
            {
                if (size < 1024 && id == FileNameId) name = Encoding.UTF8.GetString(ReadRange(dataStart, dataStart + size));
                if (size < 1024 && id == FileMimeTypeId) mime = Encoding.ASCII.GetString(ReadRange(dataStart, dataStart + size));
                position = dataStart + size;
            }

            return mime.Contains("font", StringComparison.OrdinalIgnoreCase)
                || mime.Contains("opentype", StringComparison.OrdinalIgnoreCase)
                || mime.Contains("sfnt", StringComparison.OrdinalIgnoreCase)
                || Path.GetExtension(name.TrimEnd('\0')).ToLowerInvariant() is ".ttf" or ".otf" or ".ttc" or ".otc";
        }

        private bool TryReadHeaderAt(long position, out uint id, out long size, out long dataStart)
        {
            Span<byte> buffer = stackalloc byte[12];
            _stream.Position = position;
            int read = _stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            int offset = 0;
            bool ok = TryReadHeader(buffer[..read], ref offset, out id, out size);
            dataStart = position + offset;
            return ok;
        }

        private long ReadClusterTimestamp(long start, long end)
        {
            long position = start;
            while (position < end && TryReadHeaderAt(position, out uint id, out long size, out long dataStart) && size is >= 0 and <= 8)
            {
                if (id == ClusterTimestampId) return (long)ReadUint(ReadRange(dataStart, dataStart + size));
                position = dataStart + size;
            }

            throw new InvalidDataException("A cluster has no timestamp.");
        }

        /// <summary>Notes where the Cues are, which most files keep after the clusters.</summary>
        private void ReadSeekHead(byte[] seekHead)
        {
            foreach ((uint id, int dataStart, int size, _) in Children(seekHead, 0, seekHead.Length))
            {
                if (id != SeekId) continue;
                uint target = 0;
                long? position = null;
                foreach ((uint childId, int childStart, int childSize, _) in Children(seekHead, dataStart, dataStart + size))
                {
                    if (childId == SeekIdId) target = (uint)ReadUint(seekHead.AsSpan(childStart, childSize));
                    if (childId == SeekPositionId) position = (long)ReadUint(seekHead.AsSpan(childStart, childSize));
                }

                if (target == CuesId && position is { } offset) _cuesPosition ??= _segmentStart + offset;
            }
        }

        private void ReadInfo(byte[] info)
        {
            foreach ((uint id, int dataStart, int size, _) in Children(info, 0, info.Length))
            {
                if (id == TimestampScaleId && size is > 0 and <= 8) TimestampScale = Math.Max(1, (long)ReadUint(info.AsSpan(dataStart, size)));
                if (id == TitleId) Title = info.AsSpan(dataStart, size).ToArray();
            }
        }

        private void ReadTracks(byte[] tracks)
        {
            foreach ((uint id, int dataStart, int size, _) in Children(tracks, 0, tracks.Length))
            {
                if (id != TrackEntryId) continue;
                ulong number = 0, type = 0;
                long? defaultDuration = null;
                string codec = string.Empty;
                List<(uint, byte[])> children = [];
                foreach ((uint childId, int childData, int childSize, int childStart) in Children(tracks, dataStart, dataStart + size))
                {
                    ReadOnlySpan<byte> value = tracks.AsSpan(childData, childSize);
                    if (childId == TrackNumberId) number = ReadUint(value);
                    if (childId == TrackTypeId) type = ReadUint(value);
                    if (childId == CodecIdId) codec = Encoding.ASCII.GetString(value).TrimEnd('\0');
                    if (childId == DefaultDurationId) defaultDuration = (long)ReadUint(value);
                    children.Add((childId, tracks.AsSpan(childStart, childData + childSize - childStart).ToArray()));
                }

                if (number > 0) Tracks.Add(new Track(number, type, codec, defaultDuration, children));
            }
        }
    }

    /// <summary>Writes EBML elements, sizing master elements once their children are written.</summary>
    private sealed class Writer(Stream stream)
    {
        public long Position => stream.Position;

        public void Raw(ReadOnlySpan<byte> bytes) => stream.Write(bytes);

        public void Id(uint id) => Raw(IdBytes(id));

        public void Size(long size)
        {
            int length = 1;
            while (length < 8 && size >= (1L << (7 * length)) - 1) length++;
            Span<byte> bytes = stackalloc byte[length];
            for (int i = 0; i < length; i++) bytes[i] = (byte)(size >> (8 * (length - 1 - i)));
            bytes[0] |= (byte)(0x80 >> (length - 1));
            Raw(bytes);
        }

        public void Uint(uint id, ulong value)
        {
            int length = 1;
            while (length < 8 && value >> (8 * length) != 0) length++;
            Id(id);
            Size(length);
            Span<byte> bytes = stackalloc byte[length];
            for (int i = 0; i < length; i++) bytes[i] = (byte)(value >> (8 * (length - 1 - i)));
            Raw(bytes);
        }

        public void Binary(uint id, ReadOnlySpan<byte> value)
        {
            Id(id);
            Size(value.Length);
            Raw(value);
        }

        /// <summary>Writes a master element with an eight-byte size, filled in after its children.</summary>
        public void Master(uint id, Action writeChildren)
        {
            Id(id);
            long sizeAt = Position;
            Raw([0x01, 0, 0, 0, 0, 0, 0, 0]);
            long start = Position;
            writeChildren();
            Patch(sizeAt, Position - start, sizeMarker: true);
        }

        /// <summary>Overwrites eight bytes at <paramref name="at"/> with <paramref name="value"/>.</summary>
        public void Patch(long at, long value, bool sizeMarker = false)
        {
            long end = Position;
            Span<byte> bytes = stackalloc byte[8];
            BinaryPrimitives.WriteInt64BigEndian(bytes, value);
            if (sizeMarker) bytes[0] = 0x01;
            stream.Position = at;
            Raw(bytes);
            stream.Position = end;
        }

        public void PatchDouble(long at, double value)
        {
            long end = Position;
            Span<byte> bytes = stackalloc byte[8];
            BinaryPrimitives.WriteDoubleBigEndian(bytes, value);
            stream.Position = at;
            Raw(bytes);
            stream.Position = end;
        }
    }
}
