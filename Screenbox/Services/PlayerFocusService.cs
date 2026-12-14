using System;
using CommunityToolkit.WinUI;
using Screenbox.Core.Services;
using Windows.System;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace Screenbox.Services;

/// <summary>
/// Tracks WinRT UI focus, open popups, engaged sliders, and <see cref="InputPane"/> visibility for the player.
/// </summary>
public sealed class PlayerFocusService : IPlayerFocusService
{
    public static readonly DependencyProperty IsHiddenFocusTargetProperty = DependencyProperty.RegisterAttached(
        "IsHiddenFocusTarget",
        typeof(bool),
        typeof(PlayerFocusService),
        new PropertyMetadata(false));

    public static bool GetIsHiddenFocusTarget(DependencyObject obj) => (bool)obj.GetValue(IsHiddenFocusTargetProperty);

    public static void SetIsHiddenFocusTarget(DependencyObject obj, bool value) => obj.SetValue(IsHiddenFocusTargetProperty, value);

    private EventHandler? _focusChanged;
    private EventHandler<bool>? _inputPaneVisibilityChanged;
    private bool _focusHooked;
    private bool _inputPaneHooked;
    private WeakReference<Control>? _focusBeforeInputPane;

    /// <inheritdoc />
    public event EventHandler? FocusChanged
    {
        add
        {
            EnsureAttached();
            _focusChanged += value;
        }
        remove => _focusChanged -= value;
    }

    /// <inheritdoc />
    public event EventHandler<bool>? InputPaneVisibilityChanged
    {
        add
        {
            EnsureAttached();
            _inputPaneVisibilityChanged += value;
        }
        remove => _inputPaneVisibilityChanged -= value;
    }

    /// <inheritdoc />
    public bool IsInputPaneOpen
    {
        get
        {
            EnsureAttached();
            return _isInputPaneOpen;
        }
        private set => _isInputPaneOpen = value;
    }

    private bool _isInputPaneOpen;

    /// <inheritdoc />
    public bool HasBlockingPopupOrEngagedSlider
    {
        get
        {
            EnsureAttached();
            return CheckHasBlockingPopupOrEngagedSlider();
        }
    }

    /// <inheritdoc />
    public bool IsFocusOnHiddenTarget
    {
        [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
        get
        {
            try
            {
                return FocusManager.GetFocusedElement() is DependencyObject depObj && GetIsHiddenFocusTarget(depObj);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    [DynamicWindowsRuntimeCast(typeof(Slider))]
    [DynamicWindowsRuntimeCast(typeof(ToolTip))]
    private static bool CheckHasBlockingPopupOrEngagedSlider()
    {
        try
        {
            if (FocusManager.GetFocusedElement() is Slider { IsFocusEngaged: true })
            {
                return true;
            }

            Window? currentWindow = Window.Current;
            if (currentWindow is null)
            {
                return false;
            }

            foreach (Popup popup in VisualTreeHelper.GetOpenPopups(currentWindow))
            {
                if (popup.IsOpen && popup.Child is not ToolTip)
                {
                    return true;
                }
            }
        }
        catch (Exception)
        {
            // Ignore if Window.Current is unavailable.
        }

        return false;
    }

    public PlayerFocusService()
    {
        EnsureAttached();
    }

    private void EnsureAttached()
    {
        if (!_focusHooked)
        {
            try
            {
                if (Window.Current is not null)
                {
                    FocusManager.GotFocus += OnFocusManagerGotFocus;
                    _focusHooked = true;
                }
            }
            catch (Exception)
            {
                // Window.Current may not be initialized yet during App construction.
            }
        }

        if (!_inputPaneHooked)
        {
            try
            {
                if (Window.Current?.CoreWindow is not null)
                {
                    InputPane inputPane = InputPane.GetForCurrentView();
                    inputPane.Showing += OnInputPaneShowing;
                    inputPane.Hiding += OnInputPaneHiding;
                    _inputPaneHooked = true;
                }
            }
            catch (Exception)
            {
                // InputPane may be unavailable in non-standard/headless views.
            }
        }
    }

    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private void OnFocusManagerGotFocus(object? sender, FocusManagerGotFocusEventArgs e)
    {
        if (e.NewFocusedElement is DependencyObject depObj && GetIsHiddenFocusTarget(depObj))
        {
            return;
        }

        _focusChanged?.Invoke(this, EventArgs.Empty);
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private void OnInputPaneShowing(InputPane sender, InputPaneVisibilityEventArgs args)
    {
        IsInputPaneOpen = true;
        try
        {
            object? focused = FocusManager.GetFocusedElement();
            Control? control = focused switch
            {
                Control c => c,
                DependencyObject depObj => depObj.FindAscendantOrSelf<Control>(),
                _ => null
            };
            _focusBeforeInputPane = control is not null ? new WeakReference<Control>(control) : null;
        }
        catch (Exception)
        {
            _focusBeforeInputPane = null;
        }

        _inputPaneVisibilityChanged?.Invoke(this, true);
    }

    private void OnInputPaneHiding(InputPane sender, InputPaneVisibilityEventArgs args)
    {
        IsInputPaneOpen = false;
        WeakReference<Control>? savedFocus = _focusBeforeInputPane;
        _focusBeforeInputPane = null;
        _inputPaneVisibilityChanged?.Invoke(this, false);

        if (savedFocus is null)
        {
            return;
        }

        DispatcherQueue? queue = DispatcherQueue.GetForCurrentThread();
        if (queue is null)
        {
            return;
        }

        queue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            try
            {
                if (FocusManager.GetFocusedElement() is Control { IsLoaded: true, Visibility: Visibility.Visible })
                {
                    return;
                }

                if (HasOpenOverlayPopup())
                {
                    return;
                }

                if (savedFocus.TryGetTarget(out Control? target) &&
                    target.IsLoaded &&
                    target.IsEnabled &&
                    target.Visibility == Visibility.Visible)
                {
                    target.Focus(FocusState.Programmatic);
                }
            }
            catch (Exception)
            {
                // Best-effort focus restoration after InputPane closes.
            }
        });
    }

    [DynamicWindowsRuntimeCast(typeof(ToolTip))]
    private static bool HasOpenOverlayPopup()
    {
        Window? currentWindow = Window.Current;
        if (currentWindow is null)
        {
            return false;
        }

        foreach (Popup popup in VisualTreeHelper.GetOpenPopups(currentWindow))
        {
            if (popup.IsOpen && popup.Child is not ToolTip)
            {
                return true;
            }
        }

        return false;
    }
}
