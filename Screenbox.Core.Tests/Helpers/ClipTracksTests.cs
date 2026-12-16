using Screenbox.Core.Helpers;
using Screenbox.Core.Models;

namespace Screenbox.Core.Tests.Helpers;

public sealed class ClipTracksTests
{
    private static MatroskaTrack Track(ulong number, ulong type) => new() { Number = number, Type = type };

    // TrackNumbers 1, 3, 4 and 5 get ES ids 0 to 3, so audio tracks 3 and 5 are ES ids 1 and 3.
    private static readonly MatroskaTrack[] Tracks = [Track(5, 2), Track(1, 1), Track(4, 0x11), Track(3, 2)];

    [Test]
    public async Task Audio_IsTheNthAudioTrackByTrackNumber()
    {
        await Assert.That(ClipTracks.Audio([1, 3], 1, Tracks)).IsEqualTo(3UL);
        await Assert.That(ClipTracks.Audio([3, 1], 3, Tracks)).IsEqualTo(5UL);
    }

    [Test]
    public async Task Audio_IsNullWhenTheListsDoNotLineUp()
    {
        await Assert.That(ClipTracks.Audio([1], 1, Tracks)).IsNull();
        await Assert.That(ClipTracks.Audio([1, 3], 7, Tracks)).IsNull();
    }
}
