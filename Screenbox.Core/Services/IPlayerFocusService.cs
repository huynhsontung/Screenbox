using System;

namespace Screenbox.Core.Services;

/// <summary>
/// Provides UI-layer focus, popup, and on-screen keyboard (<c>InputPane</c>) state tracking
/// without coupling Core view models directly to WinRT XAML visual tree APIs.
/// </summary>
public interface IPlayerFocusService
{
    /// <summary>
    /// Occurs when keyboard or gamepad focus moves within the application window.
    /// </summary>
    event EventHandler? FocusChanged;

    /// <summary>
    /// Occurs when the system on-screen keyboard (<c>InputPane</c>) shows or hides.
    /// </summary>
    event EventHandler<bool>? InputPaneVisibilityChanged;

    /// <summary>
    /// Gets a value indicating whether the system on-screen keyboard (<c>InputPane</c>) is currently open.
    /// </summary>
    bool IsInputPaneOpen { get; }

    /// <summary>
    /// Gets a value indicating whether a modal/flyout popup (excluding tooltips) or an engaged slider currently blocks OSD auto-hide.
    /// </summary>
    bool HasBlockingPopupOrEngagedSlider { get; }

    /// <summary>
    /// Gets a value indicating whether keyboard or gamepad focus is currently on the player's hidden focus-sink target.
    /// </summary>
    bool IsFocusOnHiddenTarget { get; }
}

/// <summary>
/// Headless-safe default implementation of <see cref="IPlayerFocusService"/> used when no UI implementation is registered.
/// </summary>
public sealed class DefaultPlayerFocusService : IPlayerFocusService
{
    /// <inheritdoc />
    public event EventHandler? FocusChanged
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public event EventHandler<bool>? InputPaneVisibilityChanged
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public bool IsInputPaneOpen => false;

    /// <inheritdoc />
    public bool HasBlockingPopupOrEngagedSlider => false;

    /// <inheritdoc />
    public bool IsFocusOnHiddenTarget => false;
}
