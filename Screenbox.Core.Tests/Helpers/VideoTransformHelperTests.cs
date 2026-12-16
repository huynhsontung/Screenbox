using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public class VideoTransformHelperTests
{
    [Test]
    [Arguments(0, 0)]
    [Arguments(90, 90)]
    [Arguments(180, 180)]
    [Arguments(270, 270)]
    [Arguments(360, 0)]
    [Arguments(450, 90)]
    [Arguments(-90, 270)]
    [Arguments(-180, 180)]
    [Arguments(-270, 90)]
    [Arguments(45, 0)]
    public async Task NormalizeRotation_ReturnsExpectedDegrees(int input, int expected)
    {
        await Assert.That(VideoTransformHelper.NormalizeRotation(input)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(VideoTransform.Normal, 90, VideoTransform.Rotate90)]
    [Arguments(VideoTransform.Rotate90, 90, VideoTransform.Rotate180)]
    [Arguments(VideoTransform.Rotate180, 90, VideoTransform.Rotate270)]
    [Arguments(VideoTransform.Rotate270, 90, VideoTransform.Normal)]
    [Arguments(VideoTransform.Normal, -90, VideoTransform.Rotate270)]
    [Arguments(VideoTransform.Rotate90, -90, VideoTransform.Normal)]
    [Arguments(VideoTransform.FlipHorizontal, 90, VideoTransform.AntiTranspose)]
    [Arguments(VideoTransform.AntiTranspose, 90, VideoTransform.FlipVertical)]
    [Arguments(VideoTransform.FlipVertical, 90, VideoTransform.Transpose)]
    [Arguments(VideoTransform.Transpose, 90, VideoTransform.FlipHorizontal)]
    [Arguments(VideoTransform.FlipHorizontal, -90, VideoTransform.Transpose)]
    [Arguments(VideoTransform.Transpose, -90, VideoTransform.FlipVertical)]
    [Arguments(VideoTransform.Normal, 0, VideoTransform.Normal)]
    [Arguments(VideoTransform.Rotate90, 45, VideoTransform.Rotate90)]
    public async Task RotateBy_ReturnsExpectedTransform(
        VideoTransform current,
        int degrees,
        VideoTransform expected)
    {
        VideoTransform actual = VideoTransformHelper.RotateBy(current, degrees);
        await Assert.That(actual).IsEqualTo(expected);
    }

    [Test]
    [Arguments(VideoTransform.Normal, VideoTransform.FlipHorizontal)]
    [Arguments(VideoTransform.FlipHorizontal, VideoTransform.Normal)]
    [Arguments(VideoTransform.Rotate90, VideoTransform.Transpose)]
    [Arguments(VideoTransform.Transpose, VideoTransform.Rotate90)]
    [Arguments(VideoTransform.Rotate180, VideoTransform.FlipVertical)]
    [Arguments(VideoTransform.FlipVertical, VideoTransform.Rotate180)]
    [Arguments(VideoTransform.Rotate270, VideoTransform.AntiTranspose)]
    [Arguments(VideoTransform.AntiTranspose, VideoTransform.Rotate270)]
    public async Task FlipHorizontal_ReturnsExpectedTransform(
        VideoTransform current,
        VideoTransform expected)
    {
        VideoTransform actual = VideoTransformHelper.FlipHorizontal(current);
        await Assert.That(actual).IsEqualTo(expected);
    }

    [Test]
    [Arguments(VideoTransform.Normal, VideoTransform.FlipVertical)]
    [Arguments(VideoTransform.FlipVertical, VideoTransform.Normal)]
    [Arguments(VideoTransform.FlipHorizontal, VideoTransform.Rotate180)]
    [Arguments(VideoTransform.Rotate180, VideoTransform.FlipHorizontal)]
    [Arguments(VideoTransform.Rotate90, VideoTransform.AntiTranspose)]
    [Arguments(VideoTransform.AntiTranspose, VideoTransform.Rotate90)]
    [Arguments(VideoTransform.Rotate270, VideoTransform.Transpose)]
    [Arguments(VideoTransform.Transpose, VideoTransform.Rotate270)]
    public async Task FlipVertical_ReturnsExpectedTransform(
        VideoTransform current,
        VideoTransform expected)
    {
        VideoTransform actual = VideoTransformHelper.FlipVertical(current);
        await Assert.That(actual).IsEqualTo(expected);
    }

    [Test]
    [Arguments(VideoTransform.Normal, false)]
    [Arguments(VideoTransform.FlipHorizontal, false)]
    [Arguments(VideoTransform.FlipVertical, false)]
    [Arguments(VideoTransform.Rotate180, false)]
    [Arguments(VideoTransform.Transpose, true)]
    [Arguments(VideoTransform.Rotate270, true)]
    [Arguments(VideoTransform.Rotate90, true)]
    [Arguments(VideoTransform.AntiTranspose, true)]
    public async Task SwapsDimensions_ReturnsExpectedResult(VideoTransform transform, bool expected)
    {
        await Assert.That(VideoTransformHelper.SwapsDimensions(transform)).IsEqualTo(expected);
    }
}
