using System.Collections.Generic;
using CommunityToolkit.WinUI;
using Microsoft.Xaml.Interactivity;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

using NavigationView = Microsoft.UI.Xaml.Controls.NavigationView;
using NavigationViewDisplayModeChangedEventArgs = Microsoft.UI.Xaml.Controls.NavigationViewDisplayModeChangedEventArgs;
using NavigationViewItem = Microsoft.UI.Xaml.Controls.NavigationViewItem;
using NavigationViewItemSeparator = Microsoft.UI.Xaml.Controls.NavigationViewItemSeparator;
using NavigationViewPaneDisplayMode = Microsoft.UI.Xaml.Controls.NavigationViewPaneDisplayMode;

namespace Screenbox.Behaviors;

/// <summary>
/// Behavior that modifies the default focus finding for a better gamepad navigation experience.
/// </summary>
internal sealed partial class GamepadXYNavigationBehavior : Behavior<FrameworkElement>
{
    /// <summary>
    /// Identifies the <see cref="IsEnabled"/> dependency property.
    /// </summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.Register(
        nameof(IsEnabled),
        typeof(bool),
        typeof(GamepadXYNavigationBehavior),
        new PropertyMetadata(true));

    private long _paneDisplayModeCallbackToken;

    /// <summary>
    /// Gets or sets a value indicating whether D-pad XY navigation interception is active.
    /// </summary>
    public bool IsEnabled
    {
        get => (bool)GetValue(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    [DynamicWindowsRuntimeCast(typeof(NavigationView))]
    protected override void OnAttached()
    {
        base.OnAttached();
        AssociatedObject.KeyDown += AssociatedObjectOnKeyDown;
        if (AssociatedObject is NavigationView navView)
        {
            _paneDisplayModeCallbackToken = navView.RegisterPropertyChangedCallback(
                NavigationView.PaneDisplayModeProperty,
                NavView_OnPaneDisplayModeChanged);
            navView.Loaded += NavView_OnLoaded;
            navView.SizeChanged += NavView_OnSizeChanged;
            navView.DisplayModeChanged += NavView_OnDisplayModeChanged;
            UpdateXYFocus(navView);
        }
    }

    [DynamicWindowsRuntimeCast(typeof(NavigationView))]
    protected override void OnDetaching()
    {
        base.OnDetaching();
        AssociatedObject.KeyDown -= AssociatedObjectOnKeyDown;
        if (AssociatedObject is NavigationView navView)
        {
            if (_paneDisplayModeCallbackToken != 0)
            {
                navView.UnregisterPropertyChangedCallback(NavigationView.PaneDisplayModeProperty, _paneDisplayModeCallbackToken);
                _paneDisplayModeCallbackToken = 0;
            }

            navView.Loaded -= NavView_OnLoaded;
            navView.SizeChanged -= NavView_OnSizeChanged;
            navView.DisplayModeChanged -= NavView_OnDisplayModeChanged;
        }
    }

    [DynamicWindowsRuntimeCast(typeof(NavigationView))]
    private void NavView_OnPaneDisplayModeChanged(DependencyObject sender, DependencyProperty dp)
    {
        if (sender is NavigationView navView)
        {
            UpdateXYFocus(navView);
            DispatcherQueue.GetForCurrentThread()?.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                if (ReferenceEquals(AssociatedObject, navView))
                {
                    UpdateXYFocus(navView);
                }
            });
        }
    }

    [DynamicWindowsRuntimeCast(typeof(NavigationView))]
    private void NavView_OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is NavigationView navView)
        {
            UpdateXYFocus(navView);
        }
    }

    [DynamicWindowsRuntimeCast(typeof(NavigationView))]
    private void NavView_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is NavigationView navView)
        {
            UpdateXYFocus(navView);
        }
    }

    private void NavView_OnDisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
    {
        UpdateXYFocus(sender);
    }

    [DynamicWindowsRuntimeCast(typeof(NavigationView))]
    [DynamicWindowsRuntimeCast(typeof(NavigationViewItem))]
    [DynamicWindowsRuntimeCast(typeof(Control))]
    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private void AssociatedObjectOnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!IsEnabled)
        {
            return;
        }

        // Exit if not a Gamepad event
        if (e.OriginalKey is not ((>= VirtualKey.GamepadDPadUp and <= VirtualKey.GamepadDPadRight)
            or (>= VirtualKey.GamepadLeftThumbstickUp and <= VirtualKey.GamepadLeftThumbstickLeft)))
            return;

        DependencyObject? candidate = null;
        FindNextElementOptions options = new()
        {
            SearchRoot = AssociatedObject,
            XYFocusNavigationStrategyOverride = XYFocusNavigationStrategyOverride.Projection
        };

        object? focusedElement = FocusManager.GetFocusedElement();
        bool isNavView = focusedElement is NavigationViewItem ||
            (AssociatedObject is NavigationView navView &&
             navView.PaneDisplayMode == NavigationViewPaneDisplayMode.Top &&
             IsTopNavTarget(navView, focusedElement));
        bool isHorizontalList = IsInsideHorizontalListView(focusedElement as DependencyObject);
        switch (e.Key)
        {
            case VirtualKey.Up:
                candidate = FocusManager.FindNextElement(FocusNavigationDirection.Up, options);
                break;
            case VirtualKey.Down:
                candidate = FocusManager.FindNextElement(FocusNavigationDirection.Down, options);
                break;
            case VirtualKey.Left when !isNavView && !isHorizontalList:
                candidate = FocusManager.FindNextElement(FocusNavigationDirection.Left, options);
                break;
            case VirtualKey.Right when !isNavView && !isHorizontalList:
                candidate = FocusManager.FindNextElement(FocusNavigationDirection.Right, options);
                break;
        }

        if (candidate is Control control)
        {
            e.Handled = control.Focus(FocusState.Keyboard);
        }
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    [DynamicWindowsRuntimeCast(typeof(UIElement))]
    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    [DynamicWindowsRuntimeCast(typeof(NavigationViewItemSeparator))]
    private static void UpdateXYFocus(NavigationView navView)
    {
        ClearXYFocus(navView);
        if (navView.PaneDisplayMode != NavigationViewPaneDisplayMode.Top)
        {
            return;
        }

        var targets = new List<Control>();
        bool isLoaded = navView.IsLoaded;

        foreach (object item in navView.MenuItems)
        {
            if (item is NavigationViewItemSeparator || item is not Control control)
            {
                continue;
            }

            if (IsControlNavigable(control) && (!isLoaded || (control.ActualWidth > 0 && control.ActualHeight > 0)))
            {
                targets.Add(control);
            }
        }

        if (navView.FindDescendant("TopNavOverflowButton") is Control overflowButton &&
            IsControlNavigable(overflowButton) &&
            (!isLoaded || (overflowButton.ActualWidth > 0 && overflowButton.ActualHeight > 0)))
        {
            targets.Add(overflowButton);
        }

        if (GetNavigableSearchTarget(navView) is { } searchTarget &&
            (!isLoaded || (searchTarget.ActualWidth > 0 && searchTarget.ActualHeight > 0)))
        {
            targets.Add(searchTarget);
        }

        if (navView.PaneFooter is UIElement { Visibility: Visibility.Visible } footerElement)
        {
            if (footerElement is Control footerControl)
            {
                if (IsControlNavigable(footerControl))
                {
                    targets.Add(footerControl);
                }
            }
            else if (footerElement is DependencyObject footerRoot)
            {
                CollectFocusableDescendants(footerRoot, targets);
            }
        }

        foreach (object item in navView.FooterMenuItems)
        {
            if (item is NavigationViewItemSeparator || item is not Control control)
            {
                continue;
            }

            if (IsControlNavigable(control) && (!isLoaded || (control.ActualWidth > 0 && control.ActualHeight > 0)))
            {
                targets.Add(control);
            }
        }

        bool isRtl = navView.FlowDirection == FlowDirection.RightToLeft;
        for (int i = 0; i < targets.Count; i++)
        {
            Control current = targets[i];
            if (i > 0)
            {
                if (isRtl)
                {
                    current.XYFocusRight = targets[i - 1];
                }
                else
                {
                    current.XYFocusLeft = targets[i - 1];
                }
            }

            if (i < targets.Count - 1)
            {
                if (isRtl)
                {
                    current.XYFocusLeft = targets[i + 1];
                }
                else
                {
                    current.XYFocusRight = targets[i + 1];
                }
            }
        }
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    [DynamicWindowsRuntimeCast(typeof(TextBox))]
    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private static void ClearXYFocus(NavigationView navView)
    {
        foreach (object item in navView.MenuItems)
        {
            if (item is Control control)
            {
                ClearControlXYFocus(control);
            }
        }

        foreach (object item in navView.FooterMenuItems)
        {
            if (item is Control control)
            {
                ClearControlXYFocus(control);
            }
        }

        if (navView.AutoSuggestBox is Control searchBox)
        {
            ClearControlXYFocus(searchBox);
            if (searchBox.FindDescendant<TextBox>() is { } innerTextBox)
            {
                ClearControlXYFocus(innerTextBox);
            }
        }

        if (navView.FindDescendant("TopNavOverflowButton") is Control overflowButton)
        {
            ClearControlXYFocus(overflowButton);
        }

        if (navView.PaneFooter is Control footerControl)
        {
            ClearControlXYFocus(footerControl);
        }
        else if (navView.PaneFooter is DependencyObject footerRoot)
        {
            var descendants = new List<Control>();
            CollectAllControlDescendants(footerRoot, descendants);
            foreach (Control descendant in descendants)
            {
                ClearControlXYFocus(descendant);
            }
        }
    }

    [DynamicWindowsRuntimeCast(typeof(ItemsStackPanel))]
    private static bool IsInsideHorizontalListView(DependencyObject? focusedObj)
    {
        if (focusedObj is null)
        {
            return false;
        }

        ListViewBase? listView = focusedObj.FindAscendant<ListViewBase>();
        if (listView is null)
        {
            return false;
        }

        if (listView.ItemsPanelRoot is ItemsStackPanel { Orientation: Orientation.Horizontal })
        {
            return true;
        }

        return ScrollViewer.GetHorizontalScrollMode(listView) != ScrollMode.Disabled &&
               ScrollViewer.GetVerticalScrollMode(listView) == ScrollMode.Disabled;
    }

    private static void ClearControlXYFocus(Control control)
    {
        control.ClearValue(Control.XYFocusLeftProperty);
        control.ClearValue(Control.XYFocusRightProperty);
    }

    private static bool IsControlNavigable(Control control) =>
        control.Visibility == Visibility.Visible && control.IsEnabled && control.IsTabStop;

    [DynamicWindowsRuntimeCast(typeof(Control))]
    [DynamicWindowsRuntimeCast(typeof(TextBox))]
    private static Control? GetNavigableSearchTarget(NavigationView navView)
    {
        if (navView.AutoSuggestBox is not Control { Visibility: Visibility.Visible, IsEnabled: true } searchBox)
        {
            return null;
        }

        if (IsControlNavigable(searchBox))
        {
            return searchBox;
        }

        return searchBox.FindDescendant<TextBox>() is { } innerTextBox && IsControlNavigable(innerTextBox)
            ? innerTextBox
            : null;
    }

    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    [DynamicWindowsRuntimeCast(typeof(Control))]
    private static bool IsTopNavTarget(NavigationView navView, object? focusedElement)
    {
        if (focusedElement is not DependencyObject focusedObj)
        {
            return false;
        }

        if (navView.AutoSuggestBox is DependencyObject searchBox && IsDescendantOf(focusedObj, searchBox))
        {
            return true;
        }

        if (navView.PaneFooter is DependencyObject paneFooter && IsDescendantOf(focusedObj, paneFooter))
        {
            return true;
        }

        if (navView.FindDescendant("TopNavOverflowButton") is DependencyObject overflowButton &&
            ReferenceEquals(focusedObj, overflowButton))
        {
            return true;
        }

        if (focusedObj is Control control)
        {
            foreach (object item in navView.MenuItems)
            {
                if (ReferenceEquals(item, control))
                {
                    return true;
                }
            }

            foreach (object item in navView.FooterMenuItems)
            {
                if (ReferenceEquals(item, control))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsDescendantOf(DependencyObject element, DependencyObject ancestor)
    {
        DependencyObject? current = element;
        while (current is not null)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    [DynamicWindowsRuntimeCast(typeof(UIElement))]
    [DynamicWindowsRuntimeCast(typeof(Control))]
    private static void CollectFocusableDescendants(DependencyObject root, List<Control> targets)
    {
        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < childCount; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement { Visibility: Visibility.Collapsed })
            {
                continue;
            }

            if (child is Control control && IsControlNavigable(control))
            {
                targets.Add(control);
                continue;
            }

            CollectFocusableDescendants(child, targets);
        }
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    private static void CollectAllControlDescendants(DependencyObject root, List<Control> controls)
    {
        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < childCount; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is Control control)
            {
                controls.Add(control);
            }

            CollectAllControlDescendants(child, controls);
        }
    }
}
