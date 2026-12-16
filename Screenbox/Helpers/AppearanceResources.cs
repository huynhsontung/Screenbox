using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Windows.Foundation.Metadata;
using Windows.System;
using Windows.UI;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;

namespace Screenbox.Helpers;

/// <summary>
/// Applies the Appearance settings to the app's resources at start-up, and again whenever Settings or Windows
/// changes them.
/// </summary>
public static class AppearanceResources
{
    /// <summary>The library tile sizes in App.xaml that Tile size scales, on both the common and the wide tiles.</summary>
    private static readonly string[] TileSizeKeys =
    [
        "CommonGridViewItemWidth",
        "CommonGridViewItemThumbnailHeight",
        "WideGridViewItemWidth",
        "WideGridViewItemThumbnailHeight",
    ];

    // App.xaml's values, read before the first change. They are the Medium size.
    private static readonly Dictionary<string, double> MediumTileSizes = [];

    // Held in a field because its change event stops firing once it is collected.
    private static readonly UISettings UISettings = new();

    private static readonly object Recipient = new();
    private static GeneralSettingsContext? _settings;
    private static DispatcherQueue? _dispatcherQueue;

    /// <summary>Raised on the UI thread after the accent has been applied.</summary>
    public static event Action? AccentChanged;

    /// <summary>Raised on the UI thread after the motion settings, or Windows' Animation effects, changed.</summary>
    public static event Action? MotionChanged;

    /// <summary>
    /// The corner radius of tiles and posters, from the colour theme the app started with. Tiles are templated and
    /// recycled, so like WinUI's own corners it changes at the restart Settings asks for.
    /// </summary>
    public static double TileRadius { get; private set; } = ColourThemes.Get(ColourThemeOption.Ember).TileRadius;

    /// <summary>Gets <see cref="TileRadius"/> for a compiled binding to a corner radius.</summary>
    public static CornerRadius TileCornerRadius => new(TileRadius);

    /// <summary>The corner radius of buttons and fields up to 36 px tall, from the button shape the app started with.</summary>
    public static double ControlRadius { get; private set; } = ButtonShapes.GetControlRadius(ButtonShapeOption.Standard);

    /// <summary>The corner radius of buttons taller than 36 px, from the button shape the app started with.</summary>
    public static double TallControlRadius { get; private set; } = ButtonShapes.GetTallControlRadius(ButtonShapeOption.Standard);

    /// <summary>Whether Windows' own Animation effects setting is on.</summary>
    public static bool WindowsAllowsMotion => UISettings.AnimationsEnabled;

    /// <summary>Whether the app may animate now. Read <see cref="MotionHelper.IsMotionAllowed"/> instead.</summary>
    internal static bool IsMotionAllowed => _settings?.IsMotionAllowed(WindowsAllowsMotion) ?? WindowsAllowsMotion;

    /// <summary>The colour the settings asked for when the accent was last applied, before any adjustment.</summary>
    public static Color RequestedAccent { get; private set; } = AccentPalette.Ember;

    /// <summary>The Windows accent colour.</summary>
    public static Color WindowsAccent => UISettings.GetColorValue(UIColorType.Accent);

    /// <summary>
    /// Applies the saved appearance and starts following changes. Call on the UI thread, after
    /// <see cref="EmberThemeResources.Apply"/> has put the tokens in place.
    /// </summary>
    public static void Initialize(GeneralSettingsContext settings)
    {
        if (_settings is not null) return;
        _settings = settings;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        ApplyAccent();
        ApplyCorners(settings);
        ReadMediumTileSizes();
        UISettings.ColorValuesChanged += UISettings_ColorValuesChanged;
        if (ApiInformation.IsEventPresent("Windows.UI.ViewManagement.UISettings", "AnimationsEnabledChanged"))
        {
            // Raised off the UI thread.
            UISettings.AnimationsEnabledChanged += (_, _) => _dispatcherQueue?.TryEnqueue(() => MotionChanged?.Invoke());
        }

        WeakReferenceMessenger.Default.Register<object, SettingChangedMessage<GeneralSettingsContext, AccentOption>>(Recipient, static (_, message) => OnSettingChanged(message.PropertyName));
        WeakReferenceMessenger.Default.Register<object, SettingChangedMessage<GeneralSettingsContext, ColourThemeOption>>(Recipient, static (_, message) => OnSettingChanged(message.PropertyName));
        WeakReferenceMessenger.Default.Register<object, SettingChangedMessage<GeneralSettingsContext, bool>>(Recipient, static (_, message) => OnSettingChanged(message.PropertyName));
        WeakReferenceMessenger.Default.Register<object, SettingChangedMessage<GeneralSettingsContext, string>>(Recipient, static (_, message) => OnSettingChanged(message.PropertyName));
    }

    /// <summary>
    /// Gets one of the library tile sizes, such as <c>WideGridViewItemWidth</c>, at a Tile size setting. Not a number,
    /// which lets the layout decide, if the sizes could not be read.
    /// </summary>
    public static double GetTileSize(string key, int size) =>
        MediumTileSizes.TryGetValue(key, out double medium) ? TileSizeScale.Scale(medium, (TileSizeOption)size) : double.NaN;

    /// <summary>
    /// Gets one of the library tile sizes at the current setting. Tile templates call this each time they build a
    /// tile, so a page opened after a change uses the new size. A StaticResource there would be fixed when App.xaml
    /// loads, and App.xaml's values cannot be replaced at run time.
    /// </summary>
    public static double TileSize(string key)
    {
        double size = GetTileSize(key, (int)(_settings?.TileSize ?? TileSizeOption.Medium));
        return double.IsNaN(size) ? (double)Application.Current.Resources[key] : size;
    }

    private static void OnSettingChanged(string propertyName)
    {
        if (propertyName is nameof(GeneralSettingsContext.AccentMode) or nameof(GeneralSettingsContext.CustomAccent))
        {
            // Ember's own brushes follow at once. WinUI's controls keep copies of theirs made at start-up, so Settings
            // asks for a restart to finish the change.
            ApplyAccent();
        }
        else if (propertyName == nameof(GeneralSettingsContext.ColourTheme))
        {
            ApplyColourTheme();
        }
        else if (propertyName is nameof(GeneralSettingsContext.FollowWindowsMotion) or nameof(GeneralSettingsContext.ReduceMotion))
        {
            MotionChanged?.Invoke();
        }
    }

    private static void ApplyColourTheme()
    {
        if (_settings is null) return;

        try
        {
            EmberThemeResources.ApplyColourTheme(Application.Current, _settings.ColourTheme);
        }
        catch (Exception e)
        {
            DefaultLogging.CreateLogger(nameof(AppearanceResources)).LogError(e, "Could not apply the colour theme.");
        }

        ApplyAccent();
    }

    /// <summary>
    /// Writes the corner radii for the button shape and the theme's tiles over App.xaml's and WinUI's. A dictionary
    /// merged last wins, as replacing App.xaml's own values does not reach what is already parsed.
    /// </summary>
    private static void ApplyCorners(GeneralSettingsContext settings)
    {
        try
        {
            TileRadius = ColourThemes.Get(settings.ColourTheme).TileRadius;
            ControlRadius = ButtonShapes.GetControlRadius(settings.ButtonShape);
            TallControlRadius = ButtonShapes.GetTallControlRadius(settings.ButtonShape);
            if (settings.ColourTheme == ColourThemeOption.Ember && settings.ButtonShape == ButtonShapeOption.Standard) return;

            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                ["MediaItemCornerRadius"] = new CornerRadius(ColourThemes.GetTileContainerRadius(TileRadius)),
                ["ControlCornerRadius"] = new CornerRadius(ControlRadius),
                ["TallControlCornerRadius"] = new CornerRadius(TallControlRadius),
                ["CheckBoxCornerRadius"] = new CornerRadius(ButtonShapes.GetCheckBoxRadius(settings.ButtonShape)),
            });
        }
        catch (Exception e)
        {
            // Standard corners are a better outcome than a crash.
            DefaultLogging.CreateLogger(nameof(AppearanceResources)).LogError(e, "Could not apply the corner radii.");
        }
    }

    /// <summary>Reads App.xaml's tile sizes, which are the Medium size the setting scales from.</summary>
    private static void ReadMediumTileSizes()
    {
        try
        {
            ResourceDictionary resources = Application.Current.Resources;
            foreach (string key in TileSizeKeys)
            {
                MediumTileSizes[key] = (double)resources[key];
            }
        }
        catch (Exception e)
        {
            // Medium tiles are a better outcome than a crash.
            DefaultLogging.CreateLogger(nameof(AppearanceResources)).LogError(e, "Could not read the tile sizes.");
        }
    }

    private static void UISettings_ColorValuesChanged(UISettings sender, object args)
    {
        // Raised off the UI thread. Applied in every mode so the Windows swatch in Settings stays current too.
        _dispatcherQueue?.TryEnqueue(ApplyAccent);
    }

    /// <summary>Makes the accent palette for the current settings on a dark or a light page.</summary>
    public static AccentPalette CreatePalette(bool isDarkTheme)
    {
        ColourThemeOption theme = _settings?.ColourTheme ?? ColourThemeOption.Ember;
        return AccentPalette.Create(
            _settings?.AccentMode ?? AccentOption.Theme,
            RequestedAccent,
            ColourThemes.GetColours(theme, isDarkTheme, EmberThemeResources.IsUltraDark),
            isDarkTheme);
    }

    private static void ApplyAccent()
    {
        if (_settings is null) return;

        try
        {
            Color windowsAccent = _settings.AccentMode == AccentOption.Windows ? WindowsAccent : default;
            RequestedAccent = AccentPalette.Resolve(_settings.AccentMode, _settings.CustomAccent, windowsAccent);
            EmberThemeResources.ApplyAccent(
                Application.Current,
                CreatePalette(isDarkTheme: true),
                CreatePalette(isDarkTheme: false),
                _settings.ColourTheme,
                _settings.AccentMode);
        }
        catch (Exception e)
        {
            // The colours already in place are a better outcome than a crash.
            DefaultLogging.CreateLogger(nameof(AppearanceResources)).LogError(e, "Could not apply the accent colour.");
        }

        AccentChanged?.Invoke();
    }
}
