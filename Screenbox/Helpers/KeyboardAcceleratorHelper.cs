using Windows.System;
using Windows.UI.Core;

namespace Screenbox.Helpers;

/// <summary>
/// Provides <see langword="static"/> helper methods for working with keyboard accelerators
/// and related key information.
/// </summary>
public static class KeyboardAcceleratorHelper
{
    /// <summary>
    /// Gets a value that indicates whether the Control key is currently pressed down.
    /// </summary>
    /// <value><see langword="true"/> if the control key is pressed down; otherwise, <see langword="false"/>.</value>
    public static bool IsControlKeyDown => GetKeyState(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);

    /// <summary>
    /// Gets a value that indicates whether the Shift key is currently pressed down.
    /// </summary>
    /// <value><see langword="true"/> if the shift key is pressed down; otherwise, <see langword="false"/>.</value>
    public static bool IsShiftKeyDown => GetKeyState(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);

    private static CoreVirtualKeyStates GetKeyState(VirtualKey key)
    {
        var window = CoreWindow.GetForCurrentThread();
        return window is null ? CoreVirtualKeyStates.None : window.GetKeyState(key);
    }
}
