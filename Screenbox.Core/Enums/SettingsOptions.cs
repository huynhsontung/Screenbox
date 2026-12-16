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

/// <summary>Where the accent colour comes from.</summary>
public enum AccentOption
{
    Ember,
    Windows,
    Custom
}

/// <summary>How large library tiles are. Medium is the original size.</summary>
public enum TileSizeOption
{
    Small,
    Medium,
    Large
}
