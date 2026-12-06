using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Controls;

/// <summary>
/// View-layer display item pairing a localized gamepad button label and action label.
/// </summary>
/// <param name="ButtonText">Localized button badge text.</param>
/// <param name="ActionText">Localized action text.</param>
/// <param name="AccessibleText">Combined accessibility label.</param>
public sealed record GamepadHintDisplayItem(string ButtonText, string ActionText, string AccessibleText);

/// <summary>
/// Displays a non-interactive horizontal bar of contextual gamepad button hints.
/// </summary>
public sealed partial class GamepadHintsBar : UserControl
{
    /// <summary>
    /// Identifies the <see cref="Hints"/> dependency property.
    /// </summary>
    public static readonly DependencyProperty HintsProperty = DependencyProperty.Register(
        nameof(Hints),
        typeof(IEnumerable<GamepadHintItem>),
        typeof(GamepadHintsBar),
        new PropertyMetadata(null, OnHintsPropertyChanged));

    /// <summary>
    /// Identifies the <see cref="IsOsdHidden"/> dependency property.
    /// </summary>
    public static readonly DependencyProperty IsOsdHiddenProperty = DependencyProperty.Register(
        nameof(IsOsdHidden),
        typeof(bool),
        typeof(GamepadHintsBar),
        new PropertyMetadata(false, OnIsOsdHiddenPropertyChanged));

    private INotifyCollectionChanged? _subscribedCollection;

    /// <summary>
    /// Gets the localized display items rendered by the hints bar.
    /// </summary>
    public ObservableCollection<GamepadHintDisplayItem> DisplayItems { get; } = new();

    /// <summary>
    /// Gets or sets the sequence of contextual <see cref="GamepadHintItem"/> entries to render.
    /// </summary>
    public IEnumerable<GamepadHintItem>? Hints
    {
        get => (IEnumerable<GamepadHintItem>?)GetValue(HintsProperty);
        set => SetValue(HintsProperty, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the host OSD is currently hidden, fading out the bar cleanly.
    /// </summary>
    public bool IsOsdHidden
    {
        get => (bool)GetValue(IsOsdHiddenProperty);
        set => SetValue(IsOsdHiddenProperty, value);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="GamepadHintsBar"/> class.
    /// </summary>
    public GamepadHintsBar()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachCollection(Hints);
        RebuildDisplayItems();
        UpdateOsdOpacity();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DetachCollection();
    }

    private static void OnHintsPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var bar = (GamepadHintsBar)d;
        bar.AttachCollection(e.NewValue as IEnumerable<GamepadHintItem>);
        bar.RebuildDisplayItems();
    }

    private static void OnIsOsdHiddenPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((GamepadHintsBar)d).UpdateOsdOpacity();
    }

    private void AttachCollection(IEnumerable<GamepadHintItem>? source)
    {
        DetachCollection();
        if (source is INotifyCollectionChanged observable)
        {
            _subscribedCollection = observable;
            _subscribedCollection.CollectionChanged += OnSourceCollectionChanged;
        }
    }

    private void DetachCollection()
    {
        if (_subscribedCollection is not null)
        {
            _subscribedCollection.CollectionChanged -= OnSourceCollectionChanged;
            _subscribedCollection = null;
        }
    }

    private void OnSourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RebuildDisplayItems();
    }

    private void UpdateOsdOpacity()
    {
        if (RootBorder is not null)
        {
            RootBorder.Opacity = IsOsdHidden ? 0.0 : 1.0;
        }
    }

    private void RebuildDisplayItems()
    {
        DisplayItems.Clear();
        if (Hints is null)
        {
            return;
        }

        foreach (GamepadHintItem item in Hints)
        {
            string buttonText = FormatButton(item.Button);
            string actionText = FormatAction(item.Action);
            DisplayItems.Add(new GamepadHintDisplayItem(buttonText, actionText, $"{buttonText}: {actionText}"));
        }
    }

    private static string FormatButton(GamepadHintButton button) => button switch
    {
        GamepadHintButton.A => Strings.Resources.GamepadButtonA,
        GamepadHintButton.B => Strings.Resources.GamepadButtonB,
        GamepadHintButton.X => Strings.Resources.GamepadButtonX,
        GamepadHintButton.Y => Strings.Resources.GamepadButtonY,
        GamepadHintButton.Menu => Strings.Resources.GamepadButtonMenu,
        GamepadHintButton.LeftRightShoulder => Strings.Resources.GamepadButtonLeftRightShoulder,
        _ => string.Empty
    };

    private static string FormatAction(GamepadHintAction action) => action switch
    {
        GamepadHintAction.Select => Strings.Resources.GamepadHintSelect,
        GamepadHintAction.Play => Strings.Resources.GamepadHintPlay,
        GamepadHintAction.Pause => Strings.Resources.GamepadHintPause,
        GamepadHintAction.PlayPause => Strings.Resources.GamepadHintPlayPause,
        GamepadHintAction.Search => Strings.Resources.GamepadHintSearch,
        GamepadHintAction.Options => Strings.Resources.GamepadHintOptions,
        GamepadHintAction.Back => Strings.Resources.GamepadHintBack,
        GamepadHintAction.Skip => Strings.Resources.GamepadHintSkip,
        GamepadHintAction.Queue => Strings.Resources.GamepadHintQueue,
        GamepadHintAction.HideOsd => Strings.Resources.GamepadHintHideOsd,
        GamepadHintAction.Confirm => Strings.Resources.GamepadHintConfirm,
        GamepadHintAction.Cancel => Strings.Resources.GamepadHintCancel,
        _ => string.Empty
    };
}
