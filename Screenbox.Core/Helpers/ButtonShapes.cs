using Screenbox.Core.Enums;

namespace Screenbox.Core.Helpers;

/// <summary>The corner radii behind the Button shape setting.</summary>
public static class ButtonShapes
{
    /// <summary>The radius for a control taller than 36 px when it has to be a full pill. XAML holds it to half the height.</summary>
    private const double Pill = 99;

    /// <summary>
    /// Gets the radius WinUI's own controls take. Rounder is 18, a full pill at the 36 px or less that buttons and fields
    /// measure, which keeps a box of several lines or a card from turning into a pill of its own.
    /// </summary>
    public static double GetControlRadius(ButtonShapeOption shape) => shape switch
    {
        ButtonShapeOption.Rounder => 18,
        ButtonShapeOption.Square => 0,
        _ => 4
    };

    /// <summary>Gets the radius for buttons and choices taller than 36 px.</summary>
    public static double GetTallControlRadius(ButtonShapeOption shape) =>
        shape == ButtonShapeOption.Rounder ? Pill : GetControlRadius(shape);

    /// <summary>Gets the radius for a check box, which never goes round: a round one reads as a radio button.</summary>
    public static double GetCheckBoxRadius(ButtonShapeOption shape) => shape == ButtonShapeOption.Square ? 0 : 4;
}
