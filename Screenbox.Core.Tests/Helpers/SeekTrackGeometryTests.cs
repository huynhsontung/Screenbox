using Screenbox.Core.Helpers;
using Windows.Foundation;

namespace Screenbox.Core.Tests.Helpers;

public sealed class SeekTrackGeometryTests
{
    [Test]
    public async Task GetSegments_LeavesAGapAtEachChapter()
    {
        List<(double Start, double End)> segments = SeekTrackGeometry.GetSegments([0, 0.5, 0.25], 1000);

        await Assert.That(segments.SequenceEqual([(0d, 248d), (252d, 498d), (502d, 1000d)])).IsTrue();
    }

    [Test]
    public async Task GetSegments_StaysVisibleWithHundredsOfChapters()
    {
        List<(double Start, double End)> segments = SeekTrackGeometry.GetSegments(Enumerable.Range(0, 500).Select(i => i / 500d), 600);

        await Assert.That(segments.All(segment => segment.End - segment.Start >= 8)).IsTrue();
        await Assert.That(segments[0].Start).IsEqualTo(0d);
        await Assert.That(segments[^1].End).IsEqualTo(600d);
    }

    [Test]
    [Arguments(0d)]
    [Arguments(-1d)]
    [Arguments(double.NaN)]
    public async Task GetSegments_HasNothingToDrawWithoutAWidth(double width)
    {
        await Assert.That(SeekTrackGeometry.GetSegments([0.5], width).Count).IsEqualTo(0);
    }

    [Test]
    public async Task GetLine_IsStraightWithoutARipple()
    {
        List<Point> line = SeekTrackGeometry.GetLine(10, 200, 20, 0, 3);

        await Assert.That(line.SequenceEqual([new Point(13, 20), new Point(197, 20)])).IsTrue();
    }

    [Test]
    public async Task GetLine_RipplesInTheMiddleAndIsNearlyFlatAtTheEnds()
    {
        List<Point> line = SeekTrackGeometry.GetLine(0, 400, 20, SeekTrackGeometry.RippleAmplitude, 3);

        await Assert.That(line.Max(point => Math.Abs(point.Y - 20))).IsBetween(3, SeekTrackGeometry.RippleAmplitude + 0.001);
        await Assert.That(Math.Abs(line[0].Y - 20)).IsLessThan(0.5);
        await Assert.That(line[^1]).IsEqualTo(new Point(397, 20));
    }

    [Test]
    [Arguments(4d)]
    [Arguments(0d)]
    [Arguments(-9d)]
    public async Task GetLine_HasNothingToDrawWhereTheCapsDoNotFit(double end)
    {
        await Assert.That(SeekTrackGeometry.GetLine(0, end, 20, SeekTrackGeometry.RippleAmplitude, 3).Count).IsEqualTo(0);
    }
}
