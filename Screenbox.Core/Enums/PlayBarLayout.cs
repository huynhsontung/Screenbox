namespace Screenbox.Core.Enums;

/// <summary>How the player's controls are laid out: the Standard bar, or the Expressive one from widest to narrowest.</summary>
public enum PlayBarLayout
{
    Standard,

    /// <summary>Every Expressive button, and the volume slider.</summary>
    Wide,

    /// <summary>The volume slider moves into its button.</summary>
    Medium,

    /// <summary>The buttons that the Standard bar also hides in a narrow window go too.</summary>
    Narrow,

    /// <summary>Tighter margins and groups, and the length goes when a chapter needs the room. The buttons keep their 48 px.</summary>
    Small,

    /// <summary>A smaller time, without the length or the chapter, which fits the narrowest the window can be.</summary>
    Tiny
}
