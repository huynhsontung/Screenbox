using System;
using System.Collections.Generic;
using System.Diagnostics;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using RadialGradientBrush = Microsoft.UI.Xaml.Media.RadialGradientBrush;

namespace Screenbox.Helpers;

/// <summary>
/// Applies the Ember tokens from <c>Styles/Ember.xaml</c> to the colour brushes WinUI defines.
/// </summary>
/// <remarks>
/// WinUI's control keys, such as <c>ButtonForeground</c>, are aliases of its colour brushes, such as
/// <c>TextFillColorPrimaryBrush</c>. Writing the colour into the brush object those aliases already point at reaches
/// every control, whichever order the aliases were resolved in, and leaves the objects in place so a later accent
/// change can update open pages. It has to run before any control applies a style, so <see cref="App"/> calls it
/// straight after loading its resources. A local value also clears the theme reference on brushes such as
/// <c>AccentFillColorDefaultBrush</c>, so a theme change does not put the Windows accent back.
/// </remarks>
internal static class EmberThemeResources
{
    private const string DarkThemeKey = "Default";
    private const string LightThemeKey = "Light";
    private const string HighContrastThemeKey = "HighContrast";
    private const string TextFontKey = "ContentControlThemeFontFamily";
    private const string EmberMarkerKey = "EmberPageBrush";
    private const string NativeMarkerKey = "AccentFillColorDefaultBrush";
    private const double BodyLineHeight = 20;
    private const double CaptionLineHeight = 16;

    // Each new window raises OnWindowCreated, and the app's resources only need this once.
    private static bool _isApplied;

    /// <summary>
    /// Gets whether the app started in Ultra dark. Its colours only take effect at start-up, so this stays fixed until a
    /// restart, whatever Settings says meanwhile.
    /// </summary>
    public static bool IsUltraDark { get; private set; }

    /// <summary>
    /// Maps each token to the WinUI brushes that take its colour. Every key exists in the theme
    /// dictionaries of WinUI 2.8.7. High Contrast is left alone because those brushes are system colours already.
    /// </summary>
    private static readonly (string Token, string[] NativeBrushes)[] NativeBrushMap =
    [
        ("EmberPageBrush", ["SolidBackgroundFillColorBaseBrush", "ApplicationPageBackgroundThemeBrush"]),
        ("EmberSurfaceBrush", ["CardBackgroundFillColorDefaultBrush"]),
        ("EmberSurfaceHoverBrush", ["SubtleFillColorSecondaryBrush"]),
        ("EmberSurfacePressedBrush", ["SubtleFillColorTertiaryBrush"]),
        ("EmberStrokeSubtleBrush", ["CardStrokeColorDefaultBrush", "DividerStrokeColorDefaultBrush"]),
        ("EmberStrokeControlBrush", ["ControlStrongStrokeColorDefaultBrush"]),
        ("EmberTextBrush", ["TextFillColorPrimaryBrush"]),
        ("EmberTextMutedBrush", ["TextFillColorSecondaryBrush", "TextFillColorTertiaryBrush"]),
        ("EmberAccentBrush",
        [
            "AccentFillColorDefaultBrush",
            "AccentFillColorSelectedTextBackgroundBrush",
            "AccentTextFillColorPrimaryBrush",
            "AccentTextFillColorSecondaryBrush",
            "AccentTextFillColorTertiaryBrush",
            "SystemFillColorAttentionBrush",
        ]),
        ("EmberAccentHoverBrush", ["AccentFillColorSecondaryBrush"]),
        ("EmberAccentPressedBrush", ["AccentFillColorTertiaryBrush"]),
        ("EmberOnAccentBrush",
        [
            "TextOnAccentFillColorPrimaryBrush",
            "TextOnAccentFillColorSecondaryBrush",
            "TextOnAccentFillColorSelectedTextBrush",
        ]),
        ("EmberDangerBrush", ["SystemFillColorCriticalBrush"]),
        ("EmberFocusOuterBrush", ["FocusStrokeColorOuterBrush"]),
        ("EmberFocusInnerBrush", ["FocusStrokeColorInnerBrush"]),
    ];

    /// <summary>The accent colours behind older system brushes, and whether the dark theme gives each the pressed shade.</summary>
    private static readonly (string Key, bool IsPressed)[] SystemAccentKeys =
    [
        ("SystemAccentColor", false),
        ("SystemAccentColorLight1", false),
        ("SystemAccentColorLight2", false),
        ("SystemAccentColorLight3", false),
        ("SystemAccentColorDark1", true),
        ("SystemAccentColorDark2", true),
        ("SystemAccentColorDark3", true),
    ];

    /// <summary>
    /// Writes a colour theme over the tokens, and the tokens into WinUI's brushes, for the dark and light themes.
    /// </summary>
    /// <param name="application">The application, whose resources merge WinUI's <c>XamlControlsResources</c>, with Ember last inside it.</param>
    /// <param name="colourTheme">The colour theme setting.</param>
    /// <param name="isUltraDark">Whether the app theme is Ultra dark, whose black and greys replace the dark theme's.</param>
    public static void Apply(Application application, ColourThemeOption colourTheme, bool isUltraDark)
    {
        if (_isApplied) return;
        _isApplied = true;
        IsUltraDark = isUltraDark;

        try
        {
            ResourceDictionary appResources = application.Resources;
            if (FindEmberDictionary(appResources) is { } ember && FindNativeDictionary(appResources) is { } native)
            {
                // Before the tokens are copied into WinUI's brushes, which only take colours at start-up.
                try
                {
                    ApplyColourTheme(ember, colourTheme);
                }
                catch (Exception e)
                {
                    // What was written stays, and the rest keeps Ember's colours.
                    Debug.WriteLine($"Could not apply the colour theme: {e}");
                }

                ApplyToControls(ember, DarkThemeKey);
                ApplyToControls(ember, LightThemeKey);
                ApplyToTheme(native, ember, DarkThemeKey);
                ApplyToTheme(native, ember, LightThemeKey);
                ApplyToTextStyles(native, ember);
            }
        }
        catch (Exception e)
        {
            // This runs before the services and the first window exist, so there is no logger yet.
            // The native colours are a better outcome than failing to launch.
            Debug.WriteLine($"Could not apply the Ember tokens: {e}");
        }
    }

    /// <summary>
    /// Writes a colour theme over the tokens while the app runs. The app's own brushes follow at once; call
    /// <see cref="ApplyAccent"/> after it, for the accent and for the WinUI brushes that still take a change.
    /// </summary>
    public static void ApplyColourTheme(Application application, ColourThemeOption colourTheme)
    {
        if (FindEmberDictionary(application.Resources) is { } ember) ApplyColourTheme(ember, colourTheme);
    }

    private static void ApplyColourTheme(ResourceDictionary ember, ColourThemeOption colourTheme)
    {
        if (GetThemeDictionary(ember, DarkThemeKey) is { } dark) ApplyTokens(dark, colourTheme, isDarkTheme: true);
        if (GetThemeDictionary(ember, LightThemeKey) is { } light) ApplyTokens(light, colourTheme, isDarkTheme: false);
    }

    /// <summary>Gives WinUI's control keys the theme's own brush objects, which every later change recolours in place.</summary>
    private static void ApplyToControls(ResourceDictionary ember, string themeKey)
    {
        if (GetThemeDictionary(ember, themeKey) is not { } theme) return;

        foreach ((string token, string[] keys) in ColourThemes.ControlBrushes)
        {
            foreach (string key in keys)
            {
                theme[key] = theme[token];
            }
        }
    }

    /// <summary>
    /// Writes an accent palette for each theme into the Ember accent tokens, the glow, the focused field edge, the menu
    /// hover colours, and the WinUI brushes mapped from them. Only colours change, never the brush objects, so open
    /// pages follow at once. High Contrast keeps its system colours.
    /// </summary>
    /// <param name="application">The application, whose resources merge WinUI's <c>XamlControlsResources</c>, with Ember last inside it.</param>
    /// <param name="dark">The palette made for the dark theme.</param>
    /// <param name="light">The palette made for the light theme.</param>
    /// <param name="colourTheme">The colour theme, which shapes the glow.</param>
    /// <param name="accentMode">Where the accent came from, which decides whether a theme keeps a glow colour of its own.</param>
    public static void ApplyAccent(
        Application application, AccentPalette dark, AccentPalette light, ColourThemeOption colourTheme, AccentOption accentMode)
    {
        ResourceDictionary appResources = application.Resources;
        if (FindEmberDictionary(appResources) is not { } ember) return;

        foreach ((string themeKey, AccentPalette palette) in new[] { (DarkThemeKey, dark), (LightThemeKey, light) })
        {
            if (GetThemeDictionary(ember, themeKey) is not { } theme) continue;

            SetColour(theme, "EmberAccentBrush", palette.Accent);
            SetColour(theme, "EmberAccentHoverBrush", palette.Hover);
            SetColour(theme, "EmberAccentPressedBrush", palette.Pressed);
            SetColour(theme, "EmberOnAccentBrush", palette.Label);

            // Progress sits on the ink track in both themes, so it takes the accent made for the dark page.
            SetColour(theme, "EmberProgressOnArtBrush", dark.Accent);
            bool isDarkTheme = themeKey == DarkThemeKey;
            ApplyGlow(theme, colourTheme, ColourThemes.GetGlowColour(colourTheme, accentMode, palette.Accent, isDarkTheme), isDarkTheme);
            RecolourFieldFocus(theme, palette.Accent);
            RecolourMenus(theme, palette.Accent);
            foreach ((string key, bool isPressed) in SystemAccentKeys)
            {
                ReplaceColour(theme, key, isPressed && isDarkTheme ? palette.Pressed : palette.Accent);
            }
        }

        // WinUI's brushes come last, so one that refuses a change cannot stop Ember's own tokens in the other theme.
        if (FindNativeDictionary(appResources) is not { } native) return;
        ApplyToTheme(native, ember, DarkThemeKey);
        ApplyToTheme(native, ember, LightThemeKey);
    }

    /// <summary>
    /// Gives the focused field's edge the accent along the bottom and the control outline colour elsewhere. A gradient
    /// stop takes a colour rather than a brush, so the tokens are copied in.
    /// </summary>
    [DynamicWindowsRuntimeCast(typeof(LinearGradientBrush))]
    [DynamicWindowsRuntimeCast(typeof(SolidColorBrush))]
    private static void RecolourFieldFocus(ResourceDictionary theme, Color accent)
    {
        if (!theme.TryGetValue("EmberFieldFocusBorderBrush", out object? value) ||
            value is not LinearGradientBrush { GradientStops.Count: 2 } edge ||
            !theme.TryGetValue("EmberStrokeControlBrush", out object? strokeValue) ||
            strokeValue is not SolidColorBrush stroke)
        {
            return;
        }

        edge.GradientStops[0].Color = accent;
        edge.GradientStops[1].Color = stroke.Color;
    }

    /// <summary>
    /// Mixes the accent into the menu's surface for menu items, and rows of any list that opens over the page,
    /// under the pointer and pressed. WinUI's own hover brush is the surface hover colour, which matches the menu's
    /// surface, and other controls share it, so it stays.
    /// </summary>
    [DynamicWindowsRuntimeCast(typeof(SolidColorBrush))]
    private static void RecolourMenus(ResourceDictionary theme, Color accent)
    {
        if (!theme.TryGetValue("EmberOverlayBrush", out object? value) || value is not SolidColorBrush menu) return;

        SetColour(theme, "EmberMenuHoverBrush", AccentPalette.MenuHover(accent, menu.Color));
        SetColour(theme, "EmberMenuPressedBrush", AccentPalette.MenuPressed(accent, menu.Color));
    }

    /// <summary>
    /// Writes a colour theme over one theme dictionary: every token, the page gradient, and the scrims that fade ink.
    /// Tiles need nothing more: their 1 px hairline is the subtle stroke, and they cast no shadow.
    /// </summary>
    [DynamicWindowsRuntimeCast(typeof(SolidColorBrush))]
    [DynamicWindowsRuntimeCast(typeof(GradientBrush))]
    private static void ApplyTokens(ResourceDictionary theme, ColourThemeOption colourTheme, bool isDarkTheme)
    {
        IReadOnlyDictionary<string, Color> tokens = ColourThemes.GetTokens(colourTheme, isDarkTheme, isDarkTheme && IsUltraDark);
        foreach ((string key, Color colour) in tokens)
        {
            if (key.EndsWith("Brush", StringComparison.Ordinal)) SetColour(theme, key, colour);
            else ReplaceColour(theme, key, colour);
        }

        if (theme.TryGetValue("EmberPageGradientBrush", out object? page) && page is GradientBrush { GradientStops.Count: 2 } pageGradient)
        {
            pageGradient.GradientStops[0].Color = tokens["EmberPageTopBrush"];
            pageGradient.GradientStops[1].Color = tokens["EmberPageBrush"];
        }

        Color ink = IsUltraDark ? Colors.Black : ColourThemes.Get(colourTheme).Dark.Page;
        foreach (string key in ColourThemes.InkBrushes)
        {
            if (!theme.TryGetValue(key, out object? value)) continue;

            if (value is SolidColorBrush solid)
            {
                solid.Color = WithAlpha(ink, solid.Color.A);
            }
            else if (value is GradientBrush gradient)
            {
                foreach (GradientStop stop in gradient.GradientStops)
                {
                    stop.Color = WithAlpha(ink, stop.Color.A);
                }
            }
        }

        foreach (string key in ColourThemes.InkColours)
        {
            if (theme.TryGetValue(key, out object? value) && value is Color colour) ReplaceColour(theme, key, WithAlpha(ink, colour.A));
        }
    }

    /// <summary>
    /// Replaces a colour resource. Unlike a brush it cannot change in place, so only what looks it up afterwards sees it.
    /// </summary>
    private static void ReplaceColour(ResourceDictionary theme, string key, Color colour)
    {
        try
        {
            theme[key] = colour;
        }
        catch (Exception e)
        {
            // The old colour is a better outcome than losing every token after this one.
            Debug.WriteLine($"Could not replace {key}: {e}");
        }
    }

    private static Color WithAlpha(Color colour, byte alpha) => Color.FromArgb(alpha, colour.R, colour.G, colour.B);

    [DynamicWindowsRuntimeCast(typeof(SolidColorBrush))]
    private static void SetColour(ResourceDictionary theme, string key, Color colour)
    {
        if (theme.TryGetValue(key, out object? value) && value is SolidColorBrush brush)
        {
            brush.Color = colour;
        }
    }

    /// <summary>
    /// Shapes and colours the glow. A theme with a single patch leaves the second brush clear.
    /// </summary>
    private static void ApplyGlow(ResourceDictionary theme, ColourThemeOption colourTheme, Color colour, bool isDarkTheme)
    {
        IReadOnlyList<GlowPatch> patches = ColourThemes.Get(colourTheme).Glow;
        SetGlow(theme, "EmberGlowBrush", patches[0], colour, isDarkTheme);
        SetGlow(theme, "EmberGlowSecondBrush", patches.Count > 1 ? patches[1] : null, colour, isDarkTheme);
    }

    [DynamicWindowsRuntimeCast(typeof(RadialGradientBrush))]
    private static void SetGlow(ResourceDictionary theme, string key, GlowPatch? patch, Color colour, bool isDarkTheme)
    {
        if (!theme.TryGetValue(key, out object? value) || value is not RadialGradientBrush { GradientStops.Count: 2 } glow) return;

        double opacity = patch is null ? 0 : isDarkTheme ? patch.DarkOpacity : patch.LightOpacity;
        if (patch is not null)
        {
            Point centre = new(patch.CenterX, patch.CenterY);
            glow.Center = centre;
            glow.GradientOrigin = centre;
            glow.RadiusX = patch.RadiusX;
            glow.RadiusY = patch.RadiusY;
        }

        // WinUI's radial brush redraws when its list of stops changes, not when a stop's colour does, so each stop is
        // replaced. The brush itself stays, so the window background keeps it.
        IList<GradientStop> stops = glow.GradientStops;
        stops[0] = new GradientStop { Offset = 0, Color = WithAlpha(colour, (byte)Math.Round(opacity * 255)) };
        stops[1] = new GradientStop { Offset = patch?.EndStop ?? 1, Color = WithAlpha(colour, 0) };
    }

    /// <summary>
    /// Points WinUI's text styles at the Ember body font and its line heights.
    /// </summary>
    /// <remarks>
    /// Overriding <c>ContentControlThemeFontFamily</c> only reaches controls. WinUI's <c>BaseTextBlockStyle</c>, which
    /// <c>BodyTextBlockStyle</c>, <c>CaptionTextBlockStyle</c> and the rest derive from, names
    /// <c>XamlAutoFontFamily</c> outright, and those derived styles keep WinUI's own base style whatever replaces its key.
    /// So its setter is rewritten before the style is sealed.
    /// A sealed setter cannot change, so this one follows High Contrast at launch rather than while running.
    /// </remarks>
    [DynamicWindowsRuntimeCast(typeof(FontFamily))]
    [DynamicWindowsRuntimeCast(typeof(Style))]
    [DynamicWindowsRuntimeCast(typeof(Setter))]
    private static void ApplyToTextStyles(ResourceDictionary native, ResourceDictionary ember)
    {
        string themeKey = new AccessibilitySettings().HighContrast ? HighContrastThemeKey : DarkThemeKey;
        if (GetThemeDictionary(ember, themeKey) is { } theme &&
            theme.TryGetValue(TextFontKey, out object? fontValue) && fontValue is FontFamily textFont &&
            native.TryGetValue("BaseTextBlockStyle", out object? baseValue) && baseValue is Style { IsSealed: false } baseStyle)
        {
            foreach (SetterBase setterBase in baseStyle.Setters)
            {
                if (setterBase is Setter setter && setter.Property == TextBlock.FontFamilyProperty)
                {
                    setter.Value = textFont;
                    break;
                }
            }
        }

        AddLineHeight(native, "BodyTextBlockStyle", BodyLineHeight);
        AddLineHeight(native, "BodyStrongTextBlockStyle", BodyLineHeight);
        AddLineHeight(native, "CaptionTextBlockStyle", CaptionLineHeight);
    }

    [DynamicWindowsRuntimeCast(typeof(Style))]
    private static void AddLineHeight(ResourceDictionary native, string styleKey, double lineHeight)
    {
        if (native.TryGetValue(styleKey, out object? value) && value is Style { IsSealed: false } style)
        {
            style.Setters.Add(new Setter(TextBlock.LineHeightProperty, lineHeight));
        }
    }

    [DynamicWindowsRuntimeCast(typeof(SolidColorBrush))]
    private static void ApplyToTheme(ResourceDictionary native, ResourceDictionary ember, string themeKey)
    {
        if (GetThemeDictionary(native, themeKey) is not { } nativeTheme ||
            GetThemeDictionary(ember, themeKey) is not { } emberTheme)
        {
            return;
        }

        foreach ((string token, string[] nativeBrushes) in NativeBrushMap)
        {
            if (!emberTheme.TryGetValue(token, out object? tokenValue) || tokenValue is not SolidColorBrush tokenBrush)
            {
                continue;
            }

            foreach (string nativeBrushKey in nativeBrushes)
            {
                if (nativeTheme.TryGetValue(nativeBrushKey, out object? nativeValue) && nativeValue is SolidColorBrush nativeBrush)
                {
                    try
                    {
                        nativeBrush.Color = tokenBrush.Color;

                        // WinUI expresses accent hover and pressed through opacity. The tokens are opaque colours.
                        nativeBrush.Opacity = 1;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // WinUI locks a brush once its controls share it. It changes at the restart Settings asks for.
                    }
                }
            }
        }
    }

    [DynamicWindowsRuntimeCast(typeof(ResourceDictionary))]
    private static ResourceDictionary? GetThemeDictionary(ResourceDictionary owner, string themeKey)
    {
        return owner.ThemeDictionaries.TryGetValue(themeKey, out object? value) ? value as ResourceDictionary : null;
    }

    /// <summary>Finds WinUI's own dictionary. App.xaml merges it into the root.</summary>
    private static ResourceDictionary? FindNativeDictionary(ResourceDictionary appResources)
    {
        foreach (ResourceDictionary dictionary in appResources.MergedDictionaries)
        {
            if (GetThemeDictionary(dictionary, DarkThemeKey)?.ContainsKey(NativeMarkerKey) is true)
            {
                return dictionary;
            }
        }

        return null;
    }

    /// <summary>
    /// Merges one more dictionary into WinUI's, over everything App.xaml put there, so both WinUI's styles and the app's
    /// read it. Call before any control applies a style.
    /// </summary>
    public static void Merge(Application application, ResourceDictionary dictionary) =>
        FindNativeDictionary(application.Resources)?.MergedDictionaries.Add(dictionary);

    /// <summary>Finds the dictionary holding the tokens. App.xaml merges it last into WinUI's, so the search starts there.</summary>
    private static ResourceDictionary? FindEmberDictionary(ResourceDictionary appResources)
    {
        if (FindNativeDictionary(appResources)?.MergedDictionaries is not { } mergedDictionaries) return null;

        for (int i = mergedDictionaries.Count - 1; i >= 0; i--)
        {
            ResourceDictionary dictionary = mergedDictionaries[i];
            if (GetThemeDictionary(dictionary, DarkThemeKey)?.ContainsKey(EmberMarkerKey) is true)
            {
                return dictionary;
            }
        }

        return null;
    }
}
