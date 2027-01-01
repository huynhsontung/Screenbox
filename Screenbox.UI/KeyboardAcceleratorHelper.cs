using Windows.ApplicationModel.Resources;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml.Input;

namespace Screenbox.UI;

/// <summary>
/// Provides <see langword="static"/> helper methods for working with keyboard
/// accelerators and virtual key codes.
/// </summary>
public sealed class KeyboardAcceleratorHelper
{
    //public const VirtualKey VK_IME_ON = (VirtualKey)0x16;
    //public const VirtualKey VK_IME_OFF = (VirtualKey)0x1A;

    /// <summary>The Equals (=) and Plus (+) key or button for any country/region (VK_OEM_PLUS).</summary>
    /// <remarks>
    /// When used on an <b>AppBarButton</b>, <b>AppBarToggleButton</b>, <b>MenuFlyoutItem</b>
    /// and derived controls, the <c>KeyboardAcceleratorTextOverride</c> property is required.
    /// For other controls, set <c>KeyboardAcceleratorPlacementMode</c> to
    /// <see cref="KeyboardAcceleratorPlacementMode.Hidden"/> to prevent crashes.
    /// </remarks>
    public const VirtualKey VK_OEM_PLUS = (VirtualKey)0xBB;

    /// <summary>The Comma (,) and Less Than (&lt;) key or button for any country/region (VK_OEM_COMMA).</summary>
    /// <remarks>
    /// When used on an <b>AppBarButton</b>, <b>AppBarToggleButton</b>, <b>MenuFlyoutItem</b>
    /// and derived controls, the <c>KeyboardAcceleratorTextOverride</c> property is required.
    /// For other controls, set <c>KeyboardAcceleratorPlacementMode</c> to
    /// <see cref="KeyboardAcceleratorPlacementMode.Hidden"/> to prevent crashes.
    /// </remarks>
    public const VirtualKey VK_OEM_COMMA = (VirtualKey)0xBC;

    /// <summary>The Dash (-) and Underscore (_) key or button for any country/region (VK_OEM_MINUS).</summary>
    /// <remarks>
    /// When used on an <b>AppBarButton</b>, <b>AppBarToggleButton</b>, <b>MenuFlyoutItem</b>
    /// and derived controls, the <c>KeyboardAcceleratorTextOverride</c> property is required.
    /// For other controls, set <c>KeyboardAcceleratorPlacementMode</c> to
    /// <see cref="KeyboardAcceleratorPlacementMode.Hidden"/> to prevent crashes.
    /// </remarks>
    public const VirtualKey VK_OEM_MINUS = (VirtualKey)0xBD;

    /// <summary>The Period (.) and Greater Than (&gt;) key or button for any country/region (VK_OEM_PERIOD).</summary>
    /// <remarks>
    /// When used on an <b>AppBarButton</b>, <b>AppBarToggleButton</b>, <b>MenuFlyoutItem</b>
    /// and derived controls, the <c>KeyboardAcceleratorTextOverride</c> property is required.
    /// For other controls, set <c>KeyboardAcceleratorPlacementMode</c> to
    /// <see cref="KeyboardAcceleratorPlacementMode.Hidden"/> to prevent crashes.
    /// </remarks>
    public const VirtualKey VK_OEM_PERIOD = (VirtualKey)0xBE;

    private static readonly ResourceLoader _resourceLoader =
        ResourceLoader.GetForViewIndependentUse("Screenbox.UI/Resources");

    private static readonly string _keyboardAcceleratorTextJoin =
        _resourceLoader.GetString("KEYBOARD_ACCELERATOR_TEXT_JOIN");

    /// <summary>
    /// Gets a value that indicates whether the Control key is currently pressed down.
    /// </summary>
    /// <value><see langword="true"/> if the control key is pressed down; otherwise, <see langword="false"/>.</value>
    public static bool IsControlKeyDown => IsKeyDown(VirtualKey.Control);

    /// <summary>
    /// Gets a value that indicates whether the Shift key is currently pressed down.
    /// </summary>
    /// <value><see langword="true"/> if the shift key is pressed down; otherwise, <see langword="false"/>.</value>
    public static bool IsShiftKeyDown => IsKeyDown(VirtualKey.Shift);

    /// <summary>
    /// Retrieves the display name of the specified keyboard accelerator.
    /// </summary>
    /// <param name="accelerator">The keyboard accelerator to get the name for.</param>
    /// <returns>The localized display name of the keyboard accelerator.</returns>
    public static string ToDisplayName(KeyboardAccelerator accelerator)
    {
        string[] parts = new string[5];
        int count = 0;

        if (accelerator.Modifiers.HasFlag(VirtualKeyModifiers.Control))
        {
            parts[count++] = _resourceLoader.GetString(GetResourceStringIdFromVirtualKey(VirtualKey.Control));
        }

        if (accelerator.Modifiers.HasFlag(VirtualKeyModifiers.Menu))
        {
            parts[count++] = _resourceLoader.GetString(GetResourceStringIdFromVirtualKey(VirtualKey.Menu));
        }

        if (accelerator.Modifiers.HasFlag(VirtualKeyModifiers.Windows))
        {
            parts[count++] = _resourceLoader.GetString(GetResourceStringIdFromVirtualKey(VirtualKey.LeftWindows));
        }

        if (accelerator.Modifiers.HasFlag(VirtualKeyModifiers.Shift))
        {
            parts[count++] = _resourceLoader.GetString(GetResourceStringIdFromVirtualKey(VirtualKey.Shift));
        }

        parts[count++] = _resourceLoader.GetString(GetResourceStringIdFromVirtualKey(accelerator.Key));

        return string.Join(_keyboardAcceleratorTextJoin, parts, 0, count);
    }

    private static string GetResourceStringIdFromVirtualKey(VirtualKey key)
    {
        return key switch
        {
            // Only the AppBarButton/AppBarToggleButton and MenuFlyoutItem/ToggleMenuFlyoutItem
            // tooltip returns a value for None.
            VirtualKey.None => string.Empty, //"TEXT_VK_NONE",
            VirtualKey.LeftButton => "TEXT_VK_LEFTBUTTON",
            VirtualKey.RightButton => "TEXT_VK_RIGHTBUTTON",
            VirtualKey.Cancel => "TEXT_VK_CANCEL",
            VirtualKey.MiddleButton => "TEXT_VK_MIDDLEBUTTON",
            VirtualKey.XButton1 => "TEXT_VK_XBUTTON1",
            VirtualKey.XButton2 => "TEXT_VK_XBUTTON2",
            VirtualKey.Back => "TEXT_VK_BACK",
            VirtualKey.Tab => "TEXT_VK_TAB",
            VirtualKey.Clear => "TEXT_VK_CLEAR",
            VirtualKey.Enter => "TEXT_VK_ENTER",
            VirtualKey.Shift => "TEXT_VK_SHIFT",
            VirtualKey.Control => "TEXT_VK_CONTROL",
            VirtualKey.Menu => "TEXT_VK_MENU",
            VirtualKey.Pause => "TEXT_VK_PAUSE",
            VirtualKey.CapitalLock => "TEXT_VK_CAPITALLOCK",
            VirtualKey.Hangul or VirtualKey.Kana => "TEXT_VK_HANGUL",
            //VirtualKey.ImeOn => "TEXT_VK_IMEON",
            VirtualKey.Junja => "TEXT_VK_JUNJA",
            VirtualKey.Final => "TEXT_VK_FINAL",
            VirtualKey.Hanja or VirtualKey.Kanji => "TEXT_VK_HANJA",
            //VirtualKey.ImeOff => "TEXT_VK_IMEOFF",
            VirtualKey.Escape => "TEXT_VK_ESCAPE",
            VirtualKey.Convert => "TEXT_VK_CONVERT",
            VirtualKey.NonConvert => "TEXT_VK_NONCONVERT",
            VirtualKey.Accept => "TEXT_VK_ACCEPT",
            VirtualKey.ModeChange => "TEXT_VK_MODECHANGE",
            VirtualKey.Space => "TEXT_VK_SPACE",
            VirtualKey.PageUp => "TEXT_VK_PAGEUP",
            VirtualKey.PageDown => "TEXT_VK_PAGEDOWN",
            VirtualKey.End => "TEXT_VK_END",
            VirtualKey.Home => "TEXT_VK_HOME",
            VirtualKey.Left => "TEXT_VK_LEFT",
            VirtualKey.Up => "TEXT_VK_UP",
            VirtualKey.Right => "TEXT_VK_RIGHT",
            VirtualKey.Down => "TEXT_VK_DOWN",
            VirtualKey.Select => "TEXT_VK_SELECT",
            VirtualKey.Print => "TEXT_VK_PRINT",
            VirtualKey.Execute => "TEXT_VK_EXECUTE",
            VirtualKey.Snapshot => "TEXT_VK_SNAPSHOT",
            VirtualKey.Insert => "TEXT_VK_INSERT",
            VirtualKey.Delete => "TEXT_VK_DELETE",
            VirtualKey.Help => "TEXT_VK_HELP",
            VirtualKey.Number0 => "TEXT_VK_NUMBER0",
            VirtualKey.Number1 => "TEXT_VK_NUMBER1",
            VirtualKey.Number2 => "TEXT_VK_NUMBER2",
            VirtualKey.Number3 => "TEXT_VK_NUMBER3",
            VirtualKey.Number4 => "TEXT_VK_NUMBER4",
            VirtualKey.Number5 => "TEXT_VK_NUMBER5",
            VirtualKey.Number6 => "TEXT_VK_NUMBER6",
            VirtualKey.Number7 => "TEXT_VK_NUMBER7",
            VirtualKey.Number8 => "TEXT_VK_NUMBER8",
            VirtualKey.Number9 => "TEXT_VK_NUMBER9",
            VirtualKey.A => "TEXT_VK_A",
            VirtualKey.B => "TEXT_VK_B",
            VirtualKey.C => "TEXT_VK_C",
            VirtualKey.D => "TEXT_VK_D",
            VirtualKey.E => "TEXT_VK_E",
            VirtualKey.F => "TEXT_VK_F",
            VirtualKey.G => "TEXT_VK_G",
            VirtualKey.H => "TEXT_VK_H",
            VirtualKey.I => "TEXT_VK_I",
            VirtualKey.J => "TEXT_VK_J",
            VirtualKey.K => "TEXT_VK_K",
            VirtualKey.L => "TEXT_VK_L",
            VirtualKey.M => "TEXT_VK_M",
            VirtualKey.N => "TEXT_VK_N",
            VirtualKey.O => "TEXT_VK_O",
            VirtualKey.P => "TEXT_VK_P",
            VirtualKey.Q => "TEXT_VK_Q",
            VirtualKey.R => "TEXT_VK_R",
            VirtualKey.S => "TEXT_VK_S",
            VirtualKey.T => "TEXT_VK_T",
            VirtualKey.U => "TEXT_VK_U",
            VirtualKey.V => "TEXT_VK_V",
            VirtualKey.W => "TEXT_VK_W",
            VirtualKey.X => "TEXT_VK_X",
            VirtualKey.Y => "TEXT_VK_Y",
            VirtualKey.Z => "TEXT_VK_Z",
            VirtualKey.LeftWindows or VirtualKey.RightWindows => "TEXT_VK_WINDOWS",
            VirtualKey.Application => "TEXT_VK_APPLICATION",
            VirtualKey.Sleep => "TEXT_VK_SLEEP",
            VirtualKey.NumberPad0 => "TEXT_VK_NUMBERPAD0",
            VirtualKey.NumberPad1 => "TEXT_VK_NUMBERPAD1",
            VirtualKey.NumberPad2 => "TEXT_VK_NUMBERPAD2",
            VirtualKey.NumberPad3 => "TEXT_VK_NUMBERPAD3",
            VirtualKey.NumberPad4 => "TEXT_VK_NUMBERPAD4",
            VirtualKey.NumberPad5 => "TEXT_VK_NUMBERPAD5",
            VirtualKey.NumberPad6 => "TEXT_VK_NUMBERPAD6",
            VirtualKey.NumberPad7 => "TEXT_VK_NUMBERPAD7",
            VirtualKey.NumberPad8 => "TEXT_VK_NUMBERPAD8",
            VirtualKey.NumberPad9 => "TEXT_VK_NUMBERPAD9",
            VirtualKey.Multiply => "TEXT_VK_MULTIPLY",
            VirtualKey.Add or VK_OEM_PLUS => "TEXT_VK_ADD",
            VirtualKey.Separator => "TEXT_VK_SEPARATOR",
            VirtualKey.Subtract or VK_OEM_MINUS => "TEXT_VK_SUBTRACT",
            VirtualKey.Decimal => "TEXT_VK_DECIMAL",
            VirtualKey.Divide => "TEXT_VK_DIVIDE",
            VirtualKey.F1 => "TEXT_VK_F1",
            VirtualKey.F2 => "TEXT_VK_F2",
            VirtualKey.F3 => "TEXT_VK_F3",
            VirtualKey.F4 => "TEXT_VK_F4",
            VirtualKey.F5 => "TEXT_VK_F5",
            VirtualKey.F6 => "TEXT_VK_F6",
            VirtualKey.F7 => "TEXT_VK_F7",
            VirtualKey.F8 => "TEXT_VK_F8",
            VirtualKey.F9 => "TEXT_VK_F9",
            VirtualKey.F10 => "TEXT_VK_F10",
            VirtualKey.F11 => "TEXT_VK_F11",
            VirtualKey.F12 => "TEXT_VK_F12",
            VirtualKey.F13 => "TEXT_VK_F13",
            VirtualKey.F14 => "TEXT_VK_F14",
            VirtualKey.F15 => "TEXT_VK_F15",
            VirtualKey.F16 => "TEXT_VK_F16",
            VirtualKey.F17 => "TEXT_VK_F17",
            VirtualKey.F18 => "TEXT_VK_F18",
            VirtualKey.F19 => "TEXT_VK_F19",
            VirtualKey.F20 => "TEXT_VK_F20",
            VirtualKey.F21 => "TEXT_VK_F21",
            VirtualKey.F22 => "TEXT_VK_F22",
            VirtualKey.F23 => "TEXT_VK_F23",
            VirtualKey.F24 => "TEXT_VK_F24",
            //VirtualKey.NavigationView => "TEXT_VK_NAVIGATIONVIEW",
            //VirtualKey.NavigationMenu => "TEXT_VK_NAVIGATIONMENU",
            //VirtualKey.NavigationUp => "TEXT_VK_NAVIGATIONUP",
            //VirtualKey.NavigationDown => "TEXT_VK_NAVIGATIONDOWN",
            //VirtualKey.NavigationLeft => "TEXT_VK_NAVIGATIONLEFT",
            //VirtualKey.NavigationRight => "TEXT_VK_NAVIGATIONRIGHT",
            //VirtualKey.NavigationAccept => "TEXT_VK_NAVIGATIONACCEPT",
            //VirtualKey.NavigationCancel => "TEXT_VK_NAVIGATIONCANCEL",
            VirtualKey.NumberKeyLock => "TEXT_VK_NUMBERKEYLOCK",
            VirtualKey.Scroll => "TEXT_VK_SCROLL",
            VirtualKey.LeftShift or VirtualKey.RightShift => "TEXT_VK_SHIFT",
            VirtualKey.LeftControl or VirtualKey.RightControl => "TEXT_VK_CONTROL",
            VirtualKey.LeftMenu or VirtualKey.RightMenu => "TEXT_VK_MENU",
            //VirtualKey.GoBack => "TEXT_VK_GOBACK",
            //VirtualKey.GoForward => "TEXT_VK_GOFORWARD",
            //VirtualKey.Refresh => "TEXT_VK_REFRESH",
            //VirtualKey.Stop => "TEXT_VK_STOP",
            //VirtualKey.Search => "TEXT_VK_SEARCH",
            //VirtualKey.Favorites => "TEXT_VK_FAVORITES",
            //VirtualKey.GoHome => "TEXT_VK_GOHOME",
            //VirtualKey.GamepadA => "TEXT_VK_GAMEPADA",
            //VirtualKey.GamepadB => "TEXT_VK_GAMEPADB",
            //VirtualKey.GamepadX => "TEXT_VK_GAMEPADX",
            //VirtualKey.GamepadY => "TEXT_VK_GAMEPADY",
            //VirtualKey.GamepadRightShoulder => "TEXT_VK_GAMEPADRIGHTSHOULDER",
            //VirtualKey.GamepadLeftShoulder => "TEXT_VK_GAMEPADLEFTSHOULDER",
            //VirtualKey.GamepadLeftTrigger => "TEXT_VK_GAMEPADLEFTTRIGGER",
            //VirtualKey.GamepadRightTrigger => "TEXT_VK_GAMEPADRIGHTTRIGGER",
            //VirtualKey.GamepadDPadUp => "TEXT_VK_GAMEPADDPADUP",
            //VirtualKey.GamepadDPadDown => "TEXT_VK_GAMEPADDPADDOWN",
            //VirtualKey.GamepadDPadLeft => "TEXT_VK_GAMEPADDPADLEFT",
            //VirtualKey.GamepadDPadRight => "TEXT_VK_GAMEPADDPADRIGHT",
            //VirtualKey.GamepadMenu => "TEXT_VK_GAMEPADMENU",
            //VirtualKey.GamepadView => "TEXT_VK_GAMEPADVIEW",
            //VirtualKey.GamepadLeftThumbstickButton => "TEXT_VK_GAMEPADLEFTTHUMBSTICKBUTTON",
            //VirtualKey.GamepadRightThumbstickButton => "TEXT_VK_GAMEPADRIGHTTHUMBSTICKBUTTON",
            //VirtualKey.GamepadLeftThumbstickUp => "TEXT_VK_GAMEPADLEFTTHUMBSTICKUP",
            //VirtualKey.GamepadLeftThumbstickDown => "TEXT_VK_GAMEPADLEFTTHUMBSTICKDOWN",
            //VirtualKey.GamepadLeftThumbstickRight => "TEXT_VK_GAMEPADLEFTTHUMBSTICKRIGHT",
            //VirtualKey.GamepadLeftThumbstickLeft => "TEXT_VK_GAMEPADLEFTTHUMBSTICKLEFT",
            //VirtualKey.GamepadRightThumbstickUp => "TEXT_VK_GAMEPADRIGHTTHUMBSTICKUP",
            //VirtualKey.GamepadRightThumbstickDown => "TEXT_VK_GAMEPADRIGHTTHUMBSTICKDOWN",
            //VirtualKey.GamepadRightThumbstickRight => "TEXT_VK_GAMEPADRIGHTTHUMBSTICKRIGHT",
            //VirtualKey.GamepadRightThumbstickLeft => "TEXT_VK_GAMEPADRIGHTTHUMBSTICKLEFT",
            _ => string.Empty,
        };
    }

    private static bool IsKeyDown(VirtualKey key)
    {
        return CoreWindow.GetForCurrentThread() is CoreWindow window
            && window.GetKeyState(key).HasFlag(CoreVirtualKeyStates.Down);
    }
}
