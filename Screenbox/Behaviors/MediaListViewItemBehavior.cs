using System.Windows.Input;
using CommunityToolkit.WinUI;
using Microsoft.Xaml.Interactivity;
using Screenbox.Controls;
using Screenbox.Helpers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;

namespace Screenbox.Behaviors;

internal sealed partial class MediaListViewItemBehavior : Behavior<Control>
{
    private const string NormalState = "Normal";
    private const string PointerOverState = "PointerOver";
    private const string PressedState = "Pressed";
    private const string UnfocusedState = "Unfocused";
    private const string KeyboardFocusedState = "KeyboardFocused";

    private SelectorItem? _selector;
    private ListViewBase? _listView;
    private ButtonBase? _playButton;
    private PointerEventHandler? _pressedHandler;
    private PointerEventHandler? _releasedHandler;
    private bool _isPointerOver;
    private long _selectionModePropertyToken;

    /// <summary>
    /// A tile draws its own focus ring and scales its art, so focus and hover mean different things on it. On anything
    /// else, such as a list row, focus still shows the hover look.
    /// </summary>
    private CommonGridViewItem? Tile => AssociatedObject as CommonGridViewItem;

    private bool IsPlayButtonFocused => _playButton is not null && ReferenceEquals(FocusManager.GetFocusedElement(), _playButton);

    protected override void OnAttached()
    {
        base.OnAttached();
        if (AssociatedObject.FindAscendant<SelectorItem>() is { } selector)
        {
            Initialize(selector);
        }
        else
        {
            AssociatedObject.Loaded += AssociatedObjectOnLoaded;
        }
    }

    protected override void OnDetaching()
    {
        base.OnDetaching();
        AssociatedObject.Loaded -= AssociatedObjectOnLoaded;
        if (_selector == null) return;
        SelectorItem selector = _selector;

        selector.FocusEngaged -= SelectorFocusEngaged;
        selector.GettingFocus -= SelectorOnGettingFocus;
        selector.LostFocus -= SelectorOnLostFocus;
        selector.PointerEntered -= SelectorOnPointerEntered;
        selector.PointerExited -= SelectorOnPointerExited;
        selector.PointerCanceled -= SelectorOnPointerExited;
        selector.DoubleTapped -= SelectorOnDoubleTapped;
        if (_pressedHandler is not null) selector.RemoveHandler(UIElement.PointerPressedEvent, _pressedHandler);
        if (_releasedHandler is not null)
        {
            selector.RemoveHandler(UIElement.PointerReleasedEvent, _releasedHandler);
            selector.RemoveHandler(UIElement.PointerCaptureLostEvent, _releasedHandler);
        }

        if (_listView == null || _selectionModePropertyToken == default) return;
        _listView.UnregisterPropertyChangedCallback(ListViewBase.SelectionModeProperty, _selectionModePropertyToken);
    }

    private void AssociatedObjectOnLoaded(object sender, RoutedEventArgs e)
    {
        AssociatedObject.Loaded -= AssociatedObjectOnLoaded;
        if (AssociatedObject.FindAscendant<SelectorItem>() is not { } selector) return;
        Initialize(selector);
    }

    [DynamicWindowsRuntimeCast(typeof(ListViewSelectionMode))]
    private void Initialize(SelectorItem selector)
    {
        // Listen to selector interaction events
        _selector = selector;

        selector.FocusEngaged += SelectorFocusEngaged;
        selector.GettingFocus += SelectorOnGettingFocus;
        selector.LostFocus += SelectorOnLostFocus;
        selector.PointerEntered += SelectorOnPointerEntered;
        selector.PointerExited += SelectorOnPointerExited;
        selector.PointerCanceled += SelectorOnPointerExited;
        selector.DoubleTapped += SelectorOnDoubleTapped;

        // The item marks pointer presses as handled itself, so a plain event subscription never sees them.
        if (Tile is not null)
        {
            _pressedHandler = SelectorOnPointerPressed;
            _releasedHandler = SelectorOnPointerReleased;
            selector.AddHandler(UIElement.PointerPressedEvent, _pressedHandler, true);
            selector.AddHandler(UIElement.PointerReleasedEvent, _releasedHandler, true);
            selector.AddHandler(UIElement.PointerCaptureLostEvent, _releasedHandler, true);
        }

        // Listen to selection mode change
        if (selector.FindAscendant<ListViewBase>() is not { } listView) return;
        _listView = listView;
        _selectionModePropertyToken =
            listView.RegisterPropertyChangedCallback(ListViewBase.SelectionModeProperty, OnSelectionModeChanged);
        UpdateSelectionModeVisualState((ListViewSelectionMode)listView.GetValue(ListViewBase.SelectionModeProperty));

        // Bind buttons command
        BindPlayButtonCommand(listView);
    }

    [DynamicWindowsRuntimeCast(typeof(ButtonBase))]
    [DynamicWindowsRuntimeCast(typeof(XamlUICommand))]
    private void BindPlayButtonCommand(ListViewBase listView)
    {
        if (AssociatedObject.FindDescendant("PlayButton") is ButtonBase button)
        {
            _playButton = button;
            if (button.Command != null) return;
            if (listView.Resources.TryGetValue("MediaListViewItemPlayCommand", out object value))
            {
                button.Command = value switch
                {
                    // We only use XamlUICommand as a medium to pass command logic
                    XamlUICommand command => command.Command,
                    ICommand command => command,
                    _ => button.Command
                };
            }

            // A list without its own play command plays on item click, so the button does the same as clicking the tile.
            button.Command ??= ListViewExtensions.GetCommand(listView);
        }
    }

    private void SelectorOnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        _playButton?.Command?.Execute(_playButton?.CommandParameter);
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    private void SelectorOnLostFocus(object sender, RoutedEventArgs e)
    {
        Control? control = FocusManager.GetFocusedElement() as Control;
        if (control?.FindAscendantOrSelf<SelectorItem>() == _selector) return;
        VisualStateManager.GoToState(AssociatedObject, UnfocusedState, false);
        GoToPointerState(_isPointerOver ? PointerOverState : NormalState);
    }

    private void SelectorOnGettingFocus(UIElement sender, GettingFocusEventArgs args)
    {
        if (Tile is null)
        {
            VisualStateManager.GoToState(AssociatedObject, PointerOverState, false);
            return;
        }

        // This also bubbles up when the tile's own play button is about to take focus. The button has its own focus
        // visual, and has to be visible to be used.
        bool isPlayButton = _playButton is not null && ReferenceEquals(args.NewFocusedElement, _playButton);
        bool isKeyboard = args.FocusState == FocusState.Keyboard
            || args.InputDevice is FocusInputDeviceKind.Keyboard or FocusInputDeviceKind.GameController;
        VisualStateManager.GoToState(AssociatedObject, isKeyboard && !isPlayButton ? KeyboardFocusedState : UnfocusedState, false);
        GoToPointerState(isPlayButton || _isPointerOver ? PointerOverState : NormalState);
    }

    private void SelectorOnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOver = false;

        // Hiding the play button while it has focus would leave a keyboard user on something they cannot see.
        if (Tile is not null && IsPlayButtonFocused) return;
        GoToPointerState(NormalState);
    }

    private void SelectorOnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isPointerOver = true;
        GoToPointerState(PointerOverState);
    }

    private void SelectorOnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        GoToPointerState(PressedState);
    }

    private void SelectorOnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        GoToPointerState(_isPointerOver || IsPlayButtonFocused ? PointerOverState : NormalState);
    }

    private void GoToPointerState(string state)
    {
        VisualStateManager.GoToState(AssociatedObject, state, false);
        Tile?.UpdateArtScale(state);
    }

    private void SelectorFocusEngaged(Control sender, FocusEngagedEventArgs args)
    {
        _playButton?.Focus(FocusState.Programmatic);
    }

    [DynamicWindowsRuntimeCast(typeof(ListViewSelectionMode))]
    private void OnSelectionModeChanged(DependencyObject sender, DependencyProperty dp)
    {
        ListViewSelectionMode selectionMode = (ListViewSelectionMode)sender.GetValue(dp);
        UpdateSelectionModeVisualState(selectionMode);
    }

    private void UpdateSelectionModeVisualState(ListViewSelectionMode selectionMode)
    {
        VisualStateManager.GoToState(AssociatedObject,
            selectionMode == ListViewSelectionMode.Multiple ? "MultiSelectEnabled" : "MultiSelectDisabled",
            MotionHelper.IsMotionAllowed);
    }
}
