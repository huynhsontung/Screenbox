using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using Screenbox.Core.Messages;
using Screenbox.Core.ViewModels;
using System.Windows.Input;
using Windows.UI;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class CommonGridViewItem : UserControl, IRecipient<TenFootModeChangedMessage>
{
    public static readonly DependencyProperty IsWideCardProperty = DependencyProperty.Register(
        nameof(IsWideCard), typeof(bool), typeof(CommonGridViewItem), new PropertyMetadata(false, OnCardLayoutPropertyChanged));

    public static readonly DependencyProperty ThumbnailHeightProperty = DependencyProperty.Register(
        nameof(ThumbnailHeight), typeof(double), typeof(CommonGridViewItem), new PropertyMetadata(double.NaN, OnCardLayoutPropertyChanged));

    public static readonly DependencyProperty PlayCommandProperty = DependencyProperty.Register(
        nameof(PlayCommand), typeof(ICommand), typeof(CommonGridViewItem), new PropertyMetadata(default(ICommand)));

    public static readonly DependencyProperty PlayCommandParameterProperty = DependencyProperty.Register(
        nameof(PlayCommandParameter), typeof(object), typeof(CommonGridViewItem), new PropertyMetadata(default(object)));

    public static readonly DependencyProperty HorizontalTextAlignmentProperty = DependencyProperty.Register(
        nameof(HorizontalTextAlignment), typeof(TextAlignment), typeof(CommonGridViewItem), new PropertyMetadata(TextAlignment.Left));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(CommonGridViewItem), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(
        nameof(Caption), typeof(string), typeof(CommonGridViewItem), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty PlaceholderIconSourceProperty = DependencyProperty.Register(
        nameof(PlaceholderIconSource), typeof(IconSource), typeof(CommonGridViewItem), new PropertyMetadata(default(IconSource)));

    public static readonly DependencyProperty ThumbnailSourceProperty = DependencyProperty.Register(
        nameof(ThumbnailSource), typeof(ImageSource), typeof(CommonGridViewItem), new PropertyMetadata(default(ImageSource)));

    public static readonly DependencyProperty CanPlayProperty = DependencyProperty.Register(
        nameof(CanPlay), typeof(bool), typeof(CommonGridViewItem), new PropertyMetadata(true));

    public static readonly DependencyProperty IsPlayingProperty = DependencyProperty.Register(
        nameof(IsPlaying), typeof(bool), typeof(CommonGridViewItem), new PropertyMetadata(default(bool)));

    public static readonly DependencyProperty ProgressValueProperty = DependencyProperty.Register(
        nameof(ProgressValue), typeof(double), typeof(CommonGridViewItem), new PropertyMetadata(0.0));

    public double ProgressValue
    {
        get => (double)GetValue(ProgressValueProperty);
        set => SetValue(ProgressValueProperty, value);
    }

    public Visibility HasProgress(double progressValue) =>
        progressValue > 0 ? Visibility.Visible : Visibility.Collapsed;

    public bool IsPlaying
    {
        get => (bool)GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public bool CanPlay
    {
        get => (bool)GetValue(CanPlayProperty);
        set => SetValue(CanPlayProperty, value);
    }

    public ImageSource? ThumbnailSource
    {
        [DynamicWindowsRuntimeCast(typeof(ImageSource))]
        get => (ImageSource?)GetValue(ThumbnailSourceProperty);
        set => SetValue(ThumbnailSourceProperty, value);
    }

    public IconSource? PlaceholderIconSource
    {
        [DynamicWindowsRuntimeCast(typeof(IconSource))]
        get => (IconSource?)GetValue(PlaceholderIconSourceProperty);
        set => SetValue(PlaceholderIconSourceProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Caption
    {
        get => (string)GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    public TextAlignment HorizontalTextAlignment
    {
        [DynamicWindowsRuntimeCast(typeof(TextAlignment))]
        get => (TextAlignment)GetValue(HorizontalTextAlignmentProperty);
        set => SetValue(HorizontalTextAlignmentProperty, value);
    }

    public ICommand? PlayCommand
    {
        get => (ICommand?)GetValue(PlayCommandProperty);
        set => SetValue(PlayCommandProperty, value);
    }

    public object? PlayCommandParameter
    {
        get => GetValue(PlayCommandParameterProperty);
        set => SetValue(PlayCommandParameterProperty, value);
    }

    public bool IsWideCard
    {
        get => (bool)GetValue(IsWideCardProperty);
        set => SetValue(IsWideCardProperty, value);
    }

    public double ThumbnailHeight
    {
        get => (double)GetValue(ThumbnailHeightProperty);
        set => SetValue(ThumbnailHeightProperty, value);
    }

    internal CommonViewModel Common { get; }

    private readonly AccessibilitySettings _accessibilitySettings = new();
    private SolidColorBrush? _transparentBrush;
    private bool _isHighlighted;
    private bool _isFocused;
    private SelectorItem? _selectorItem;

    public CommonGridViewItem()
    {
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        this.InitializeComponent();
        CornerRadius = new CornerRadius(4);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        UpdateCardLayout();
        UpdateFocusSurface();
    }

    public void Receive(TenFootModeChangedMessage message)
    {
        UpdateCardLayout();
        UpdateFocusSurface();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!WeakReferenceMessenger.Default.IsRegistered<TenFootModeChangedMessage>(this))
        {
            WeakReferenceMessenger.Default.Register(this);
        }

        ActualThemeChanged -= OnActualThemeChanged;
        ActualThemeChanged += OnActualThemeChanged;
        DetachFocusHandlers();
        GotFocus += OnItemGotFocus;
        LostFocus += OnItemLostFocus;

        _selectorItem = this.FindAscendant<SelectorItem>();
        if (_selectorItem is not null)
        {
            _selectorItem.GotFocus += OnItemGotFocus;
            _selectorItem.LostFocus += OnItemLostFocus;
        }

        _isFocused = FocusState != FocusState.Unfocused ||
                     (_selectorItem is not null && _selectorItem.FocusState != FocusState.Unfocused);
        UpdateCardLayout();
        UpdateFocusSurface();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        WeakReferenceMessenger.Default.UnregisterAll(this);
        ActualThemeChanged -= OnActualThemeChanged;
        DetachFocusHandlers();
        _isFocused = false;
        _isHighlighted = false;
        UpdateFocusSurface();
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        UpdateFocusSurface();
    }

    private void DetachFocusHandlers()
    {
        GotFocus -= OnItemGotFocus;
        LostFocus -= OnItemLostFocus;

        if (_selectorItem is not null)
        {
            _selectorItem.GotFocus -= OnItemGotFocus;
            _selectorItem.LostFocus -= OnItemLostFocus;
            _selectorItem = null;
        }
    }

    private void OnItemGotFocus(object sender, RoutedEventArgs e)
    {
        _isFocused = true;
        UpdateFocusSurface();
    }

    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private void OnItemLostFocus(object sender, RoutedEventArgs e)
    {
        object? focused = XamlRoot is not null
            ? FocusManager.GetFocusedElement(XamlRoot)
            : FocusManager.GetFocusedElement();
        bool stillFocused = FocusState != FocusState.Unfocused ||
                            (_selectorItem is not null && _selectorItem.FocusState != FocusState.Unfocused) ||
                            (focused is DependencyObject depObj &&
                             (depObj.FindAscendantOrSelf<CommonGridViewItem>() == this ||
                              (_selectorItem is not null && depObj.FindAscendantOrSelf<SelectorItem>() == _selectorItem)));
        _isFocused = stillFocused;
        UpdateFocusSurface();
    }

    private static void OnCardLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CommonGridViewItem item)
        {
            item.UpdateCardLayout();
        }
    }

    private void CommonStates_OnCurrentStateChanged(object sender, VisualStateChangedEventArgs e)
    {
        _isHighlighted = e.NewState?.Name == "PointerOver";
        UpdateFocusSurface();
    }

    private void UpdateCardLayout()
    {
        bool isTenFoot = Common.IsTenFootEnabled;
        if (IsWideCard)
        {
            RootGrid.Width = GetDoubleResource(isTenFoot ? "TenFootWideGridViewItemWidth" : "WideGridViewItemWidth", isTenFoot ? 272 : 232);
            if (double.IsNaN(ThumbnailHeight))
            {
                ThumbnailGrid.Height = GetDoubleResource(isTenFoot ? "TenFootWideGridViewItemThumbnailHeight" : "WideGridViewItemThumbnailHeight", isTenFoot ? 156 : 128);
            }
        }
        else
        {
            RootGrid.Width = GetDoubleResource(isTenFoot ? "TenFootCommonGridViewItemWidth" : "CommonGridViewItemWidth", isTenFoot ? 200 : 168);
            if (double.IsNaN(ThumbnailHeight))
            {
                ThumbnailGrid.Height = GetDoubleResource(isTenFoot ? "TenFootCommonGridViewItemThumbnailHeight" : "CommonGridViewItemThumbnailHeight", isTenFoot ? 192 : 160);
            }
        }
    }

    private void UpdateFocusSurface()
    {
        bool isActive = _isHighlighted || _isFocused;
        bool showFocusHighlight = Common.IsTenFootEnabled && isActive;
        TenFootFocusHighlight.Visibility = showFocusHighlight ? Visibility.Visible : Visibility.Collapsed;

        if (Common.IsTenFootEnabled)
        {
            string brushKey = isActive ? "TvCardSurfaceFocusBrush" : "TvCardSurfaceBrush";
            if (ResolveThemeBrush(Application.Current.Resources, brushKey, ActualTheme, _accessibilitySettings.HighContrast) is { } brush)
            {
                RootGrid.Background = brush;
            }
        }
        else
        {
            RootGrid.Background = _transparentBrush ??= new SolidColorBrush(Colors.Transparent);
        }
    }

    [DynamicWindowsRuntimeCast(typeof(ResourceDictionary))]
    [DynamicWindowsRuntimeCast(typeof(Brush))]
    private static Brush? ResolveThemeBrush(ResourceDictionary resources, string key, ElementTheme actualTheme, bool isHighContrast)
    {
        string themeKey = isHighContrast
            ? "HighContrast"
            : actualTheme == ElementTheme.Light
                ? "Light"
                : "Default";

        if (resources.ThemeDictionaries.TryGetValue(themeKey, out object? dictObj) &&
            dictObj is ResourceDictionary themeDict &&
            themeDict.TryGetValue(key, out object? themedBrushObj) &&
            themedBrushObj is Brush themedBrush)
        {
            return themedBrush;
        }

        if (!isHighContrast &&
            actualTheme != ElementTheme.Light &&
            resources.ThemeDictionaries.TryGetValue("Dark", out object? darkDictObj) &&
            darkDictObj is ResourceDictionary darkDict &&
            darkDict.TryGetValue(key, out object? darkBrushObj) &&
            darkBrushObj is Brush darkBrush)
        {
            return darkBrush;
        }

        foreach (ResourceDictionary merged in resources.MergedDictionaries)
        {
            if (ResolveThemeBrush(merged, key, actualTheme, isHighContrast) is { } mergedBrush)
            {
                return mergedBrush;
            }
        }

        return resources.TryGetValue(key, out object? fallbackObj) && fallbackObj is Brush fallbackBrush
            ? fallbackBrush
            : null;
    }

    private static double GetDoubleResource(string key, double fallback)
    {
        return Application.Current.Resources.TryGetValue(key, out object? value) && value is double number
            ? number
            : fallback;
    }
}
