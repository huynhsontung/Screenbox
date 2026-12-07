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
        int position = vlcAudioIds.Order().ToList().IndexOf(selectedId);
        return position >= 0 && vlcAudioIds.Count == audio.Length ? audio[position] : null;
    }
}
