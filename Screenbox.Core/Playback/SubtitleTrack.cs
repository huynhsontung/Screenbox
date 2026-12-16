using Screenbox.Core.Models;
using Windows.Media.Core;

namespace Screenbox.Core.Playback;

public sealed partial class SubtitleTrack : MediaTrack
{
    /// <summary>
    /// Gets what VLC reports about this track when it is embedded in the media file, or null for a
    /// subtitle file the user added. The subtitle resizer only ever works on embedded tracks.
    /// </summary>
    internal SubtitleTrackInfo? EmbeddedInfo { get; init; }

    public SubtitleTrack(string id = "", string? label = "", string language = "")
        : base(MediaTrackKind.TimedMetadata, id, label ?? string.Empty, language)
    {
    }

    public SubtitleTrack(TimedMetadataTrack track) : base(track)
    {
    }
}
