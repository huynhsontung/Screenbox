using Screenbox.Core.Enums;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Provides helper methods for normalizing video rotation angles and applying
/// screen-space rotation and flip operations to LibVLC <see cref="VideoTransform"/> values.
/// </summary>
public static class VideoTransformHelper
{
    /// <summary>
    /// Normalizes a clockwise rotation angle in degrees to 0, 90, 180, or 270.
    /// Non-right-angle values fall back to 0.
    /// </summary>
    /// <param name="rotationDegrees">The rotation angle in degrees.</param>
    /// <returns>The normalized angle: 0, 90, 180, or 270.</returns>
    public static int NormalizeRotation(int rotationDegrees)
    {
        int normalized = ((rotationDegrees % 360) + 360) % 360;
        return normalized is 0 or 90 or 180 or 270 ? normalized : 0;
    }

    /// <summary>
    /// Returns whether the specified <see cref="VideoTransform"/> swaps video width and height
    /// (i.e., 90° or 270° rotation, with or without flipping).
    /// </summary>
    /// <param name="transform">The transform to inspect.</param>
    /// <returns><see langword="true"/> if width and height are swapped; otherwise, <see langword="false"/>.</returns>
    public static bool SwapsDimensions(VideoTransform transform)
    {
        return transform is VideoTransform.Rotate90
            or VideoTransform.Rotate270
            or VideoTransform.Transpose
            or VideoTransform.AntiTranspose;
    }

    /// <summary>
    /// Applies a screen-space clockwise rotation (in 90° increments) to an existing
    /// <see cref="VideoTransform"/>.
    /// </summary>
    /// <param name="current">The current video transform.</param>
    /// <param name="degrees">The clockwise rotation delta in degrees (positive for CW, negative for CCW).</param>
    /// <returns>The resulting <see cref="VideoTransform"/>.</returns>
    public static VideoTransform RotateBy(VideoTransform current, int degrees)
    {
        int delta = NormalizeRotation(degrees);
        if (delta == 0)
        {
            return current;
        }

        (int angle, bool hFlip) = Decompose(current);
        // Since R(delta) * H = H * R(-delta) in D4, a mirrored transform rotates in the opposite direction.
        int nextAngle = hFlip
            ? NormalizeRotation(angle - delta)
            : NormalizeRotation(angle + delta);
        return FromCanonical(nextAngle, hFlip);
    }

    /// <summary>
    /// Applies a screen-space horizontal flip to an existing <see cref="VideoTransform"/>.
    /// </summary>
    /// <param name="current">The current video transform.</param>
    /// <returns>The resulting <see cref="VideoTransform"/>.</returns>
    public static VideoTransform FlipHorizontal(VideoTransform current)
    {
        (int angle, bool hFlip) = Decompose(current);
        return FromCanonical(angle, !hFlip);
    }

    /// <summary>
    /// Applies a screen-space vertical flip to an existing <see cref="VideoTransform"/>.
    /// </summary>
    /// <param name="current">The current video transform.</param>
    /// <returns>The resulting <see cref="VideoTransform"/>.</returns>
    public static VideoTransform FlipVertical(VideoTransform current)
    {
        (int angle, bool hFlip) = Decompose(current);
        // Vertical flip equals a 180° rotation composed with a horizontal flip.
        return FromCanonical((angle + 180) % 360, !hFlip);
    }

    private static (int Angle, bool HFlip) Decompose(VideoTransform transform) => transform switch
    {
        VideoTransform.Normal => (0, false),
        VideoTransform.FlipHorizontal => (0, true),
        VideoTransform.Rotate90 => (90, false),
        VideoTransform.Transpose => (90, true),
        VideoTransform.Rotate180 => (180, false),
        VideoTransform.FlipVertical => (180, true),
        VideoTransform.Rotate270 => (270, false),
        VideoTransform.AntiTranspose => (270, true),
        _ => (0, false)
    };

    private static VideoTransform FromCanonical(int angle, bool hFlip) => (angle, hFlip) switch
    {
        (0, false) => VideoTransform.Normal,
        (0, true) => VideoTransform.FlipHorizontal,
        (90, false) => VideoTransform.Rotate90,
        (90, true) => VideoTransform.Transpose,
        (180, false) => VideoTransform.Rotate180,
        (180, true) => VideoTransform.FlipVertical,
        (270, false) => VideoTransform.Rotate270,
        (270, true) => VideoTransform.AntiTranspose,
        _ => VideoTransform.Normal
    };
}
