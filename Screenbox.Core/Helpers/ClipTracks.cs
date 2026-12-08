using System;
using System.Collections.Generic;
using System.Linq;
using Screenbox.Core.Models;

namespace Screenbox.Core.Helpers;

/// <summary>Finds the Matroska tracks a clip keeps: the audio and subtitle tracks that are playing.</summary>
public static class ClipTracks
{
    private const ulong AudioTrackType = 2;

    /// <summary>
    /// The audio track VLC is playing. VLC numbers the mkv demuxer's tracks in TrackNumber order (see
    /// <see cref="MatroskaSubtitleTrackMapper"/>), so the nth audio track by ES id is the nth by TrackNumber.
    /// </summary>
    /// <param name="vlcAudioIds">The ES ids of every audio track VLC reports.</param>
    /// <param name="selectedId">The ES id of the track that is playing.</param>
    /// <param name="tracks">Every track in the file.</param>
    /// <returns>The TrackNumber, or null when the lists do not line up.</returns>
    public static ulong? Audio(IReadOnlyList<int> vlcAudioIds, int selectedId, IReadOnlyList<MatroskaTrack> tracks)
    {
        ulong[] audio = tracks.Where(track => track.Type == AudioTrackType).Select(track => track.Number).Order().ToArray();
        return AudioPosition(vlcAudioIds, selectedId) is { } position && vlcAudioIds.Count == audio.Length ? audio[position] : null;
    }

    /// <summary>
    /// "Dolby" or "DTS" when a codec, as a Matroska CodecID or an MP4 sample entry type, is one that Screenbox plays but many
    /// editors, browsers and chats can't; otherwise null.
    /// </summary>
    public static string? LimitedAudioName(string? codec) => codec switch
    {
        null => null,
        _ when codec.StartsWith("A_DTS", StringComparison.Ordinal) || codec.StartsWith("dts", StringComparison.Ordinal) => "DTS",
        _ when codec.StartsWith("A_AC3", StringComparison.Ordinal) || codec.StartsWith("A_EAC3", StringComparison.Ordinal)
            || codec.StartsWith("A_TRUEHD", StringComparison.Ordinal) || codec is "ac-3" or "ec-3" or "ac-4" or "mlpa" => "Dolby",
        _ => null,
    };

    /// <summary>Where the playing track sits among VLC's audio tracks in ES id order, or null.</summary>
    /// <remarks>VLC's mp4 demuxer also adds tracks in track ID order, so this is the nth audio track by ID.</remarks>
    public static int? AudioPosition(IReadOnlyList<int> vlcAudioIds, int selectedId) =>
        vlcAudioIds.Order().ToList().IndexOf(selectedId) is var position and >= 0 ? position : null;
}
