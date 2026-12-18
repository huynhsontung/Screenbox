namespace Screenbox.Core.Enums;

public enum PlayerAutoResizeOption
{
    Always,
    OnLaunch,
    Never
}

public enum VideoUpscaleOption
{
    Linear,
    Point,
    Super
}

/// <summary>The app theme. Values are stored by number, so a new theme goes at the end.</summary>
public enum ThemeOption
{
    Auto,
    Light,
    Dark,

    /// <summary>Dark with pure black and neutral greys. It runs as the Dark theme with its own colours.</summary>
    UltraDark
}

/// <summary>Where the accent colour comes from. Values are stored by number, so a new one goes at the end.</summary>
public enum AccentOption
{
    Ember,
    Windows,
    Custom,

    /// <summary>The accent drawn for the chosen <see cref="ColourThemeOption"/>.</summary>
    Theme
}

/// <summary>The colour theme. Values are stored by number, so a new theme goes at the end.</summary>
public enum ColourThemeOption
{
    Ember,
    Matinee,
    SilverScreen,
    Tidepool,
    Mosslight,
    Afterglow
}

/// <summary>The corners of buttons, fields and choices.</summary>
public enum ButtonShapeOption
{
    Standard,
    Rounder,
    Square
}

/// <summary>How the player's controls look.</summary>
public enum PlayBarStyle
{
    Standard,
    Expressive
}

/// <summary>How large the play bar's buttons are: 75%, 90%, 100% or 125%.</summary>
public enum PlayBarSizeOption
{
    Smallest,
    Small,
    Default,
    Large
}

/// <summary>How large library tiles are. Medium is the original size.</summary>
public enum TileSizeOption
{
    Small,
    Medium,
    Large
}
