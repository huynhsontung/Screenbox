using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.Animations;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Shapes;

using NavigationView = Microsoft.UI.Xaml.Controls.NavigationView;
using NavigationViewDisplayMode = Microsoft.UI.Xaml.Controls.NavigationViewDisplayMode;
using NavigationViewDisplayModeChangedEventArgs = Microsoft.UI.Xaml.Controls.NavigationViewDisplayModeChangedEventArgs;
using NavigationViewItem = Microsoft.UI.Xaml.Controls.NavigationViewItem;
using NavigationViewPaneClosingEventArgs = Microsoft.UI.Xaml.Controls.NavigationViewPaneClosingEventArgs;
using NavigationViewPaneDisplayMode = Microsoft.UI.Xaml.Controls.NavigationViewPaneDisplayMode;

namespace Screenbox.UI.Controls;

/// <summary>
/// Represents a custom navigation view that extends the functionality of the
/// <see cref="NavigationView"/> control.
/// </summary>
/// <remarks>
/// The <see cref="NavigationViewEx"/> provides additional features, such as customizable access keys,
/// keyboard accelerators, and built-in buttons styling. It also supports rendering an overlay with
/// configurable z-order and custom content, while allowing the navigation pane and main content
/// visibility to be changed independently of the overlay.
/// <para>Key features include:</para>
/// <list type="bullet">
/// <item><description><b>Overlay:</b> Display custom content above the main content without obscuring the pane. The layer order can be customized.</description></item>
/// <item><description><b>Styling:</b> Change the style of the built-in buttons.</description></item>
/// <item><description><b>Accessibility:</b> Assign access keys and keyboard accelerators to each built-in button individually.</description></item>
/// <item><description><b>Motion:</b> Fluid animations for content when visibility changes.</description></item>
/// </list>
/// </remarks>
/// <example>
/// This example shows how to create a simple NavigationView with an overlay,
/// including some of its new capabilities.
/// <code lang="xml"><![CDATA[
/// <local:NavigationViewEx BackButtonAccessKey="B"
///                         CloseButtonStyle="{StaticResource CustomButtonStyle}"
///                         OverlayZIndex="2">
///     <local:NavigationViewEx.PaneToggleButtonKeyboardAccelerators>
///         <KeyboardAccelerator Key="T" Modifiers="Control" />
///     </local:NavigationViewEx.PaneToggleButtonKeyboardAccelerators>
/// 
///     <local:NavigationViewEx.Overlay>
///         <Border Background="Red" Height="200" />
///     </local:NavigationViewEx.Overlay>
/// </local:NavigationViewEx>
/// ]]></code>
/// </example>
public sealed partial class NavigationViewEx : NavigationView
{
    private const string TogglePaneButtonName = "TogglePaneButton";
    private const string RootSplitViewName = "RootSplitView";
    private const string PaneContentGridName = "PaneContentGrid";
    private const string ContentGridName = "ContentGrid";
    private const string TopNavAreaName = "TopNavArea";
    private const string SearchButtonName = "PaneAutoSuggestButton";
    private const string PaneToggleButtonGridName = "PaneToggleButtonGrid";
    private const string NavViewBackButton = "NavigationViewBackButton";
    private const string NavViewCloseButton = "NavigationViewCloseButton";
    private const string NavViewSettingsItem = "SettingsItem";

    private const string ShadowCaster = "ShadowCaster";

    private static readonly ImplicitAnimationSet _slowFadeInAnimationSet = new()
    {
       new OpacityAnimation { To = 1, Duration = TimeSpan.FromMilliseconds(250), EasingType = EasingType.Linear }
    };
    private static readonly ImplicitAnimationSet _slowFadeOutAnimationSet = new()
    {
        new OpacityAnimation { To = 0, Duration = TimeSpan.FromMilliseconds(250), EasingType = EasingType.Linear }
    };
    private static readonly ImplicitAnimationSet _paneShowAnimationSet = new()
    {
       new TranslationAnimation { From = "-48,0,0", To = "0,0,0", Duration = TimeSpan.FromMilliseconds(167), EasingMode = EasingMode.EaseOut },
    };
    private ImplicitAnimationSet? _contentShowAnimationSet;
    private ImplicitAnimationSet? _contentHideAnimationSet;

    private Grid? _overlayRoot;
    private Border? _overlayChildBorder;
    private Rectangle? _overlayChildRectangle;
    private SplitView? _splitView;
    private Grid? _paneToggleButtonGrid;
    private Grid? _contentGrid;
    private Grid? _paneContentGrid;
    private UIElement? _topNavArea;
    private Button? _paneSearchButton;
    private Button? _backButton;
    private Button? _closeButton;
    private long _paneDisplayModeCallbackToken;

    /// <summary>
    /// Initializes a new instance of the <see cref="NavigationViewEx"/> class.
    /// </summary>
    public NavigationViewEx()
    {
        DefaultStyleKey = typeof(NavigationView);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        DisplayModeChanged += OnDisplayModeChanged;
        PaneOpening += OnPaneOpening;
        PaneClosing += OnPaneClosing;

        BackButtonKeyboardAccelerators = new List<KeyboardAccelerator>();
        PaneToggleButtonKeyboardAccelerators = new List<KeyboardAccelerator>();
        PaneSearchButtonKeyboardAccelerators = new List<KeyboardAccelerator>();
        SettingsItemKeyboardAccelerators = new List<KeyboardAccelerator>();
    }

    [DynamicWindowsRuntimeCast(typeof(SplitView))]
    [DynamicWindowsRuntimeCast(typeof(Grid))]
    [DynamicWindowsRuntimeCast(typeof(UIElement))]
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        _splitView = (SplitView?)GetTemplateChild(RootSplitViewName);
        _contentGrid = (Grid?)GetTemplateChild(ContentGridName);
        _topNavArea = GetTemplateChild(TopNavAreaName) as UIElement;

        if (_paneDisplayModeCallbackToken != 0)
        {
            UnregisterPropertyChangedCallback(PaneDisplayModeProperty, _paneDisplayModeCallbackToken);
        }

        _paneDisplayModeCallbackToken = RegisterPropertyChangedCallback(PaneDisplayModeProperty, OnPaneDisplayModeChanged);

        if (GetTemplateChild(PaneContentGridName) is Grid paneContentGrid)
        {
            _paneContentGrid = paneContentGrid;

            // Set implicit animation to play when the SplitView pane visibility changes.
            Implicit.SetShowAnimations(paneContentGrid, _paneShowAnimationSet);
            // Do not use HideAnimations, it causes the AutoSuggestBox to flicker for a few frames.
        }

        if (GetTemplateChild(PaneToggleButtonGridName) is Grid paneToggleButtonGrid)
        {
            _paneToggleButtonGrid = paneToggleButtonGrid;

            // Set implicit animations to play when ContentVisibility changes.
            Implicit.SetShowAnimations(paneToggleButtonGrid, _slowFadeInAnimationSet);
            Implicit.SetHideAnimations(paneToggleButtonGrid, _slowFadeOutAnimationSet);
        }

        if (GetTemplateChild(ShadowCaster) is Grid shadowCaster)
        {
            shadowCaster.Translation = new Vector3(0, 0, 32);
        }

        LoadOverlay();
        UpdateOverlayLayout();
        UpdateContentVisibility();
        UpdatePaneToggleButton();
        UpdatePaneSearchButton();
        UpdateBackButton();
        UpdateCloseButton();
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        if (ContentVisibility == Visibility.Visible)
        {
            // Invoke the search experience with the gamepad Y button.
            // https://learn.microsoft.com/en-us/previous-versions/windows/uwp/xbox-apps/designing-for-tv#search-experience
            // https://learn.microsoft.com/en-us/windows/uwp/ui-input/gamepad-and-remote-interactions#accelerator-support
            if (e.Key == VirtualKey.GamepadY && !HasOpenModalPopup())
            {
                if (PaneDisplayMode == NavigationViewPaneDisplayMode.Top &&
                    AutoSuggestBox is { Visibility: Visibility.Visible, IsEnabled: true } autoSuggestBox &&
                    autoSuggestBox.Focus(FocusState.Programmatic))
                {
                    e.Handled = true;
                    return;
                }

                if (_paneSearchButton is not null)
                {
                    if (!IsPaneOpen)
                    {
                        IsPaneOpen = true;
                    }

                    AutoSuggestBox?.Focus(FocusState.Programmatic);
                    e.Handled = true;
                    return;
                }
            }

            base.OnKeyDown(e);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Overlay is not null && _splitView?.FindDescendant<Grid>() is { } splitViewGrid)
        {
            splitViewGrid.Children.Add(_overlayRoot);
        }

        if (IsSettingsVisible &&
            _splitView?.FindDescendant<NavigationViewItem>(s => s.Name.Equals(NavViewSettingsItem, StringComparison.Ordinal)) is { } settingsItem)
        {
            if (!string.IsNullOrEmpty(SettingsItemAccessKey))
            {
                settingsItem.AccessKey = SettingsItemAccessKey;
            }

            if (SettingsItemKeyboardAccelerators != null)
            {
                foreach (var item in SettingsItemKeyboardAccelerators)
                {
                    settingsItem.KeyboardAccelerators.Add(item);
                }
            }
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DisplayModeChanged -= OnDisplayModeChanged;
        PaneOpening -= OnPaneOpening;
        PaneClosing -= OnPaneClosing;

        if (_overlayChildRectangle is not null)
        {
            _overlayChildRectangle.Tapped -= OverlayLightDismissLayer_OnTapped;
        }

        if (_paneDisplayModeCallbackToken != 0)
        {
            UnregisterPropertyChangedCallback(PaneDisplayModeProperty, _paneDisplayModeCallbackToken);
            _paneDisplayModeCallbackToken = 0;
        }

        _overlayRoot = null;
        _overlayChildBorder = null;
        _overlayChildRectangle = null;
        _splitView = null;
        _paneToggleButtonGrid = null;
        _contentGrid = null;
        _paneContentGrid = null;
        _topNavArea = null;
        _paneSearchButton = null;
        _backButton = null;
        _closeButton = null;
    }

    private void OnDisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
    {
        UpdateOverlayLayout();
    }

    private void OnPaneOpening(NavigationView sender, object args)
    {
        UpdateOverlayLayout();
    }

    private void OnPaneClosing(NavigationView sender, NavigationViewPaneClosingEventArgs args)
    {
        // This ensures closing the pane via the gamepad 'B' button correctly
        // hides the overlay dismiss layer.
        _ = Dispatcher.RunAsync(CoreDispatcherPriority.Low, UpdateOverlayLayout);
    }

    private void OverlayLightDismissLayer_OnTapped(object sender, TappedRoutedEventArgs e)
    {
        if (DisplayMode != NavigationViewDisplayMode.Expanded && IsPaneOpen)
        {
            IsPaneOpen = false;
        }
    }

    private void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        var property = e.Property;

        if (property == OverlayProperty)
        {
            LoadOverlay();
        }
        else if (property == OverlayZIndexProperty)
        {
            UpdateOverlayZIndex();
        }
        else if (property == BackButtonStyleProperty)
        {
            UpdateBackButtonStyle();
            UpdateCloseButtonStyle();
        }
        else if (property == PaneSearchButtonStyleProperty)
        {
            UpdatePaneSearchButtonStyle();
        }
    }

    private void UpdateContentVisibility()
    {
        if (_paneToggleButtonGrid is not null)
        {
            _paneToggleButtonGrid.Visibility = ContentVisibility;
        }

        if (_contentGrid is not null)
        {
            _contentGrid.Visibility = ContentVisibility;
            UpdateContentGridAnimations();
        }

        if (_paneContentGrid is not null)
        {
            _paneContentGrid.Visibility = ContentVisibility;
        }

        if (_topNavArea is not null)
        {
            _topNavArea.Visibility = PaneDisplayMode == NavigationViewPaneDisplayMode.Top
                ? ContentVisibility
                : Visibility.Collapsed;
        }
    }

    private void OnPaneDisplayModeChanged(DependencyObject sender, DependencyProperty dp)
    {
        UpdateContentVisibility();
        UpdateOverlayLayout();
    }

    [DynamicWindowsRuntimeCast(typeof(ToolTip))]
    private bool HasOpenModalPopup()
    {
        IReadOnlyList<Popup> popups = XamlRoot is not null
            ? VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot)
            : Window.Current is not null
                ? VisualTreeHelper.GetOpenPopups(Window.Current)
                : Array.Empty<Popup>();

        foreach (Popup popup in popups)
        {
            if (popup.IsOpen && popup.Child is not ToolTip)
            {
                return true;
            }
        }

        return false;
    }

    private void LoadOverlay()
    {
        if (Overlay is null) return;

        if (_overlayRoot is null)
        {
            var overlayRoot = new Grid { Name = "OverlayRoot" };
            Grid.SetColumnSpan(overlayRoot, 2);

            _overlayRoot = overlayRoot;

            var overlayBorder = new Border();
            _overlayChildBorder = overlayBorder;

            var rect = new Rectangle
            {
                Name = "LightDismissLayer",
                Fill = new SolidColorBrush(Colors.Transparent),
                Visibility = Visibility.Collapsed
            };
            rect.Tapped += OverlayLightDismissLayer_OnTapped;

            _overlayChildRectangle = rect;
        }

        if (_overlayChildBorder is not null)
        {
            _overlayChildBorder.Child = Overlay;
        }

        _overlayRoot.Children.Clear();
        _overlayRoot.Children.Add(_overlayChildBorder);
        _overlayRoot.Children.Add(_overlayChildRectangle);
    }

    private void UpdateOverlayZIndex()
    {
        if (_overlayRoot is null) return;

        Canvas.SetZIndex(_overlayRoot, OverlayZIndex);
    }

    private void UpdateOverlayLayout()
    {
        if (_overlayRoot is null) return;

        // Mirror SplitView content area and light-dismiss visual behavior.
        if (ContentVisibility == Visibility.Collapsed)
        {
            Grid.SetColumn(_overlayRoot, 0);
            Grid.SetColumnSpan(_overlayRoot, 2);
            UpdateOverlayLightDismissLayerVisibility();
            return;
        }

        if (PaneDisplayMode == NavigationViewPaneDisplayMode.Top)
        {
            Grid.SetColumn(_overlayRoot, 0);
            Grid.SetColumnSpan(_overlayRoot, 2);
        }
        else
        {
            switch (DisplayMode)
            {
                case NavigationViewDisplayMode.Expanded:
                case NavigationViewDisplayMode.Compact:
                    Grid.SetColumn(_overlayRoot, 1);
                    Grid.SetColumnSpan(_overlayRoot, 1);
                    break;
                case NavigationViewDisplayMode.Minimal:
                default:
                    Grid.SetColumn(_overlayRoot, 0);
                    Grid.SetColumnSpan(_overlayRoot, 2);
                    break;
            }
        }

        UpdateOverlayLightDismissLayerFill();
        UpdateOverlayLightDismissLayerVisibility();
    }

    private void UpdateOverlayLightDismissLayerFill()
    {
        if (_overlayChildRectangle is not null &&
            _splitView?.FindDescendant<Rectangle>(r => r.Name.Equals("LightDismissLayer", StringComparison.Ordinal)) is { } contentRootRect)
        {
            // We use the ContentGrid LightDismissLayer rectangle fill to avoid tracking
            // LightDismissOverlayMode, theme and high contrast changes ourselves.
            _overlayChildRectangle.Fill = contentRootRect.Fill;
        }
    }

    private void UpdateOverlayLightDismissLayerVisibility()
    {
        if (_overlayChildRectangle is null) return;

        bool showLightDismissLayer =
            (DisplayMode != NavigationViewDisplayMode.Expanded) &&
            IsPaneOpen &&
            (ContentVisibility == Visibility.Visible);

        _overlayChildRectangle.Visibility = showLightDismissLayer ? Visibility.Visible : Visibility.Collapsed;
    }

    [DynamicWindowsRuntimeCast(typeof(Button))]
    private void UpdatePaneToggleButton()
    {
        if (GetTemplateChild(TogglePaneButtonName) is Button paneToggleButton)
        {
            if (!string.IsNullOrEmpty(PaneToggleButtonAccessKey))
            {
                paneToggleButton.AccessKey = PaneToggleButtonAccessKey;
            }

            if (PaneToggleButtonKeyboardAccelerators != null)
            {
                var defaultKeyboardAccelerator = new KeyboardAccelerator
                {
                    Key = VirtualKey.Back,
                    Modifiers = VirtualKeyModifiers.Windows
                };

                // Remove the default (Windows + Back) key combination and reinstate it after our keyboard accelerators.
                // https://github.com/microsoft/microsoft-ui-xaml/blob/v2.8.7/dev/NavigationView/NavigationView.cpp#L407-L413
                paneToggleButton.KeyboardAccelerators.Clear();

                foreach (var item in PaneToggleButtonKeyboardAccelerators)
                {
                    paneToggleButton.KeyboardAccelerators.Add(item);
                }

                paneToggleButton.KeyboardAccelerators.Add(defaultKeyboardAccelerator);
            }
        }
    }

    [DynamicWindowsRuntimeCast(typeof(Button))]
    private void UpdatePaneSearchButton()
    {
        if (GetTemplateChild(SearchButtonName) is Button paneSearchButton)
        {
            _paneSearchButton = paneSearchButton;

            UpdatePaneSearchButtonStyle();

            if (!string.IsNullOrEmpty(PaneSearchButtonAccessKey))
            {
                paneSearchButton.AccessKey = PaneSearchButtonAccessKey;
            }

            if (PaneSearchButtonKeyboardAccelerators != null)
            {
                foreach (var item in PaneSearchButtonKeyboardAccelerators)
                {
                    paneSearchButton.KeyboardAccelerators.Add(item);
                    // TODO: Consolidate and add the same shortcuts to AutoSuggestBox.
                }
            }
        }
    }

    [DynamicWindowsRuntimeCast(typeof(Button))]
    private void UpdateBackButton()
    {
        if (GetTemplateChild(NavViewBackButton) is Button backButton)
        {
            _backButton = backButton;

            UpdateBackButtonStyle();

            if (!string.IsNullOrEmpty(BackButtonAccessKey))
            {
                backButton.AccessKey = BackButtonAccessKey;
            }

            if (BackButtonKeyboardAccelerators != null)
            {
                foreach (var item in BackButtonKeyboardAccelerators)
                {
                    backButton.KeyboardAccelerators.Add(item);
                }
            }
        }
    }

    [DynamicWindowsRuntimeCast(typeof(Button))]
    private void UpdateCloseButton()
    {
        if (GetTemplateChild(NavViewCloseButton) is Button closeButton)
        {
            _closeButton = closeButton;

            UpdateCloseButtonStyle();

            if (!string.IsNullOrEmpty(CloseButtonAccessKey))
            {
                closeButton.AccessKey = CloseButtonAccessKey;
            }

            if (CloseButtonKeyboardAccelerators != null)
            {
                foreach (var item in CloseButtonKeyboardAccelerators)
                {
                    closeButton.KeyboardAccelerators.Add(item);
                }
            }
        }
    }

    private void UpdateBackButtonStyle()
    {
        if (_backButton is not null && BackButtonStyle != null)
        {
            _backButton.Style = BackButtonStyle;
        }
    }

    private void UpdateCloseButtonStyle()
    {
        if (_closeButton is not null && BackButtonStyle != null)
        {
            _closeButton.Style = BackButtonStyle;
        }
    }

    private void UpdatePaneSearchButtonStyle()
    {
        if (_paneSearchButton is not null && PaneSearchButtonStyle != null)
        {
            _paneSearchButton.Style = PaneSearchButtonStyle;
        }
    }

    private string GetContentGridAnimationOffset(AnimationDirection? direction, bool isEntrance)
    {
        if (_contentGrid is null)
        {
            return "0,0,0";
        }

        string height = _contentGrid.ActualHeight.ToString(CultureInfo.InvariantCulture);
        string width = _contentGrid.ActualWidth.ToString(CultureInfo.InvariantCulture);

        return direction switch
        {
            AnimationDirection.Left => isEntrance ? "0,0,0" : $"-{width},0,0",
            AnimationDirection.Top => isEntrance ? "0,0,0" : $"0,-{height},0",
            AnimationDirection.Right => isEntrance ? "0,0,0" : $"{width},0,0",
            AnimationDirection.Bottom => isEntrance ? "0,0,0" : $"0,{height},0",
            _ => "0,0,0",
        };
    }

    private void UpdateContentGridAnimations()
    {
        var showAnimationSet = new ImplicitAnimationSet
        {
            new OpacityAnimation { To = 1, Duration = TimeSpan.FromMilliseconds(250), EasingType = EasingType.Linear }
        };
        var hideAnimationSet = new ImplicitAnimationSet
        {
            new OpacityAnimation { To = 0, Duration = TimeSpan.FromMilliseconds(167), EasingType = EasingType.Linear }
        };

        if (ContentTranslationDirection != null)
        {
            showAnimationSet.Add(new TranslationAnimation
            {
                To = GetContentGridAnimationOffset(ContentTranslationDirection, true),
                Duration = TimeSpan.FromMilliseconds(400),
                EasingMode = EasingMode.EaseOut
            });
            hideAnimationSet.Add(new TranslationAnimation
            {
                To = GetContentGridAnimationOffset(ContentTranslationDirection, false),
                Duration = TimeSpan.FromMilliseconds(250),
                EasingMode = EasingMode.EaseIn
            });
        }

        _contentShowAnimationSet = showAnimationSet;
        _contentHideAnimationSet = hideAnimationSet;

        if (_contentGrid is not null)
        {
            Implicit.SetShowAnimations(_contentGrid, _contentShowAnimationSet);
            Implicit.SetHideAnimations(_contentGrid, _contentHideAnimationSet);
        }
    }
}
