using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Windows.UI;

namespace Screenbox.Core.Tests.Helpers;

/// <summary>Measures what the app works out from a colour theme and an accent, over every combination a user can pick.</summary>
public sealed class ColourThemesTests
{
    private const double Text = 4.5;
    private const double Control = 3;

    /// <summary>
    /// The least a row needs to stand out from a page or a pane. It is far below a menu's, because the board draws these
    /// rows in the plain surface hover colour, and the selected one also carries the accent bar and weight 800.
    /// </summary>
    private const double PageRow = 1.05;

    /// <summary>Colours a user could pick or have in Windows: a grey, near black, white, and one from each side of the wheel.</summary>
    private static readonly uint[] CustomAccents = [0x8F8A86, 0x000000, 0xFFFFFF, 0x39B7A5, 0x2B1E8F, 0xFFE23D, 0x0078D4, 0xD13438];

    [Test]
    public async Task MenuItems_StandOutFromTheirMenuAndReadInEveryCombination()
    {
        List<string> failures = [];
        int checkedCount = 0;
        foreach ((string name, ThemeColours colours, bool isDarkTheme) in EverySurface())
        {
            foreach ((string accentName, AccentPalette palette) in EveryAccent(colours, isDarkTheme))
            {
                Color hover = AccentPalette.MenuHover(palette.Accent, colours.Overlay);
                Color pressed = AccentPalette.MenuPressed(palette.Accent, colours.Overlay);
                string where = $"{name}, {accentName}";

                Check(failures, $"{where}: hover on menu", hover, colours.Overlay, AccentPalette.MenuHoverThreshold);
                Check(failures, $"{where}: pressed on menu", pressed, colours.Overlay, AccentPalette.MenuHoverThreshold);
                Check(failures, $"{where}: text on hover", colours.Text, hover, Text);
                Check(failures, $"{where}: text on pressed", colours.Text, pressed, Text);
                if (hover == pressed) failures.Add($"{where}: pressed looks the same as hover");
                checkedCount++;
            }
        }

        await Assert.That(checkedCount).IsEqualTo(6 * 3 * (2 + CustomAccents.Length));
        await Assert.That(failures).IsEmpty();
    }

    [Test]
    public async Task PageAndPaneRows_DifferFromTheirSurfaceInEveryTheme()
    {
        List<string> failures = [];
        foreach ((string name, ThemeColours colours, _) in EverySurface())
        {
            foreach ((string surfaceName, Color surface) in new[] { ("page", colours.Page), ("pane", colours.PageTop), ("card", colours.Surface) })
            {
                Check(failures, $"{name}: hover on {surfaceName}", colours.SurfaceHover, surface, PageRow);
                Check(failures, $"{name}: pressed on {surfaceName}", colours.SurfacePressed, surface, PageRow);
            }

            // A light page needs as clear a step as a dark one.
            Check(failures, $"{name}: hover on the page itself", colours.SurfaceHover, colours.Page, 1.15);
            Check(failures, $"{name}: pressed against hover", colours.SurfacePressed, colours.SurfaceHover, PageRow);
        }

        await Assert.That(failures).IsEmpty();
    }

    [Test]
    public async Task Accents_ReadOnEverySurfaceInEveryCombination()
    {
        List<string> failures = [];
        foreach ((string name, ThemeColours colours, bool isDarkTheme) in EverySurface())
        {
            foreach ((string accentName, AccentPalette palette) in EveryAccent(colours, isDarkTheme))
            {
                foreach ((string part, Color colour) in new[] { ("accent", palette.Accent), ("hover", palette.Hover), ("pressed", palette.Pressed) })
                {
                    Check(failures, $"{name}, {accentName}: {part} on page", colour, colours.Page, Control);
                    Check(failures, $"{name}, {accentName}: label on {part}", palette.Label, colour, Text);
                }

                // The selected bar sits on a hovered row, and a flyout can hold an accent button.
                Check(failures, $"{name}, {accentName}: accent on hovered row", palette.Accent, colours.SurfaceHover, Control);
                Check(failures, $"{name}, {accentName}: accent on menu", palette.Accent, colours.Overlay, Control);
            }
        }

        await Assert.That(failures).IsEmpty();
    }

    [Test]
    public async Task OnTheme_UsesTheDrawnAccentExactly()
    {
        foreach ((string name, ThemeColours colours, bool isDarkTheme) in EverySurface())
        {
            AccentPalette palette = AccentPalette.Create(AccentOption.Theme, AccentPalette.Ember, colours, isDarkTheme);

            await Assert.That((palette.Accent, palette.Hover, palette.Pressed, palette.Label))
                .IsEqualTo((colours.Accent, colours.AccentHover, colours.AccentPressed, colours.OnAccent)).Because(name);
            await Assert.That(palette.IsAdjusted).IsFalse();
        }
    }

    [Test]
    public async Task UltraDark_IsBlackInEveryThemeAndKeepsItsAccent()
    {
        foreach (ColourThemeOption option in Enum.GetValues<ColourThemeOption>())
        {
            IReadOnlyDictionary<string, Color> tokens = ColourThemes.GetTokens(option, isDarkTheme: true, isUltraDark: true);

            await Assert.That(tokens["EmberPageBrush"]).IsEqualTo(Hex(0x000000));
            await Assert.That(tokens["EmberInkBrush"]).IsEqualTo(Hex(0x000000));
            await Assert.That(tokens["EmberAccentBrush"]).IsEqualTo(ColourThemes.Get(option).Dark.Accent);
        }
    }

    [Test]
    [Arguments(AccentOption.Theme, true)]
    [Arguments(AccentOption.Ember, true)]
    [Arguments(AccentOption.Windows, false)]
    [Arguments(AccentOption.Custom, false)]
    public async Task TidepoolGlow_IsTealUntilTheUserBringsAnAccent(AccentOption mode, bool isTeal)
    {
        Color accent = Hex(0xFF8F73);

        await Assert.That(ColourThemes.GetGlowColour(ColourThemeOption.Tidepool, mode, accent, isDarkTheme: true))
            .IsEqualTo(isTeal ? Hex(0x2FB3A8) : accent);
        await Assert.That(ColourThemes.GetGlowColour(ColourThemeOption.Matinee, mode, accent, isDarkTheme: true)).IsEqualTo(accent);
    }

    [Test]
    public async Task UnknownTheme_FallsBackToEmber()
    {
        await Assert.That(ColourThemes.Get((ColourThemeOption)42)).IsEqualTo(ColourThemes.Get(ColourThemeOption.Ember));
    }

    [Test]
    [Arguments(ButtonShapeOption.Standard, 4, 4, 4)]
    [Arguments(ButtonShapeOption.Rounder, 18, 22, 4)]
    [Arguments(ButtonShapeOption.Square, 0, 0, 0)]
    public async Task ButtonShapes_GiveTheirRadii(ButtonShapeOption shape, double control, double tall, double checkBox)
    {
        await Assert.That(ButtonShapes.GetControlRadius(shape)).IsEqualTo(control);
        await Assert.That(ButtonShapes.GetTallControlRadius(shape)).IsEqualTo(tall);
        await Assert.That(ButtonShapes.GetCheckBoxRadius(shape)).IsEqualTo(checkBox);
    }

    private static IEnumerable<(string Name, ThemeColours Colours, bool IsDarkTheme)> EverySurface()
    {
        foreach (ColourThemeOption option in Enum.GetValues<ColourThemeOption>())
        {
            yield return ($"{option} dark", ColourThemes.GetColours(option, isDarkTheme: true, isUltraDark: false), true);
            yield return ($"{option} Ultra dark", ColourThemes.GetColours(option, isDarkTheme: true, isUltraDark: true), true);
            yield return ($"{option} light", ColourThemes.GetColours(option, isDarkTheme: false, isUltraDark: false), false);
        }
    }

    private static IEnumerable<(string Name, AccentPalette Palette)> EveryAccent(ThemeColours colours, bool isDarkTheme)
    {
        yield return ("On theme", AccentPalette.Create(AccentOption.Theme, AccentPalette.Ember, colours, isDarkTheme));
        yield return ("Ember", AccentPalette.Create(AccentOption.Ember, AccentPalette.Ember, colours, isDarkTheme));
        foreach (uint accent in CustomAccents)
        {
            yield return ($"#{accent:X6}", AccentPalette.Create(AccentOption.Custom, Hex(accent), colours, isDarkTheme));
        }
    }

    private static void Check(List<string> failures, string where, Color colour, Color surface, double needs)
    {
        double ratio = AccentPalette.ContrastRatio(colour, surface);
        if (ratio < needs) failures.Add($"{where}: measures {ratio:0.00}:1, needs {needs:0.00}:1");
    }

    private static Color Hex(uint rgb) => new() { A = 255, R = (byte)(rgb >> 16), G = (byte)(rgb >> 8), B = (byte)rgb };
}
