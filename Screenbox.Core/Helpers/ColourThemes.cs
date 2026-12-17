using System;
using System.Collections.Generic;
using Screenbox.Core.Enums;
using Windows.UI;

namespace Screenbox.Core.Helpers;

/// <summary>The colours a colour theme draws with on a dark or a light page.</summary>
public sealed record ThemeColours(
    Color Page,
    Color PageTop,
    Color Surface,
    Color SurfaceHover,
    Color SurfacePressed,
    Color StrokeSubtle,
    Color StrokeControl,
    Color Text,
    Color TextMuted,
    Color Accent,
    Color AccentHover,
    Color AccentPressed,
    Color OnAccent,
    Color Danger,
    Color Overlay);

/// <summary>
/// One soft patch of the glow behind each page: an ellipse placed and sized as fractions of the page, fading from its
/// opacity at the centre to clear at <paramref name="EndStop"/>.
/// </summary>
public sealed record GlowPatch(
    double CenterX,
    double CenterY,
    double RadiusX,
    double RadiusY,
    double DarkOpacity,
    double LightOpacity,
    double EndStop = 0.62);

/// <summary>One colour theme: its colours, the corner radius of its tiles and its glow.</summary>
public sealed record ColourTheme(ThemeColours Dark, ThemeColours Light, double TileRadius, IReadOnlyList<GlowPatch> Glow);

/// <summary>
/// The colour themes, and the brush tokens each one writes over <c>Styles/Ember.xaml</c>. Every value is here rather
/// than in XAML so the app and the contrast tests read the same ones.
/// </summary>
public static class ColourThemes
{
    /// <summary>
    /// Brushes that fade ink to clear, or to a thinner ink. Each stop takes the ink colour and keeps its own opacity.
    /// </summary>
    public static IReadOnlyList<string> InkBrushes { get; } = new[]
    {
        "EmberHeroScrimSideBrush",
        "EmberHeroScrimBottomBrush",
        "EmberHeroScrimTopBrush",
        "EmberHeroScrimSolidBrush",
        "EmberPlayerScrimTopBrush",
        "EmberPlayerScrimBottomBrush",
    };

    /// <summary>The colour resources that fade ink, each keeping its own opacity.</summary>
    public static IReadOnlyList<string> InkColours { get; } = new[] { "EmberInkColor", "EmberScrimHeroColor", "EmberScrimPlayerColor" };

    /// <summary>
    /// The control keys of WinUI that take a token directly: what floats over the page, and rows and items on it under
    /// the pointer or pressed. WinUI's own menu hover brush is the surface hover colour, the same as the menu's surface,
    /// and other controls share it, so only these move. Toggle and radio items read the MenuFlyoutItem keys.
    /// </summary>
    public static IReadOnlyList<(string Token, string[] Keys)> ControlBrushes { get; } =
    [
        ("EmberOverlayBrush",
        [
            "FlyoutPresenterBackground",
            "MenuFlyoutPresenterBackground",
            "AutoSuggestBoxSuggestionsListBackground",
            "ComboBoxDropDownBackground",
            "CommandBarOverflowPresenterBackground",
            "ContentDialogBackground",
            "ToolTipBackground",
            "CommandBarFlyoutBackground",
            "AcrylicInAppFillColorBaseBrush",
            "AcrylicInAppFillColorDefaultBrush",
        ]),
        ("EmberMenuHoverBrush",
        [
            "MenuFlyoutItemBackgroundPointerOver",
            "MenuFlyoutSubItemBackgroundPointerOver",
            "MenuFlyoutSubItemBackgroundSubMenuOpened",
            "ComboBoxItemBackgroundPointerOver",
            "ComboBoxItemBackgroundSelected",
            "ComboBoxItemBackgroundSelectedDisabled",
            "ComboBoxItemBackgroundSelectedUnfocused",
            "AppBarButtonBackgroundPointerOver",
            "AppBarButtonBackgroundSubMenuOpened",
            "CommandBarFlyoutAppBarButtonBackgroundPointerOver",
        ]),
        ("EmberMenuPressedBrush",
        [
            "MenuFlyoutItemBackgroundPressed",
            "MenuFlyoutSubItemBackgroundPressed",
            "ComboBoxItemBackgroundSelectedPressed",
            "ComboBoxItemBackgroundPressed",
            "ComboBoxItemBackgroundSelectedPointerOver",
            "AppBarButtonBackgroundPressed",
            "CommandBarFlyoutAppBarButtonBackgroundPressed",
        ]),
        ("EmberTextBrush",
        [
            "TitleBarCaptionButtonForeground",
            "TitleBarCaptionButtonForegroundPointerOver",
            "TitleBarCaptionButtonForegroundPressed",
        ]),
        ("EmberTextMutedBrush",
        [
            "TitleBarCaptionButtonForegroundDisabled",
        ]),
    ];

    private static readonly Dictionary<ColourThemeOption, ColourTheme> Themes = new()
    {
        [ColourThemeOption.Ember] = new(
            Colours(
                0x15100D, 0x1C1511, 0x1F1814, 0x2B221D, 0x382C25, 0x3D3129, 0x9A8778,
                0xF8F0E7, 0xC2B4A8, 0xFF6D45, 0xFF8560, 0xE8542C, 0x1A0B05, 0xFF9C8A, 0x2B221D),
            Colours(
                0xF6EFE6, 0xFBF5EC, 0xFFFAF4, 0xEFE6DA, 0xE5DACB, 0xDCCFBF, 0x7E6C5D,
                0x1B1411, 0x5C4E44, 0xBF3517, 0xA92C11, 0x8F240C, 0xFFF8F1, 0xA31B0A, 0xFFFAF4),
            TileRadius: 6,
            new GlowPatch[] { new(0.12, -0.08, 0.85, 0.55, 0.17, 0.10) }),
        [ColourThemeOption.Matinee] = new(
            Colours(
                0x1A0A0F, 0x260D15, 0x271017, 0x35161F, 0x431D28, 0x4A222D, 0xAB8087,
                0xFAEEE6, 0xD0B0AC, 0xE9B64C, 0xF4C868, 0xCF9C33, 0x1F1204, 0xFF9D94, 0x35161F),
            Colours(
                0xF5E6DF, 0xFAEEE7, 0xFDF6F0, 0xEEDAD1, 0xE4CBC1, 0xDCC0B6, 0x866463,
                0x260C12, 0x653F44, 0x8B1C38, 0x761530, 0x600F26, 0xFFF5EE, 0xA5200D, 0xFDF6F0),
            TileRadius: 3,
            new GlowPatch[] { new(0.5, -0.14, 0.62, 0.62, 0.15, 0.11) }),
        [ColourThemeOption.SilverScreen] = new(
            Colours(
                0x111213, 0x181A1B, 0x1C1E1F, 0x292B2D, 0x35383A, 0x3A3D3F, 0x8B9092,
                0xF1F3F3, 0xB1B6B7, 0xE8EBEB, 0xFFFFFF, 0xC4C9CA, 0x111213, 0xFF9F92, 0x292B2D),
            Colours(
                0xE9EBEA, 0xF2F3F2, 0xF9FAF9, 0xDEE1E0, 0xD0D4D3, 0xC5CAC8, 0x696F6E,
                0x131516, 0x484E4E, 0x1F2324, 0x343A3B, 0x0B0D0E, 0xF9FAF9, 0xA31B0A, 0xF9FAF9),
            TileRadius: 0,
            new GlowPatch[] { new(0.5, -0.1, 1.1, 0.5, 0.07, 0.04) }),
        [ColourThemeOption.Tidepool] = new(
            Colours(
                0x071619, 0x0B2126, 0x0E2328, 0x16323A, 0x1E404A, 0x224650, 0x6F9AA2,
                0xE6F5F3, 0xA3C5C6, 0xFF8F73, 0xFFA58D, 0xEA7558, 0x240A04, 0xFFA79C, 0x16323A),
            Colours(
                0xDCEBE8, 0xE8F3F0, 0xF4FAF8, 0xCFE2DE, 0xBFD6D1, 0xB3CCC7, 0x50716F,
                0x08201F, 0x345250, 0xB23A20, 0x9B3019, 0x822611, 0xFFF6F2, 0xA01A12, 0xF4FAF8),
            TileRadius: 12,
            new GlowPatch[] { new(0.8, 1.12, 0.9, 0.6, 0.20, 0.16) }),
        [ColourThemeOption.Mosslight] = new(
            Colours(
                0x0F140C, 0x161E11, 0x192114, 0x252F1E, 0x323E29, 0x38452E, 0x879877,
                0xF1F4E4, 0xB6C2A4, 0xC3E04F, 0xD2EC6B, 0xA8C439, 0x141A04, 0xFFA08C, 0x252F1E),
            Colours(
                0xE9ECDC, 0xF2F4E7, 0xFAFBF1, 0xDFE4CC, 0xD0D8B9, 0xC5CEAE, 0x65714F,
                0x161C0D, 0x47523A, 0x46650F, 0x3A550A, 0x2E4406, 0xFAFBEF, 0xA12310, 0xFAFBF1),
            TileRadius: 8,
            new GlowPatch[] { new(0.88, -0.06, 0.5, 0.46, 0.13, 0.14), new(0.58, -0.1, 0.26, 0.26, 0.09, 0.12) }),
        [ColourThemeOption.Afterglow] = new(
            Colours(
                0x1A0E1B, 0x271429, 0x271728, 0x351F36, 0x432945, 0x4B2F4D, 0xA4839F,
                0xF9EEF4, 0xCDB3C9, 0xFF93AC, 0xFFABBE, 0xEC7894, 0x270612, 0xFFA89A, 0x351F36),
            Colours(
                0xF6E6EC, 0xFBEFF3, 0xFEF7F9, 0xEFD9E2, 0xE5C9D5, 0xDCBDCA, 0x86647A,
                0x2A1128, 0x643F5C, 0xAD2350, 0x971B43, 0x7E1335, 0xFFF6F8, 0xA3200F, 0xFEF7F9),
            TileRadius: 14,
            new GlowPatch[] { new(0.5, 1.18, 1.2, 0.52, 0.20, 0.16, 0.7) }),
    };

    /// <summary>Tidepool's glow is the water, not the coral accent, so it has a colour of its own.</summary>
    private static readonly Color TidepoolGlowDark = Rgb(0x2FB3A8);
    private static readonly Color TidepoolGlowLight = Rgb(0x2B9A98);

    // Ember's own value, kept so its look does not move. The others mix theirs from their two stroke colours.
    private static readonly Color EmberTrackStroke = Rgb(0x54443A);
    private const double TrackStrokeShare = 0.23;

    /// <summary>Gets a theme. A stored value this version does not know falls back to Ember.</summary>
    public static ColourTheme Get(ColourThemeOption theme) =>
        Themes.TryGetValue(theme, out ColourTheme? found) ? found : Themes[ColourThemeOption.Ember];

    /// <summary>Gets a theme's colours for a page, with Ultra dark's black and neutral greys over the dark ones if asked.</summary>
    public static ThemeColours GetColours(ColourThemeOption theme, bool isDarkTheme, bool isUltraDark)
    {
        ColourTheme found = Get(theme);
        if (!isDarkTheme) return found.Light;
        return isUltraDark ? ToUltraDark(found.Dark) : found.Dark;
    }

    /// <summary>
    /// Gets the colour of every solid brush and colour token of one theme dictionary, keyed as in
    /// <c>Styles/Ember.xaml</c>. The accent ones are the theme's own; the accent setting is written over them after.
    /// </summary>
    public static IReadOnlyDictionary<string, Color> GetTokens(ColourThemeOption theme, bool isDarkTheme, bool isUltraDark)
    {
        ThemeColours page = GetColours(theme, isDarkTheme, isUltraDark);

        // What sits on artwork is the same on a light page as on a dark one.
        ThemeColours art = GetColours(theme, isDarkTheme: true, isUltraDark);
        return new Dictionary<string, Color>
        {
            ["EmberPageBrush"] = page.Page,
            ["EmberPageTopBrush"] = page.PageTop,
            ["EmberSurfaceBrush"] = page.Surface,
            ["EmberSurfaceHoverBrush"] = page.SurfaceHover,
            ["EmberSurfacePressedBrush"] = page.SurfacePressed,
            ["EmberOverlayBrush"] = page.Overlay,
            ["EmberStrokeSubtleBrush"] = page.StrokeSubtle,
            ["EmberStrokeControlBrush"] = page.StrokeControl,
            ["EmberTextBrush"] = page.Text,
            ["EmberTextMutedBrush"] = page.TextMuted,
            ["EmberAccentBrush"] = page.Accent,
            ["EmberAccentHoverBrush"] = page.AccentHover,
            ["EmberAccentPressedBrush"] = page.AccentPressed,
            ["EmberOnAccentBrush"] = page.OnAccent,
            ["EmberDangerBrush"] = page.Danger,
            ["EmberFocusOuterBrush"] = page.Text,
            ["EmberFocusInnerBrush"] = isDarkTheme ? page.Page : page.Surface,
            ["EmberInkBrush"] = art.Page,
            ["EmberOnArtBrush"] = art.Text,
            ["EmberProgressOnArtBrush"] = art.Accent,
            ["EmberProgressTrackStrokeBrush"] = theme == ColourThemeOption.Ember && !isUltraDark
                ? EmberTrackStroke
                : AccentPalette.Mix(art.StrokeControl, art.StrokeSubtle, TrackStrokeShare),
            ["TextFillColorPrimary"] = page.Text,
            ["SystemFillColorCritical"] = page.Danger,
        };
    }

    /// <summary>
    /// Gets the colour of the glow. It is the accent, except that Tidepool keeps its teal unless the user has chosen an
    /// accent from outside the app.
    /// </summary>
    public static Color GetGlowColour(ColourThemeOption theme, AccentOption accentMode, Color accent, bool isDarkTheme)
    {
        if (theme != ColourThemeOption.Tidepool || accentMode is AccentOption.Windows or AccentOption.Custom) return accent;
        return isDarkTheme ? TidepoolGlowDark : TidepoolGlowLight;
    }

    /// <summary>
    /// Gets the corner radius of the box around a tile, which a selected tile draws. It sits outside the tile, so it is
    /// rounder, but a square tile keeps a square box.
    /// </summary>
    public static double GetTileContainerRadius(double tileRadius) => tileRadius == 0 ? 0 : tileRadius + 2;

    private static ThemeColours ToUltraDark(ThemeColours dark) => dark with
    {
        Page = Rgb(0x000000),
        PageTop = Rgb(0x000000),
        Surface = Rgb(0x0D0D0D),
        SurfaceHover = Rgb(0x1A1A1A),
        SurfacePressed = Rgb(0x242424),
        Overlay = Rgb(0x141414),
        StrokeSubtle = Rgb(0x262626),
        StrokeControl = Rgb(0x8A8A8A),
        Text = Rgb(0xF2F2F2),
        TextMuted = Rgb(0xA6A6A6),
    };

    private static ThemeColours Colours(
        int page, int pageTop, int surface, int surfaceHover, int surfacePressed, int strokeSubtle, int strokeControl,
        int text, int textMuted, int accent, int accentHover, int accentPressed, int onAccent, int danger, int overlay) => new(
        Rgb(page), Rgb(pageTop), Rgb(surface), Rgb(surfaceHover), Rgb(surfacePressed), Rgb(strokeSubtle), Rgb(strokeControl),
        Rgb(text), Rgb(textMuted), Rgb(accent), Rgb(accentHover), Rgb(accentPressed), Rgb(onAccent), Rgb(danger), Rgb(overlay));

    private static Color Rgb(int rgb) => new() { A = 255, R = (byte)(rgb >> 16), G = (byte)(rgb >> 8), B = (byte)rgb };
}
