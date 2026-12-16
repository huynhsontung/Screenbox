using System;
using System.Globalization;
using System.Linq;
using Screenbox.Core.Enums;
using Windows.UI;

namespace Screenbox.Core.Helpers;

/// <summary>
/// An accent colour made readable on one theme, with its hover, pressed and label colours. Pure logic, so every
/// colour a user can pick is checked by the tests rather than by eye.
/// </summary>
/// <param name="Accent">The accent itself, at least 3:1 on the page, on a menu and on a row under the pointer.</param>
/// <param name="Hover">The accent under the pointer, held to the same two thresholds.</param>
/// <param name="Pressed">The accent while pressed, held to the same two thresholds.</param>
/// <param name="Label">The text on the accent, at least 4.5:1 on all three.</param>
/// <param name="Page">The page colour of the theme the palette was made for.</param>
/// <param name="IsAdjusted">Whether the requested colour had to be lightened or darkened to pass.</param>
public sealed record AccentPalette(Color Accent, Color Hover, Color Pressed, Color Label, Color Page, bool IsAdjusted)
{
    /// <summary>The least a label needs on the accent.</summary>
    public const double LabelThreshold = 4.5;

    /// <summary>The least the accent needs on the page.</summary>
    public const double PageThreshold = 3;

    private const double Step = 0.01;
    private const double HoverShift = 0.05;
    private const double PressedShift = 0.1;
    private const double MenuHoverShare = 0.2;
    private const double MenuPressedExtraShare = 0.08;

    // The light menus and Ultra dark's greys sit under this, and have no colour to lose.
    private const int MenuColourThreshold = 16;

    /// <summary>The least a menu item under the pointer needs to stand out from its menu.</summary>
    public const double MenuHoverThreshold = 1.25;

    private static readonly Color Ink = Rgb(0x1A, 0x0B, 0x05);
    private static readonly Color Paper = Rgb(0xFF, 0xF8, 0xF1);

    /// <summary>The Ember accent. A dark and a light page each get their own drawn colours for it.</summary>
    public static Color Ember { get; } = ColourThemes.Get(ColourThemeOption.Ember).Dark.Accent;

    /// <summary>How far the label stands out from the accent.</summary>
    public double LabelContrast => ContrastRatio(Label, Accent);

    /// <summary>How far the accent stands out from the page.</summary>
    public double PageContrast => ContrastRatio(Accent, Page);

    /// <summary>
    /// Makes the palette the Appearance settings ask for. On theme and Ember take the colours drawn for them exactly;
    /// any other colour is adjusted to read on this theme.
    /// </summary>
    /// <param name="mode">The accent mode setting.</param>
    /// <param name="requested">The colour from <see cref="Resolve"/>. Not read in <see cref="AccentOption.Theme"/> mode.</param>
    /// <param name="colours">The colours of the theme it will be used on.</param>
    /// <param name="isDarkTheme">Whether the palette is for the dark theme.</param>
    public static AccentPalette Create(AccentOption mode, Color requested, ThemeColours colours, bool isDarkTheme) =>
        mode == AccentOption.Theme ? FromTheme(colours, colours.Page) : Create(requested, colours, isDarkTheme);

    /// <summary>
    /// Makes a palette from a requested colour. Ember returns its tokens exactly. Any other colour is lightened on
    /// the dark theme or darkened on the light one, in small steps, until it is at least 3:1 on the page, on a menu and
    /// on a row under the pointer, and ink or paper is at least 4.5:1 on it. Both tests are needed: a mid tone can stand
    /// out from the page while neither label reaches 4.5:1 on it.
    /// </summary>
    /// <param name="requested">The colour asked for. Its alpha is ignored.</param>
    /// <param name="colours">The colours of the theme it will be used on.</param>
    /// <param name="isDarkTheme">Whether the palette is for the dark theme.</param>
    public static AccentPalette Create(Color requested, ThemeColours colours, bool isDarkTheme)
    {
        requested.A = 255;
        if (requested == Ember)
        {
            return FromTheme(ColourThemes.GetColours(ColourThemeOption.Ember, isDarkTheme, isUltraDark: false), colours.Page);
        }

        Color[] surfaces = [colours.Page, colours.SurfaceHover, colours.Overlay];
        double direction = isDarkTheme ? 1 : -1;
        (double hue, double saturation, double lightness) = ToHsl(requested);

        // Stops at white or black at the latest, which pass on the dark and light page respectively.
        Color accent = requested;
        while (!IsReadable(accent, surfaces) && (isDarkTheme ? lightness < 1 : lightness > 0))
        {
            lightness = Math.Clamp(lightness + (direction * Step), 0, 1);
            accent = FromHsl(hue, saturation, lightness);
        }

        Color label = ContrastRatio(Ink, accent) >= ContrastRatio(Paper, accent) ? Ink : Paper;

        // As with Ember: lighter under the pointer on dark, darker on light, and darker again when pressed.
        Color hover = Shift(accent, hue, saturation, lightness, direction * HoverShift, label, surfaces);
        Color pressed = Shift(accent, hue, saturation, lightness, -PressedShift, label, surfaces);
        return new AccentPalette(accent, hover, pressed, label, colours.Page, accent != requested);
    }

    /// <summary>
    /// Picks the colour to ask for from the Appearance settings. A stored custom colour that does not parse, or a
    /// mode this version does not know, falls back to Ember.
    /// </summary>
    /// <param name="mode">The accent mode setting.</param>
    /// <param name="customAccent">The stored custom colour, as written by <see cref="ToHex"/>.</param>
    /// <param name="windowsAccent">The Windows accent colour. Only read in <see cref="AccentOption.Windows"/> mode.</param>
    public static Color Resolve(AccentOption mode, string? customAccent, Color windowsAccent)
    {
        windowsAccent.A = 255;
        return mode switch
        {
            AccentOption.Windows => windowsAccent,
            AccentOption.Custom when TryParse(customAccent, out Color custom) => custom,
            _ => Ember,
        };
    }

    private static AccentPalette FromTheme(ThemeColours colours, Color page) =>
        new(colours.Accent, colours.AccentHover, colours.AccentPressed, colours.OnAccent, page, IsAdjusted: false);

    /// <summary>
    /// The background of a menu item under the pointer: the accent mixed into the menu's surface, 20% or as much more as
    /// it takes to reach <see cref="MenuHoverThreshold"/>. A grey accent on a grey surface needs the extra. An accent
    /// opposite the surface's own colour, such as Tidepool's coral on teal, would only mix to grey, so white stands in.
    /// </summary>
    /// <param name="accent">The accent, as made for the menu's theme.</param>
    /// <param name="surface">The menu's own surface colour.</param>
    public static Color MenuHover(Color accent, Color surface) => MixIntoMenu(accent, surface, 0);

    /// <summary>The background of a pressed menu item: more of the accent again than <see cref="MenuHover"/>.</summary>
    /// <param name="accent">The accent, as made for the menu's theme.</param>
    /// <param name="surface">The menu's own surface colour.</param>
    public static Color MenuPressed(Color accent, Color surface) => MixIntoMenu(accent, surface, MenuPressedExtraShare);

    /// <summary>Formats an opaque colour for storage, as <c>#RRGGBB</c>.</summary>
    public static string ToHex(Color colour) => $"#{colour.R:X2}{colour.G:X2}{colour.B:X2}";

    /// <summary>Reads a colour written by <see cref="ToHex"/>. Anything else is refused.</summary>
    public static bool TryParse(string? value, out Color colour)
    {
        colour = default;
        if (value is not { Length: 7 } || value[0] != '#' ||
            !uint.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
        {
            return false;
        }

        colour = Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    /// <summary>The WCAG contrast ratio of two opaque colours, from 1 to 21.</summary>
    public static double ContrastRatio(Color first, Color second)
    {
        double a = RelativeLuminance(first);
        double b = RelativeLuminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>Converts a colour to hue in degrees, then saturation and lightness from 0 to 1.</summary>
    internal static (double H, double S, double L) ToHsl(Color colour)
    {
        double r = colour.R / 255d, g = colour.G / 255d, b = colour.B / 255d;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double lightness = (max + min) / 2;
        double delta = max - min;
        if (delta == 0)
        {
            return (0, 0, lightness);
        }

        double saturation = delta / (1 - Math.Abs((2 * lightness) - 1));
        double hue = max == r ? ((g - b) / delta) + (g < b ? 6 : 0)
            : max == g ? ((b - r) / delta) + 2
            : ((r - g) / delta) + 4;
        return (hue * 60, saturation, lightness);
    }

    /// <summary>Converts hue in degrees, then saturation and lightness from 0 to 1, to an opaque colour.</summary>
    internal static Color FromHsl(double hue, double saturation, double lightness)
    {
        double chroma = (1 - Math.Abs((2 * lightness) - 1)) * saturation;
        double sector = ((hue % 360) + 360) % 360 / 60;
        double x = chroma * (1 - Math.Abs((sector % 2) - 1));
        (double r, double g, double b) = (int)sector switch
        {
            0 => (chroma, x, 0d),
            1 => (x, chroma, 0d),
            2 => (0d, chroma, x),
            3 => (0d, x, chroma),
            4 => (x, 0d, chroma),
            _ => (chroma, 0d, x),
        };

        double m = lightness - (chroma / 2);
        return Rgb(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    /// <summary>
    /// Moves the accent's lightness by <paramref name="shift"/>, then back towards the accent a step at a time until
    /// the label still reads on it and it still stands out from every surface. The accent itself always passes.
    /// </summary>
    private static Color Shift(Color accent, double hue, double saturation, double lightness, double shift, Color label, Color[] surfaces)
    {
        double start = Math.Clamp(lightness + shift, 0, 1);
        int steps = (int)Math.Round(Math.Abs(start - lightness) / Step);
        for (int i = 0; i < steps; i++)
        {
            Color colour = FromHsl(hue, saturation, start + ((lightness - start) * i / steps));
            if (ContrastRatio(label, colour) >= LabelThreshold && StandsOut(colour, surfaces))
            {
                return colour;
            }
        }

        return accent;
    }

    private static bool StandsOut(Color accent, Color[] surfaces) => surfaces.All(surface => ContrastRatio(accent, surface) >= PageThreshold);

    private static Color MixIntoMenu(Color accent, Color surface, double extraShare)
    {
        bool isMuddy = Colourfulness(surface) >= MenuColourThreshold &&
                       Colourfulness(Mix(accent, surface, MenuHoverShare)) < Colourfulness(surface) / 2;
        Color tint = isMuddy ? Rgb(0xFF, 0xFF, 0xFF) : accent;
        return Mix(tint, surface, GetMenuHoverShare(tint, surface) + extraShare);
    }

    private static int Colourfulness(Color colour) =>
        Math.Max(colour.R, Math.Max(colour.G, colour.B)) - Math.Min(colour.R, Math.Min(colour.G, colour.B));

    private static double GetMenuHoverShare(Color accent, Color surface)
    {
        double share = MenuHoverShare;
        while (ContrastRatio(Mix(accent, surface, share), surface) < MenuHoverThreshold && share < 1 - MenuPressedExtraShare)
        {
            share += Step;
        }

        return share;
    }

    private static bool IsReadable(Color accent, Color[] surfaces)
    {
        return StandsOut(accent, surfaces) &&
               Math.Max(ContrastRatio(Ink, accent), ContrastRatio(Paper, accent)) >= LabelThreshold;
    }

    private static double RelativeLuminance(Color colour)
    {
        return (0.2126 * Linearise(colour.R)) + (0.7152 * Linearise(colour.G)) + (0.0722 * Linearise(colour.B));
    }

    private static double Linearise(byte channel)
    {
        double value = channel / 255d;
        return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static byte ToByte(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);

    /// <summary>Mixes <paramref name="share"/> of the accent into the surface, channel by channel.</summary>
    internal static Color Mix(Color accent, Color surface, double share)
    {
        return Rgb(Channel(accent.R, surface.R), Channel(accent.G, surface.G), Channel(accent.B, surface.B));

        byte Channel(byte a, byte s) => (byte)Math.Round((a * share) + (s * (1 - share)));
    }

    private static Color Rgb(byte r, byte g, byte b) => new() { A = 255, R = r, G = g, B = b };
}
