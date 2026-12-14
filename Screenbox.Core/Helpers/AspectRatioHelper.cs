using System;
using System.Globalization;
using Windows.Foundation;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Provides parsing and formatting helpers for video aspect ratio presets and sizes.
/// </summary>
public static class AspectRatioHelper
{
    /// <summary>
    /// Attempts to parse an aspect ratio preset or <c>width:height</c> string into a <see cref="Size"/>.
    /// </summary>
    public static bool TryParse(string? aspect, out Size size)
    {
        switch (aspect)
        {
            case "Fit":
                size = new Size(0, 0);
                return true;
            case "Fill":
                size = new Size(double.NaN, double.NaN);
                return true;
            case null:
                size = default;
                return false;
            default:
                string[] values = aspect.Split(':', StringSplitOptions.RemoveEmptyEntries);
                if (values.Length != 2 ||
                    !double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double width) ||
                    !double.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double height) ||
                    !double.IsFinite(width) ||
                    !double.IsFinite(height) ||
                    width <= 0 ||
                    height <= 0)
                {
                    size = default;
                    return false;
                }

                size = new Size(width, height);
                return true;
        }
    }

    /// <summary>
    /// Formats a <see cref="Size"/> aspect ratio back into its preset or <c>width:height</c> representation.
    /// </summary>
    public static string Format(Size size)
    {
        if (double.IsNaN(size.Width) || double.IsNaN(size.Height))
        {
            return "Fill";
        }

        if (size.Width <= 0 || size.Height <= 0)
        {
            return "Fit";
        }

        return string.Create(CultureInfo.InvariantCulture, $"{size.Width:0.##}:{size.Height:0.##}");
    }
}
