using System;
using System.Collections.Generic;
using System.Linq;
using Windows.Foundation;

namespace Screenbox.Core.Helpers;

/// <summary>The shapes of the Expressive play bar's seek track.</summary>
public static class SeekTrackGeometry
{
    /// <summary>The ripple's height either side of the middle at full strength.</summary>
    public const double RippleAmplitude = 3.2;

    /// <summary>The clear space each side of the middle of the handle.</summary>
    public const double HandleGap = 9;

    private const double RippleWavelength = 36;
    private const double RippleFade = 24;
    private const double RippleStep = 3;
    private const double ChapterGap = 4;

    // Short enough to show a chapter of its own, long enough that a file with hundreds is not all gaps.
    private const double MinSegment = 12;

    /// <summary>Splits the track at the chapters, with a gap at each split.</summary>
    /// <param name="chapterStarts">Where each chapter starts, as a share of the length.</param>
    /// <param name="width">The width of the track.</param>
    public static List<(double Start, double End)> GetSegments(IEnumerable<double> chapterStarts, double width)
    {
        List<(double Start, double End)> segments = [];
        if (!(width > 0)) return segments;

        double start = 0;
        foreach (double split in chapterStarts.Select(share => share * width).Order())
        {
            if (split - start < MinSegment || width - split < MinSegment) continue;
            segments.Add((start, split - (ChapterGap / 2)));
            start = split + (ChapterGap / 2);
        }

        segments.Add((start, width));
        return segments;
    }

    /// <summary>
    /// Gets the middle of the line drawn over a stretch: a ripple that fades to flat at both ends, or a straight line
    /// when the amplitude is 0. It stops short of the ends by the line's round caps, and a stretch too short to hold
    /// them gets no line.
    /// </summary>
    public static List<Point> GetLine(double start, double end, double middle, double amplitude, double cap)
    {
        double first = start + cap;
        double last = end - cap;
        List<Point> points = [];
        if (!(last > first)) return points;

        if (amplitude > 0)
        {
            for (double x = first; x < last; x += RippleStep)
            {
                double strength = Math.Min(1, Math.Min(x - start, end - x) / RippleFade);
                points.Add(new Point(x, middle + (Math.Sin(x / RippleWavelength * 2 * Math.PI) * amplitude * strength)));
            }
        }
        else
        {
            points.Add(new Point(first, middle));
        }

        points.Add(new Point(last, middle));
        return points;
    }
}
