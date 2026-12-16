using Screenbox.Core.Enums;

namespace Screenbox.Core.Helpers;

/// <summary>The corner radii behind the Button shape setting.</summary>
public static class ButtonShapes
{
    /// <summary>Half of the 44 px these controls measure. XAML holds a larger radius to half the height but not across, which draws an oval.</summary>
    private const double Pill = 22;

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
