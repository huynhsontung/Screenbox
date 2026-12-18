using Screenbox.Core.Enums;
using Screenbox.Core.Services;

namespace Screenbox.Core.Contexts;

/// <summary>
/// Observable state holder for general application settings, shell appearance, history,
/// instance lifecycle, and catch-all preferences that do not belong to a more specific domain.
/// </summary>
public sealed partial class GeneralSettingsContext : SettingsContextBase<GeneralSettingsContext>
{
    private const string ThemeKey = "General/Theme";
    private const string LanguageKey = "General/Language";
    private const string ShowRecentKey = "General/ShowRecent";
    private const string EnqueueAllInFolderKey = "General/EnqueueAllInFolder";
    private const string MultipleInstancesKey = "Advanced/MultipleInstances";
    private const string AccentModeKey = "Appearance/AccentMode";
    private const string CustomAccentKey = "Appearance/CustomAccent";
    private const string TileSizeKey = "Appearance/TileSize";
    private const string BackgroundGlowKey = "Appearance/BackgroundGlow";
    private const string ColourThemeKey = "Appearance/ColourTheme";
    private const string ButtonShapeKey = "Appearance/ButtonShape";
    private const string PlayBarStyleKey = "Appearance/PlayBarStyle";
    private const string PlayBarSizeKey = "Appearance/PlayBarSize";
    private const string FollowWindowsMotionKey = "Appearance/FollowWindowsMotion";
    private const string ReduceMotionKey = "Appearance/ReduceMotion";
    private const string DiscordEnabledKey = "Discord/Enabled";
    private const string DiscordShowArtworkKey = "Discord/ShowArtwork";
    private const string DiscordShowEpisodeTitleKey = "Discord/ShowEpisodeTitle";

    /// <summary>
    /// Stored by number as before, so Auto, Light and Dark keep the values <see cref="Windows.UI.Xaml.ElementTheme"/> uses.
    /// Ours adds Ultra dark, so this stays a <see cref="ThemeOption"/>; use ToElementTheme() for the frame.
    /// </summary>
    public ThemeOption Theme
    {
        get => Get(ThemeKey, ThemeOption.Auto);
        set => Set(ThemeKey, value);
    }

    /// <summary>On theme until the user picks another. On the default Ember theme that is the Ember accent.</summary>
    public AccentOption AccentMode
    {
        get => Get(AccentModeKey, AccentOption.Theme);
        set => Set(AccentModeKey, value);
    }

    /// <summary>A hex colour such as #D4613A, or empty when none has been chosen.</summary>
    public string CustomAccent
    {
        get => Get(CustomAccentKey, string.Empty);
        set => Set(CustomAccentKey, value);
    }

    public TileSizeOption TileSize
    {
        get => Get(TileSizeKey, TileSizeOption.Medium);
        set => Set(TileSizeKey, value);
    }

    public bool BackgroundGlow
    {
        get => Get(BackgroundGlowKey, true);
        set => Set(BackgroundGlowKey, value);
    }

    public ColourThemeOption ColourTheme
    {
        get => Get(ColourThemeKey, ColourThemeOption.Ember);
        set => Set(ColourThemeKey, value);
    }

    public ButtonShapeOption ButtonShape
    {
        get => Get(ButtonShapeKey, ButtonShapeOption.Standard);
        set => Set(ButtonShapeKey, value);
    }

    public PlayBarStyle PlayBarStyle
    {
        get => Get(PlayBarStyleKey, PlayBarStyle.Standard);
        set => Set(PlayBarStyleKey, value);
    }

    public PlayBarSizeOption PlayBarSize
    {
        get => Get(PlayBarSizeKey, PlayBarSizeOption.Default);
        set => Set(PlayBarSizeKey, value);
    }

    /// <summary>Whether the app animates only when Windows does. While it is on, <see cref="ReduceMotion"/> plays no part.</summary>
    public bool FollowWindowsMotion
    {
        get => Get(FollowWindowsMotionKey, true);
        set => Set(FollowWindowsMotionKey, value);
    }

    public bool ReduceMotion
    {
        get => Get(ReduceMotionKey, false);
        set => Set(ReduceMotionKey, value);
    }

    /// <summary>Whether the app may animate, given what Windows' own Animation effects setting says now.</summary>
    public bool IsMotionAllowed(bool windowsAllowsMotion) => FollowWindowsMotion ? windowsAllowsMotion : !ReduceMotion;

    /// <summary>Off until the user turns it on, like online metadata.</summary>
    public bool DiscordEnabled
    {
        get => Get(DiscordEnabledKey, false);
        set => Set(DiscordEnabledKey, value);
    }

    public bool DiscordShowArtwork
    {
        get => Get(DiscordShowArtworkKey, true);
        set => Set(DiscordShowArtworkKey, value);
    }

    public bool DiscordShowEpisodeTitle
    {
        get => Get(DiscordShowEpisodeTitleKey, true);
        set => Set(DiscordShowEpisodeTitleKey, value);
    }

    public string Language
    {
        get => Get(LanguageKey, string.Empty);
        set => Set(LanguageKey, value);
    }

    public bool ShowRecent
    {
        get => Get(ShowRecentKey, true);
        set => Set(ShowRecentKey, value);
    }

    public bool EnqueueAllFilesInFolder
    {
        get => Get(EnqueueAllInFolderKey, false);
        set => Set(EnqueueAllInFolderKey, value);
    }

    public bool UseMultipleInstances
    {
        get => Get(MultipleInstancesKey, false);
        set => Set(MultipleInstancesKey, value);
    }

    public GeneralSettingsContext(ISettingsStorage storage) : base(storage)
    {
    }
}
