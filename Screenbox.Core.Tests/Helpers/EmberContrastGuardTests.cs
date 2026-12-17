using System.Globalization;
using System.Xml.Linq;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Windows.UI;

namespace Screenbox.Core.Tests.Helpers;

/// <summary>
/// Reads <c>Screenbox/Styles/Ember.xaml</c> from the repository and measures the contrast pairs from the
/// System board of the approved mockup, so a token edit that breaks contrast fails the test run.
/// </summary>
public sealed class EmberContrastGuardTests
{
    private const double Text = 4.5;
    private const double Control = 3;

    private static readonly XNamespace XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly XNamespace PresentationNamespace = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    /// <summary>
    /// The dark half of the board's table. The artwork rows measure a translucent scrim
    /// over pure white, the board's worst case, which <see cref="Resolve"/> composites.
    /// </summary>
    private static readonly ContrastPair[] DarkPairs =
    [
        new("Text on page", "EmberTextBrush", "EmberPageBrush", Text),
        new("Text on card", "EmberTextBrush", "EmberSurfaceBrush", Text),
        new("Text on hover", "EmberTextBrush", "EmberSurfaceHoverBrush", Text),
        new("Text on pressed", "EmberTextBrush", "EmberSurfacePressedBrush", Text),
        new("Muted on page", "EmberTextMutedBrush", "EmberPageBrush", Text),
        new("Muted on card", "EmberTextMutedBrush", "EmberSurfaceBrush", Text),
        new("Muted on hover", "EmberTextMutedBrush", "EmberSurfaceHoverBrush", Text),
        new("Muted on pressed", "EmberTextMutedBrush", "EmberSurfacePressedBrush", Text),
        new("Label on ember", "EmberOnAccentBrush", "EmberAccentBrush", Text),
        new("Label on ember, hover", "EmberOnAccentBrush", "EmberAccentHoverBrush", Text),
        new("Label on ember, pressed", "EmberOnAccentBrush", "EmberAccentPressedBrush", Text),
        new("Ember control on page", "EmberAccentBrush", "EmberPageBrush", Control),
        new("Ember hover on page", "EmberAccentHoverBrush", "EmberPageBrush", Control),
        new("Ember pressed on page", "EmberAccentPressedBrush", "EmberPageBrush", Control),
        new("Selected nav bar on hover surface", "EmberAccentBrush", "EmberSurfaceHoverBrush", Control),
        new("Control border on card", "EmberStrokeControlBrush", "EmberSurfaceBrush", Control),
        new("Control border on hover", "EmberStrokeControlBrush", "EmberSurfaceHoverBrush", Control),
        new("Control border on pressed", "EmberStrokeControlBrush", "EmberSurfacePressedBrush", Control),
        new("Focus ring on page", "EmberFocusOuterBrush", "EmberPageBrush", Control),
        new("Error text in a dialog", "EmberDangerBrush", "EmberOverlayBrush", Text),
        new("Hero text, 92% scrim", "EmberOnArtBrush", "EmberScrimHeroColor", Text),
        new("Hero muted text, 92% scrim", "EmberTextMutedBrush", "EmberScrimHeroColor", Text),
        new("Hero outlined button border", "EmberStrokeControlBrush", "EmberScrimHeroColor", Control),
        new("Player icons, 72% scrim", "EmberOnArtBrush", "EmberScrimPlayerColor", Control),
        new("Progress on ink track", "EmberProgressOnArtBrush", "EmberInkBrush", Control),
        new("Watched chip", "EmberOnArtBrush", "EmberInkBrush", Text),
    ];

    /// <summary>The light half of the board's table.</summary>
    private static readonly ContrastPair[] LightPairs =
    [
        new("Text on page", "EmberTextBrush", "EmberPageBrush", Text),
        new("Text on card", "EmberTextBrush", "EmberSurfaceBrush", Text),
        new("Text on hover", "EmberTextBrush", "EmberSurfaceHoverBrush", Text),
        new("Text on pressed", "EmberTextBrush", "EmberSurfacePressedBrush", Text),
        new("Muted on page", "EmberTextMutedBrush", "EmberPageBrush", Text),
        new("Muted on card", "EmberTextMutedBrush", "EmberSurfaceBrush", Text),
        new("Muted on hover", "EmberTextMutedBrush", "EmberSurfaceHoverBrush", Text),
        new("Muted on pressed", "EmberTextMutedBrush", "EmberSurfacePressedBrush", Text),
        new("Label on accent", "EmberOnAccentBrush", "EmberAccentBrush", Text),
        new("Label on accent, hover", "EmberOnAccentBrush", "EmberAccentHoverBrush", Text),
        new("Label on accent, pressed", "EmberOnAccentBrush", "EmberAccentPressedBrush", Text),
        new("Accent control on page", "EmberAccentBrush", "EmberPageBrush", Control),
        new("Selected nav bar on hover surface", "EmberAccentBrush", "EmberSurfaceHoverBrush", Control),
        new("Control border on card", "EmberStrokeControlBrush", "EmberSurfaceBrush", Control),
        new("Control border on hover", "EmberStrokeControlBrush", "EmberSurfaceHoverBrush", Control),
        new("Control border on pressed", "EmberStrokeControlBrush", "EmberSurfacePressedBrush", Control),
        new("Focus ring on page", "EmberFocusOuterBrush", "EmberPageBrush", Control),
        new("Error text in a dialog", "EmberDangerBrush", "EmberOverlayBrush", Text),
    ];

    /// <summary>Tokens that sit on artwork rather than the page, so they must not differ between themes.</summary>
    private static readonly string[] FixedTokens =
    [
        "EmberInkBrush",
        "EmberOnArtBrush",
        "EmberProgressOnArtBrush",
        "EmberInkColor",
        "EmberScrimHeroColor",
        "EmberScrimPlayerColor",
    ];

    [Test]
    public async Task AppResources_MergeEmberLastInsideWinUI()
    {
        // WinUI's styles look through their own dictionary before a neighbour. With Ember beside it the app still starts,
        // but menus, drop-downs and tooltips lose the theme without any error.
        XElement winUI = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "App.xaml"))
            .Descendants().First(element => element.Name.LocalName == "XamlControlsResources");

        await Assert.That(winUI.ElementsAfterSelf().Any()).IsFalse();

        XElement merged = winUI.Elements().Single(element => element.Name.LocalName == "XamlControlsResources.MergedDictionaries");
        await Assert.That(merged.Elements().Last().Attribute("Source")?.Value).IsEqualTo("ms-appx:///Styles/Ember.xaml");
    }

    [Test]
    public async Task ContrastRatio_MatchesTheWcagFormula()
    {
        await Assert.That(ContrastRatio(new Rgb(0, 0, 0), new Rgb(255, 255, 255))).IsEqualTo(21d).Within(0.001);

        // The board measures ember on ink at 6.77:1.
        await Assert.That(ContrastRatio(new Rgb(0xFF, 0x6D, 0x45), new Rgb(0x15, 0x10, 0x0D))).IsEqualTo(6.77).Within(0.005);
    }

    [Test]
    public async Task BoardTable_HasEveryPair()
    {
        await Assert.That(DarkPairs.Length + LightPairs.Length).IsEqualTo(44);
    }

    [Test]
    public void EveryBoardPair_MeetsItsThreshold()
    {
        List<string> failures = [];
        CollectFailures("Default", ReadThemeColours("Default"), DarkPairs, failures);
        CollectFailures("Light", ReadThemeColours("Light"), LightPairs, failures);

        FailIfAny(failures);
    }

    /// <summary>Ultra dark runs as the dark theme, so it must pass the dark half of the table too.</summary>
    [Test]
    public void EveryBoardPair_MeetsItsThresholdInEveryColourTheme()
    {
        List<string> failures = [];
        foreach (ColourThemeOption theme in Enum.GetValues<ColourThemeOption>())
        {
            CollectFailures($"{theme} dark", ReadColourTheme(theme, isDarkTheme: true, isUltraDark: false), DarkPairs, failures);
            CollectFailures($"{theme} Ultra dark", ReadColourTheme(theme, isDarkTheme: true, isUltraDark: true), DarkPairs, failures);
            CollectFailures($"{theme} light", ReadColourTheme(theme, isDarkTheme: false, isUltraDark: false), LightPairs, failures);
        }

        FailIfAny(failures);
    }

    /// <summary>The app writes Ember's values over Ember.xaml at start-up, so a difference would change the default look.</summary>
    [Test]
    [Arguments("Default", true)]
    [Arguments("Light", false)]
    public async Task EmberColourTheme_MatchesEveryTokenInEmberXaml(string dictionary, bool isDarkTheme)
    {
        Dictionary<string, Argb> colours = ReadThemeColours(dictionary);
        IReadOnlyDictionary<string, Color> tokens = ColourThemes.GetTokens(ColourThemeOption.Ember, isDarkTheme, isUltraDark: false);

        foreach ((string key, Color colour) in tokens)
        {
            await Assert.That(colours).ContainsKey(key);
            await Assert.That(ToArgb(colour)).IsEqualTo(colours[key]).Because(key);
        }

        // Anything literal that a theme does not write would stay Ember's in all of them.
        string[] handled = [.. tokens.Keys, .. ColourThemes.InkBrushes, .. ColourThemes.InkColours, "EmberMenuHoverBrush", "EmberMenuPressedBrush"];
        string[] missed = colours.Keys
            .Where(key => !handled.Contains(key)
                && !key.StartsWith("SystemAccentColor", StringComparison.Ordinal)
                && !key.StartsWith("TitleBarCaptionButtonBackground", StringComparison.Ordinal))
            .ToArray();
        await Assert.That(missed).IsEmpty();
    }

    /// <summary>The app skips a key a dictionary does not have, so a misspelt one would silently change nothing.</summary>
    [Test]
    [Arguments("Default")]
    [Arguments("Light")]
    public async Task InkKeys_AreInEveryDictionary(string dictionary)
    {
        string[] keys = ReadTokenKeys(dictionary);
        foreach (string key in ColourThemes.InkBrushes.Concat(ColourThemes.InkColours))
        {
            await Assert.That(keys).Contains(key);
        }
    }

    /// <summary>
    /// The keys WinUI 2.8.7's own templates read for what is under the pointer or pressed on a menu, a drop-down, an
    /// overflow menu and a text box's menu. Its default for each is the surface hover colour, which every dark theme
    /// also uses for the menu's surface, so one that falls back to it vanishes. Toggle and radio menu items read the
    /// MenuFlyoutItem keys and have none of their own.
    /// </summary>
    [Test]
    [Arguments("MenuFlyoutItemBackgroundPointerOver", "EmberMenuHoverBrush")]
    [Arguments("MenuFlyoutItemBackgroundPressed", "EmberMenuPressedBrush")]
    [Arguments("MenuFlyoutSubItemBackgroundPointerOver", "EmberMenuHoverBrush")]
    [Arguments("MenuFlyoutSubItemBackgroundPressed", "EmberMenuPressedBrush")]
    [Arguments("MenuFlyoutSubItemBackgroundSubMenuOpened", "EmberMenuHoverBrush")]
    [Arguments("ComboBoxItemBackgroundPointerOver", "EmberMenuHoverBrush")]
    [Arguments("ComboBoxItemBackgroundPressed", "EmberMenuPressedBrush")]
    [Arguments("ComboBoxItemBackgroundSelected", "EmberMenuHoverBrush")]
    [Arguments("ComboBoxItemBackgroundSelectedPointerOver", "EmberMenuPressedBrush")]
    [Arguments("ComboBoxItemBackgroundSelectedPressed", "EmberMenuPressedBrush")]
    [Arguments("ComboBoxItemBackgroundSelectedUnfocused", "EmberMenuHoverBrush")]
    [Arguments("AppBarButtonBackgroundPointerOver", "EmberMenuHoverBrush")]
    [Arguments("AppBarButtonBackgroundPressed", "EmberMenuPressedBrush")]
    [Arguments("AppBarButtonBackgroundSubMenuOpened", "EmberMenuHoverBrush")]
    [Arguments("CommandBarFlyoutAppBarButtonBackgroundPointerOver", "EmberMenuHoverBrush")]
    [Arguments("CommandBarFlyoutAppBarButtonBackgroundPressed", "EmberMenuPressedBrush")]
    [Arguments("CommandBarFlyoutBackground", "EmberOverlayBrush")]
    public async Task MenuStates_TakeTheMenuBrushes(string key, string brush) =>
        await Assert.That(ColourThemes.ControlBrushes.Single(entry => entry.Keys.Contains(key)).Token).IsEqualTo(brush);

    /// <summary>
    /// Start-up writes to these dictionaries, which fixes every alias in them to the app's dark or light at that moment.
    /// With Windows dark and the app light, menus came out dark with dark text.
    /// </summary>
    [Test]
    [Arguments("Default")]
    [Arguments("Light")]
    public async Task EmberThemes_HoldNoAliases(string theme) =>
        await Assert.That(ThemeDictionary(theme, "Ember.xaml").Elements().Any(element => element.Name.LocalName == "StaticResource")).IsFalse();

    /// <summary>The same for a list on a flyout, where a page's lists keep WinUI's own brushes.</summary>
    [Test]
    [Arguments("ListViewItemBackgroundPointerOver", "EmberMenuHoverBrush")]
    [Arguments("ListViewItemBackgroundPressed", "EmberMenuPressedBrush")]
    [Arguments("ListViewItemBackgroundSelected", "EmberMenuHoverBrush")]
    [Arguments("ListViewItemBackgroundSelectedPointerOver", "EmberMenuPressedBrush")]
    [Arguments("ListViewItemBackgroundSelectedPressed", "EmberMenuPressedBrush")]
    [Arguments("SubtleButtonBackgroundPointerOver", "EmberMenuHoverBrush")]
    [Arguments("SubtleButtonBackgroundPressed", "EmberMenuPressedBrush")]
    public async Task OverlayListStates_TakeTheMenuBrushes(string key, string brush) => await AssertAlias("OverlayListItem.xaml", key, brush);

    private static async Task AssertAlias(string file, string key, string brush)
    {
        foreach (string theme in new[] { "Default", "Light" })
        {
            XElement alias = ThemeDictionary(theme, file).Elements().Single(element => KeyOf(element) == key);
            await Assert.That((string?)alias.Attribute("ResourceKey")).IsEqualTo(brush);
        }

        // High Contrast falls through to WinUI's system colours.
        await Assert.That(ThemeDictionary("HighContrast", file).Elements().Any(element => KeyOf(element) == key)).IsFalse();
    }

    /// <summary>Board 14's ratios, all on black. The accent is the dark theme's, which Ultra dark leaves alone.</summary>
    [Test]
    [Arguments("EmberTextBrush", 18.76)]
    [Arguments("EmberTextMutedBrush", 8.63)]
    [Arguments("EmberStrokeControlBrush", 6.08)]
    [Arguments("EmberAccentBrush", 7.53)]
    public async Task UltraDark_MeasuresTheBoardsRatiosOnBlack(string token, double expected)
    {
        Dictionary<string, Argb> colours = ReadColourTheme(ColourThemeOption.Ember, isDarkTheme: true, isUltraDark: true);

        await Assert.That(colours["EmberPageBrush"]).IsEqualTo(new Argb(255, 0, 0, 0));
        await Assert.That(ContrastRatio(Resolve(colours[token]), Resolve(colours["EmberPageBrush"]))).IsEqualTo(expected).Within(0.005);
    }

    [Test]
    public async Task FixedArtTokens_AreTheSameInBothThemes()
    {
        Dictionary<string, Argb> dark = ReadThemeColours("Default");
        Dictionary<string, Argb> light = ReadThemeColours("Light");

        foreach (string token in FixedTokens)
        {
            await Assert.That(light[token]).IsEqualTo(dark[token]);
        }
    }

    [Test]
    public async Task NativeColourKeysReadDirectly_MatchTheirTokens()
    {
        foreach (string theme in new[] { "Default", "Light" })
        {
            Dictionary<string, Argb> colours = ReadThemeColours(theme);
            await Assert.That(colours["TextFillColorPrimary"]).IsEqualTo(colours["EmberTextBrush"]);
            await Assert.That(colours["SystemFillColorCritical"]).IsEqualTo(colours["EmberDangerBrush"]);
            await Assert.That(colours["SystemAccentColor"]).IsEqualTo(colours["EmberAccentBrush"]);
        }
    }

    /// <summary>The app writes these over the tokens whenever the accent changes, so they must not drift apart.</summary>
    [Test]
    public async Task AccentPaletteEmber_MatchesTheAccentTokens()
    {
        Color darkAccent = ColourThemes.Get(ColourThemeOption.Ember).Dark.Accent;
        foreach ((string theme, bool isDarkTheme) in new[] { ("Default", true), ("Light", false) })
        {
            Dictionary<string, Argb> colours = ReadThemeColours(theme);
            AccentPalette palette = AccentPalette.Create(AccentPalette.Ember, ColourThemes.GetColours(ColourThemeOption.Ember, isDarkTheme, isUltraDark: false), isDarkTheme);

            await Assert.That(ToArgb(palette.Accent)).IsEqualTo(colours["EmberAccentBrush"]);
            await Assert.That(ToArgb(palette.Hover)).IsEqualTo(colours["EmberAccentHoverBrush"]);
            await Assert.That(ToArgb(palette.Pressed)).IsEqualTo(colours["EmberAccentPressedBrush"]);
            await Assert.That(ToArgb(palette.Label)).IsEqualTo(colours["EmberOnAccentBrush"]);
            await Assert.That(ToArgb(palette.Page)).IsEqualTo(colours["EmberPageBrush"]);

            // Progress sits on the ink track in both themes, so it takes the dark theme's accent.
            await Assert.That(ToArgb(darkAccent)).IsEqualTo(colours["EmberProgressOnArtBrush"]);
        }
    }

    [Test]
    public async Task EveryThemeDictionary_DefinesTheSameTokens()
    {
        string[] dark = ReadTokenKeys("Default");

        await Assert.That(dark).Contains("EmberPageBrush");
        await Assert.That(ReadTokenKeys("Light")).IsEquivalentTo(dark);
        await Assert.That(ReadTokenKeys("HighContrast")).IsEquivalentTo(dark);
    }

    [Test]
    public void HighContrastColourTokens_MapToSystemColours()
    {
        List<string> failures = [];
        foreach (XElement element in ThemeDictionary("HighContrast").Elements())
        {
            string key = KeyOf(element);
            if (!key.StartsWith("Ember", StringComparison.Ordinal) || !IsColourToken(key))
            {
                continue;
            }

            string target = (string?)element.Attribute("ResourceKey") ?? string.Empty;
            if (element.Name.LocalName != "StaticResource" || !target.StartsWith("SystemColor", StringComparison.Ordinal))
            {
                failures.Add($"{key} maps to '{target}'");
            }
        }

        FailIfAny(failures);
    }

    /// <summary>Fails with the whole list, so one run names every pair a token edit broke.</summary>
    private static void FailIfAny(List<string> failures)
    {
        if (failures.Count > 0)
        {
            Assert.Fail(string.Join(Environment.NewLine, failures));
        }
    }

    private static void CollectFailures(string theme, Dictionary<string, Argb> colours, ContrastPair[] pairs, List<string> failures)
    {
        foreach (ContrastPair pair in pairs)
        {
            double ratio = ContrastRatio(Resolve(colours[pair.Foreground]), Resolve(colours[pair.Background]));
            if (ratio < pair.Needs)
            {
                failures.Add($"{theme}, {pair.Where}: measures {ratio:0.00}:1, needs {pair.Needs:0.0}:1");
            }
        }
    }

    /// <summary>Flattens a translucent colour over pure white, the worst case the board measures for artwork.</summary>
    private static Rgb Resolve(Argb colour)
    {
        double alpha = colour.A / 255d;
        return new Rgb(
            (byte)Math.Round((colour.R * alpha) + (255 * (1 - alpha))),
            (byte)Math.Round((colour.G * alpha) + (255 * (1 - alpha))),
            (byte)Math.Round((colour.B * alpha) + (255 * (1 - alpha))));
    }

    private static double ContrastRatio(Rgb first, Rgb second)
    {
        double a = RelativeLuminance(first);
        double b = RelativeLuminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double RelativeLuminance(Rgb colour)
    {
        return (0.2126 * Linearise(colour.R)) + (0.7152 * Linearise(colour.G)) + (0.0722 * Linearise(colour.B));
    }

    private static double Linearise(byte channel)
    {
        double value = channel / 255d;
        return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    /// <summary>Reads every literal brush and colour from one theme dictionary, keyed by its resource key.</summary>
    private static Dictionary<string, Argb> ReadThemeColours(string theme)
    {
        Dictionary<string, Argb> colours = [];
        foreach (XElement element in ThemeDictionary(theme).Elements())
        {
            string? literal = element.Name.LocalName switch
            {
                "SolidColorBrush" => (string?)element.Attribute("Color"),
                "Color" => element.Value,
                _ => null,
            };

            if (literal is not null && literal.StartsWith('#'))
            {
                colours[KeyOf(element)] = ParseColour(literal);
            }
        }

        return colours;
    }

    /// <summary>Ember.xaml's colours with a colour theme written over them, as the app does at start-up.</summary>
    private static Dictionary<string, Argb> ReadColourTheme(ColourThemeOption theme, bool isDarkTheme, bool isUltraDark)
    {
        Dictionary<string, Argb> colours = ReadThemeColours(isDarkTheme ? "Default" : "Light");
        IReadOnlyDictionary<string, Color> tokens = ColourThemes.GetTokens(theme, isDarkTheme, isUltraDark);
        foreach ((string key, Color colour) in tokens)
        {
            colours[key] = ToArgb(colour);
        }

        // The scrims fade the theme's ink, each keeping its opacity.
        Color ink = tokens["EmberInkBrush"];
        foreach (string key in ColourThemes.InkColours)
        {
            colours[key] = colours[key] with { R = ink.R, G = ink.G, B = ink.B };
        }

        return colours;
    }

    private static string[] ReadTokenKeys(string theme)
    {
        return ThemeDictionary(theme).Elements()
            .Select(KeyOf)
            .Where(key => key.StartsWith("Ember", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool IsColourToken(string key)
    {
        return key.EndsWith("Brush", StringComparison.Ordinal) || key.EndsWith("Color", StringComparison.Ordinal);
    }

    private static string KeyOf(XElement element)
    {
        return (string?)element.Attribute(XamlNamespace + "Key") ?? string.Empty;
    }

    // The project file copies both beside the tests, which a build server may put outside the repository.
    private static XElement ThemeDictionary(string theme, string file = "Ember.xaml")
    {
        XDocument document = XDocument.Load(Path.Combine(AppContext.BaseDirectory, file));
        return document.Root!
            .Elements(PresentationNamespace + "ResourceDictionary.ThemeDictionaries")
            .Elements(PresentationNamespace + "ResourceDictionary")
            .Single(dictionary => KeyOf(dictionary) == theme);
    }

    private static Argb ParseColour(string literal)
    {
        string hex = literal.TrimStart('#');
        uint value = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Argb(
            hex.Length == 8 ? (byte)(value >> 24) : (byte)255,
            (byte)(value >> 16),
            (byte)(value >> 8),
            (byte)value);
    }

    private static Argb ToArgb(Color colour) => new(colour.A, colour.R, colour.G, colour.B);

    private sealed record ContrastPair(string Where, string Foreground, string Background, double Needs);

    private readonly record struct Rgb(byte R, byte G, byte B);

    private readonly record struct Argb(byte A, byte R, byte G, byte B);
}
