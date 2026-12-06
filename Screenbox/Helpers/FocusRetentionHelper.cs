using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using Screenbox.Core.Messages;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace Screenbox.Helpers;

/// <summary>
/// Captures focus before a <see cref="ContentDialog"/> or <see cref="FlyoutBase"/> opens,
/// optionally focuses an initial target control on open, and restores focus to the triggering
/// control when closed (including when dialogs are launched from inside a <see cref="MenuFlyout"/>).
/// </summary>
public static class FocusRetentionHelper
{
    private sealed class FocusStateSnapshot
    {
        public WeakReference<Control>? Trigger { get; set; }
        public WeakReference<Control>? Fallback { get; set; }
        public int CapturedItemIndex { get; set; } = -1;
        public XamlRoot? XamlRoot { get; set; }
        public WeakReference<Popup>? TriggerPopup { get; set; }
        public FocusStateSnapshot? Parent { get; set; }
    }

    private sealed class FlyoutAttachmentState
    {
        public Control? InitialFocusElement { get; set; }
        public FocusStateSnapshot? Snapshot { get; set; }
    }

    private static readonly ConditionalWeakTable<FlyoutBase, FlyoutAttachmentState> _attachedFlyouts = new();
    private static readonly ConditionalWeakTable<Popup, FocusStateSnapshot> _popupTriggerSnapshots = new();

    [ThreadStatic]
    private static FocusStateSnapshot? _lastNonMenuSnapshot;

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(FocusRetentionHelper),
        new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject obj) => (bool)obj.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject obj, bool value) => obj.SetValue(IsEnabledProperty, value);

    [DynamicWindowsRuntimeCast(typeof(FlyoutBase))]
    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && d is FlyoutBase flyout)
        {
            Attach(flyout);
        }
    }

    /// <summary>
    /// Attaches focus retention to a <see cref="ContentDialog"/> using the current focused element (or non-popup trigger).
    /// </summary>
    public static void Attach(
        ContentDialog dialog,
        Control? initialFocusElement = null,
        UIElement? triggerOverride = null,
        Control? fallbackFocusElement = null)
    {
        FocusStateSnapshot snapshot = CaptureTrigger(
            GetXamlRoot(dialog, triggerOverride),
            triggerOverride,
            fallbackFocusElement);

        bool dialogCounted = false;

        void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
            sender.Opened -= OnOpened;
            if (!dialogCounted)
            {
                dialogCounted = true;
                WeakReferenceMessenger.Default.Send(new ModalDialogVisibilityChangedMessage(true));
            }

            RegisterOpenedPopups(snapshot);
            if (initialFocusElement is not null)
            {
                FocusInitialTarget(initialFocusElement, DispatcherQueue.GetForCurrentThread());
            }
        }

        void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
        {
            sender.Closed -= OnClosed;
            if (dialogCounted)
            {
                dialogCounted = false;
                WeakReferenceMessenger.Default.Send(new ModalDialogVisibilityChangedMessage(false));
            }

            ScheduleRestore(snapshot, DispatcherQueue.GetForCurrentThread());
        }

        dialog.Opened += OnOpened;
        dialog.Closed += OnClosed;
    }

    /// <summary>
    /// Attaches focus retention to a <see cref="FlyoutBase"/> (including reusable flyouts such as <see cref="MenuFlyout"/>).
    /// </summary>
    public static void Attach(FlyoutBase flyout, Control? initialFocusElement = null)
    {
        if (_attachedFlyouts.TryGetValue(flyout, out FlyoutAttachmentState? existing))
        {
            existing.InitialFocusElement = initialFocusElement;
            return;
        }

        var state = new FlyoutAttachmentState
        {
            InitialFocusElement = initialFocusElement
        };
        _attachedFlyouts.Add(flyout, state);

        flyout.Opening += (_, _) =>
        {
            state.Snapshot = CaptureTrigger(
                GetXamlRoot(flyout, flyout.Target),
                flyout.Target,
                fallbackFocusElement: null);
        };

        flyout.Opened += (_, _) =>
        {
            if (state.Snapshot is { } openedSnapshot)
            {
                RegisterOpenedPopups(openedSnapshot);
            }

            if (state.InitialFocusElement is not null)
            {
                FocusInitialTarget(state.InitialFocusElement, DispatcherQueue.GetForCurrentThread());
            }
        };

        flyout.Closed += (_, _) =>
        {
            if (state.Snapshot is { } snapshot)
            {
                ScheduleRestore(snapshot, DispatcherQueue.GetForCurrentThread());
            }
        };
    }

    /// <summary>
    /// Attaches focus retention and displays the <see cref="ContentDialog"/>.
    /// </summary>
    public static Task<ContentDialogResult> ShowWithFocusRetentionAsync(
        this ContentDialog dialog,
        Control? initialFocusElement = null,
        UIElement? triggerOverride = null,
        Control? fallbackFocusElement = null)
    {
        Attach(dialog, initialFocusElement, triggerOverride, fallbackFocusElement);
        return dialog.ShowAsync().AsTask();
    }

    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private static FocusStateSnapshot CaptureTrigger(
        XamlRoot? xamlRoot,
        UIElement? triggerOverride,
        Control? fallbackFocusElement)
    {
        object? rawFocused = GetFocusedElement(xamlRoot);

        // If a transient menu item/presenter opened a dialog or child flyout without a non-menu triggerOverride,
        // inherit the pre-menu snapshot (which may itself live inside a still-open parent popup).
        if (IsTransientMenuSource(triggerOverride, rawFocused) &&
            TryResolveActiveSnapshot(_lastNonMenuSnapshot, out FocusStateSnapshot? inherited))
        {
            return new FocusStateSnapshot
            {
                Trigger = inherited.Trigger,
                Fallback = fallbackFocusElement is not null
                    ? new WeakReference<Control>(fallbackFocusElement)
                    : inherited.Fallback,
                CapturedItemIndex = inherited.CapturedItemIndex,
                XamlRoot = xamlRoot ?? inherited.XamlRoot,
                TriggerPopup = inherited.TriggerPopup,
                Parent = inherited.Parent
            };
        }

        Control? trigger = ResolveTriggerControl(triggerOverride, rawFocused);
        if (trigger is not null && !IsTransientMenuElement(trigger))
        {
            int itemIndex = -1;
            Control? fallback = fallbackFocusElement ?? FindFallbackControl(trigger, out itemIndex);
            if (fallbackFocusElement is not null)
            {
                FindFallbackControl(trigger, out itemIndex);
            }

            Popup? triggerPopup = FindContainingOpenPopup(trigger, xamlRoot);
            FocusStateSnapshot? parentSnapshot = null;
            if (triggerPopup is not null)
            {
                _popupTriggerSnapshots.TryGetValue(triggerPopup, out parentSnapshot);
            }

            var snapshot = new FocusStateSnapshot
            {
                Trigger = new WeakReference<Control>(trigger),
                Fallback = fallback is not null ? new WeakReference<Control>(fallback) : null,
                CapturedItemIndex = itemIndex,
                XamlRoot = xamlRoot,
                TriggerPopup = triggerPopup is not null ? new WeakReference<Popup>(triggerPopup) : null,
                Parent = parentSnapshot
            };

            _lastNonMenuSnapshot = snapshot;
            return snapshot;
        }

        if (TryResolveActiveSnapshot(_lastNonMenuSnapshot, out FocusStateSnapshot? previous))
        {
            return new FocusStateSnapshot
            {
                Trigger = previous.Trigger,
                Fallback = fallbackFocusElement is not null
                    ? new WeakReference<Control>(fallbackFocusElement)
                    : previous.Fallback,
                CapturedItemIndex = previous.CapturedItemIndex,
                XamlRoot = xamlRoot ?? previous.XamlRoot,
                TriggerPopup = previous.TriggerPopup,
                Parent = previous.Parent
            };
        }

        Control? resolvedFallback = fallbackFocusElement ??
            (trigger is not null ? FindFallbackControl(trigger, out _) : null) ??
            ResolveCurrentPageFallback(xamlRoot);

        return new FocusStateSnapshot
        {
            Trigger = null,
            Fallback = resolvedFallback is not null ? new WeakReference<Control>(resolvedFallback) : null,
            CapturedItemIndex = -1,
            XamlRoot = xamlRoot
        };
    }

    private static void ScheduleRestore(FocusStateSnapshot snapshot, DispatcherQueue? dispatcherQueue)
    {
        DispatcherQueue? queue = dispatcherQueue ?? DispatcherQueue.GetForCurrentThread();
        if (queue is null)
        {
            RestoreFocus(snapshot);
            return;
        }

        queue.TryEnqueue(DispatcherQueuePriority.Low, () => RestoreFocus(snapshot));
    }

    private static void RestoreFocus(FocusStateSnapshot? snapshot)
    {
        while (snapshot is not null)
        {
            Popup? allowedPopup = null;
            if (snapshot.TriggerPopup is not null)
            {
                if (!snapshot.TriggerPopup.TryGetTarget(out allowedPopup) ||
                    !IsPopupOpen(allowedPopup, snapshot.XamlRoot))
                {
                    snapshot = snapshot.Parent;
                    continue;
                }
            }

            if (HasBlockingOverlayPopup(snapshot.XamlRoot, allowedPopup))
            {
                return;
            }

            if (TryFocusSnapshot(snapshot))
            {
                return;
            }

            snapshot = snapshot.Parent;
        }
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    [DynamicWindowsRuntimeCast(typeof(ListViewBase))]
    private static bool TryFocusSnapshot(FocusStateSnapshot snapshot)
    {
        if (snapshot.Trigger is not null &&
            snapshot.Trigger.TryGetTarget(out Control? trigger) &&
            IsFocusableAndLoaded(trigger))
        {
            if (trigger.Focus(FocusState.Programmatic))
            {
                return true;
            }
        }

        if (snapshot.Fallback is not null &&
            snapshot.Fallback.TryGetTarget(out Control? fallback) &&
            fallback.IsLoaded)
        {
            if (fallback is ListViewBase listView && listView.Items.Count > 0)
            {
                int targetIndex = snapshot.CapturedItemIndex >= 0
                    ? Math.Min(snapshot.CapturedItemIndex, listView.Items.Count - 1)
                    : 0;

                if (listView.ContainerFromIndex(targetIndex) is Control itemContainer &&
                    IsFocusableAndLoaded(itemContainer) &&
                    itemContainer.Focus(FocusState.Programmatic))
                {
                    return true;
                }
            }

            if (IsFocusableAndLoaded(fallback) && fallback.Focus(FocusState.Programmatic))
            {
                return true;
            }

            if (FocusManager.FindFirstFocusableElement(fallback) is Control firstFocusable)
            {
                return firstFocusable.Focus(FocusState.Programmatic);
            }
        }

        return false;
    }

    [DynamicWindowsRuntimeCast(typeof(TextBox))]
    private static void FocusInitialTarget(Control target, DispatcherQueue? dispatcherQueue)
    {
        void ApplyFocus()
        {
            if (!target.IsLoaded || !target.IsEnabled || target.Visibility != Visibility.Visible)
            {
                return;
            }

            target.Focus(FocusState.Programmatic);
            if (target is TextBox textBox)
            {
                textBox.SelectAll();
            }
        }

        DispatcherQueue? queue = dispatcherQueue ?? DispatcherQueue.GetForCurrentThread();
        if (queue is null)
        {
            ApplyFocus();
            return;
        }

        // Wait until any Space/Enter/GamepadA key press that opened the dialog has settled
        if (IsConfirmKeyDown())
        {
            queue.TryEnqueue(DispatcherQueuePriority.Low, ApplyFocus);
        }
        else
        {
            queue.TryEnqueue(ApplyFocus);
        }
    }

    private static bool IsConfirmKeyDown()
    {
        CoreWindow? coreWindow = Window.Current?.CoreWindow;
        if (coreWindow is null)
        {
            return false;
        }

        return coreWindow.GetKeyState(VirtualKey.GamepadA).HasFlag(CoreVirtualKeyStates.Down) ||
               coreWindow.GetKeyState(VirtualKey.Enter).HasFlag(CoreVirtualKeyStates.Down) ||
               coreWindow.GetKeyState(VirtualKey.Space).HasFlag(CoreVirtualKeyStates.Down);
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    [DynamicWindowsRuntimeCast(typeof(SelectorItem))]
    private static Control? ResolveTriggerControl(UIElement? triggerOverride, object? rawFocused)
    {
        Control? rawControl = ResolveControl(rawFocused);

        if (triggerOverride is not null)
        {
            if (rawControl is not null &&
                IsFocusableAndLoaded(rawControl) &&
                !IsTransientMenuElement(rawControl) &&
                IsRelatedElement(rawControl, triggerOverride))
            {
                return rawControl;
            }

            return ResolveFocusableControl(triggerOverride);
        }

        return ResolveFocusableControl(rawControl ?? rawFocused);
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private static Control? ResolveFocusableControl(object? element)
    {
        Control? control = ResolveControl(element);
        if (control is null)
        {
            return null;
        }

        if (IsFocusableAndLoaded(control))
        {
            return control;
        }

        SelectorItem? selector = control.FindAscendant<SelectorItem>();
        if (selector is not null && IsFocusableAndLoaded(selector))
        {
            return selector;
        }

        if (FocusManager.FindFirstFocusableElement(control) is Control firstFocusable &&
            IsFocusableAndLoaded(firstFocusable))
        {
            return firstFocusable;
        }

        return control;
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private static Control? ResolveControl(object? element) => element switch
    {
        Control control => control,
        DependencyObject depObj => depObj.FindAscendantOrSelf<Control>(),
        _ => null
    };

    [DynamicWindowsRuntimeCast(typeof(SelectorItem))]
    private static bool IsRelatedElement(DependencyObject focusedControl, UIElement triggerOverride)
    {
        if (IsDescendantOrSelf(focusedControl, triggerOverride))
        {
            return true;
        }

        return focusedControl is SelectorItem && IsDescendantOrSelf(triggerOverride, focusedControl);
    }

    private static bool IsDescendantOrSelf(DependencyObject element, DependencyObject ancestor)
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

    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private static bool IsTransientMenuSource(UIElement? triggerOverride, object? rawFocused)
    {
        if (triggerOverride is not null)
        {
            return IsTransientMenuElement(triggerOverride);
        }

        return rawFocused is DependencyObject depObj && IsTransientMenuElement(depObj);
    }

    [DynamicWindowsRuntimeCast(typeof(MenuFlyoutItemBase))]
    private static bool IsTransientMenuElement(DependencyObject element)
    {
        return element is MenuFlyoutItemBase ||
               element.FindAscendantOrSelf<MenuFlyoutPresenter>() is not null;
    }

    private static bool TryResolveActiveSnapshot(FocusStateSnapshot? snapshot, out FocusStateSnapshot active)
    {
        FocusStateSnapshot? current = snapshot;
        while (current is not null)
        {
            bool triggerAlive = current.Trigger is not null &&
                                current.Trigger.TryGetTarget(out Control? trigger) &&
                                trigger.IsLoaded;

            bool popupAlive = true;
            if (current.TriggerPopup is not null)
            {
                popupAlive = current.TriggerPopup.TryGetTarget(out Popup? popup) &&
                             IsPopupOpen(popup, current.XamlRoot);
            }

            if (triggerAlive && popupAlive)
            {
                active = current;
                return true;
            }

            current = current.Parent;
        }

        active = null!;
        return false;
    }

    [DynamicWindowsRuntimeCast(typeof(ToolTip))]
    private static void RegisterOpenedPopups(FocusStateSnapshot snapshot)
    {
        foreach (Popup popup in GetOpenPopups(snapshot.XamlRoot))
        {
            if (!popup.IsOpen || popup.Child is ToolTip)
            {
                continue;
            }

            if (snapshot.TriggerPopup is not null &&
                snapshot.TriggerPopup.TryGetTarget(out Popup? triggerPopup) &&
                ReferenceEquals(popup, triggerPopup))
            {
                continue;
            }

            _popupTriggerSnapshots.AddOrUpdate(popup, snapshot);
        }
    }

    [DynamicWindowsRuntimeCast(typeof(UIElement))]
    private static Popup? FindContainingOpenPopup(DependencyObject element, XamlRoot? xamlRoot)
    {
        XamlRoot? effectiveRoot = xamlRoot ?? (element as UIElement)?.XamlRoot;
        foreach (Popup popup in GetOpenPopups(effectiveRoot))
        {
            if (popup.IsOpen && popup.Child is not null && IsDescendantOrSelf(element, popup.Child))
            {
                return popup;
            }
        }

        return null;
    }

    private static bool IsPopupOpen(Popup popup, XamlRoot? xamlRoot)
    {
        if (!popup.IsOpen)
        {
            return false;
        }

        foreach (Popup openPopup in GetOpenPopups(xamlRoot ?? popup.XamlRoot))
        {
            if (ReferenceEquals(openPopup, popup) && openPopup.IsOpen)
            {
                return true;
            }
        }

        return false;
    }

    private static IReadOnlyList<Popup> GetOpenPopups(XamlRoot? xamlRoot)
    {
        if (xamlRoot is not null)
        {
            return VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot);
        }

        return Window.Current is not null
            ? VisualTreeHelper.GetOpenPopups(Window.Current)
            : Array.Empty<Popup>();
    }

    [DynamicWindowsRuntimeCast(typeof(ToolTip))]
    private static bool HasBlockingOverlayPopup(XamlRoot? xamlRoot, Popup? allowedTriggerPopup)
    {
        foreach (Popup popup in GetOpenPopups(xamlRoot))
        {
            if (!popup.IsOpen || popup.Child is ToolTip)
            {
                continue;
            }

            if (allowedTriggerPopup is not null && ReferenceEquals(popup, allowedTriggerPopup))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static Control? FindFallbackControl(Control trigger, out int itemIndex)
    {
        itemIndex = -1;
        SelectorItem? selectorItem = trigger.FindAscendantOrSelf<SelectorItem>();
        ListViewBase? listView = selectorItem?.FindAscendant<ListViewBase>() ?? trigger.FindAscendant<ListViewBase>();
        if (listView is not null)
        {
            if (selectorItem is not null)
            {
                itemIndex = listView.IndexFromContainer(selectorItem);
            }

            return listView;
        }

        return trigger.FindAscendant<Page>();
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    private static Control? ResolveCurrentPageFallback(XamlRoot? xamlRoot)
    {
        UIElement? rootElement = xamlRoot?.Content ?? Window.Current?.Content;
        return rootElement as Control ?? rootElement?.FindDescendant<Page>();
    }

    private static bool IsFocusableAndLoaded(Control control)
    {
        return control.IsLoaded &&
               control.IsEnabled &&
               control.Visibility == Visibility.Visible &&
               control.IsTabStop;
    }

    private static XamlRoot? GetXamlRoot(ContentDialog dialog, UIElement? triggerOverride)
    {
        return dialog.XamlRoot ?? triggerOverride?.XamlRoot ?? Window.Current?.Content?.XamlRoot;
    }

    private static XamlRoot? GetXamlRoot(FlyoutBase flyout, UIElement? target)
    {
        return flyout.XamlRoot ?? target?.XamlRoot ?? Window.Current?.Content?.XamlRoot;
    }

    private static object? GetFocusedElement(XamlRoot? xamlRoot)
    {
        return xamlRoot is not null
            ? FocusManager.GetFocusedElement(xamlRoot)
            : FocusManager.GetFocusedElement();
    }
}
