using System;
using System.ComponentModel;
using System.Globalization;
using System.Threading;
using CommunityToolkit.Diagnostics;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using Screenbox.Controls;
using Screenbox.Converters;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Screenbox.Services;
using Screenbox.UI.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Navigation;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=402352&clcid=0x409

namespace Screenbox.Pages;

/// <summary>
/// An empty page that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class PlayerPage : Page, IRecipient<TenFootModeChangedMessage>
{
    internal PlayerPageViewModel ViewModel => (PlayerPageViewModel)DataContext;

    internal CommonViewModel Common { get; }

    internal GamepadHintsViewModel HintsViewModel { get; }

    private static readonly bool _isArabicLanguage = CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "ar";

    private readonly DispatcherQueueTimer _delayFlyoutOpenTimer;
    private readonly AccessibilitySettings _accessibilitySettings = new();
    private readonly IPlayerFocusService _playerFocusService;
    private SolidColorBrush? _transparentBrush;
    private CancellationTokenSource? _animationCancellationTokenSource;
    private bool _startup;

    public PlayerPage()
    {
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        HintsViewModel = Ioc.Default.GetRequiredService<GamepadHintsViewModel>();
        _playerFocusService = Ioc.Default.GetRequiredService<IPlayerFocusService>();
        this.InitializeComponent();
        PlayerFocusService.SetIsHiddenFocusTarget(HiddenButton, true);
        DataContext = Ioc.Default.GetRequiredService<PlayerPageViewModel>();
        _delayFlyoutOpenTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();

        QuickOptionsDrawer.Initialize(
            PlayerControls.TrackPickerViewModel,
            PlayerControls.SeekBarViewModel,
            PlayerControls.ViewModel);
        PlayerControls.QuickOptionsRequested += PlayerControls_OnQuickOptionsRequested;
        QuickOptionsDrawer.CloseRequested += QuickOptionsDrawer_OnCloseRequested;
        Unloaded += OnUnloaded;

        RegisterSeekBarPointerHandlers();
        UpdatePreviewType();

        ViewModel.PropertyChanged += ViewModelOnPropertyChanged;
        AlbumArtImage.RegisterPropertyChangedCallback(ImageBrush.ImageSourceProperty, AlbumArtImageOnSourceChanged);
        LayoutRoot.ActualThemeChanged += OnActualThemeChanged;
        WeakReferenceMessenger.Default.Register(this);
    }

    public void Receive(TenFootModeChangedMessage message)
    {
        UpdateBackgroundAcrylicOpacity(ActualTheme);
        UpdateMiniPlayerMargin();
        UpdateTenFootSurfaces();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        UpdateBackgroundAcrylicOpacity(ActualTheme);
        UpdateTenFootSurfaces();

        // DO NOT SET CONTENT VISUAL STATE HERE
        // It will cause element theme to not propagate correctly
        // VisualStateManager.GoToState(this, "Video", false);

        if (e.Parameter is true)
        {
            LayoutRoot.Transitions.Clear();
            ViewModel.PlayerVisibility = PlayerVisibilityState.Visible;
            ViewModel.OnFileLaunched();
            _startup = true;
        }
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        if (ViewModel.PlayerVisibility != PlayerVisibilityState.Visible)
        {
            base.OnKeyDown(e);
            return;
        }

        if (ViewModel.IsQuickOptionsOpen)
        {
            if (!HasOpenModalPopup())
            {
                switch (e.Key)
                {
                    case VirtualKey.GamepadB:
                    case VirtualKey.Escape:
                    case VirtualKey.GamepadMenu:
                        CloseQuickOptions();
                        e.Handled = true;
                        return;
                    case VirtualKey.GamepadX:
                    case VirtualKey.GamepadY:
                    case VirtualKey.GamepadView:
                    case VirtualKey.GamepadRightThumbstickLeft:
                    case VirtualKey.GamepadRightThumbstickRight:
                    case VirtualKey.GamepadRightThumbstickUp:
                    case VirtualKey.GamepadRightThumbstickDown:
                        e.Handled = true;
                        return;
                }

                if (e.OriginalKey is VirtualKey.GamepadX
                    or VirtualKey.GamepadY
                    or VirtualKey.GamepadView
                    or VirtualKey.GamepadRightThumbstickLeft
                    or VirtualKey.GamepadRightThumbstickRight
                    or VirtualKey.GamepadRightThumbstickUp
                    or VirtualKey.GamepadRightThumbstickDown)
                {
                    e.Handled = true;
                    return;
                }

                if (XboxHelper.IsGamepadPageNavigationDirection(e.OriginalKey))
                {
                    FocusNavigationDirection direction = XboxHelper.GetPageNavigationDirection(e.OriginalKey);
                    if (direction == FocusNavigationDirection.Left)
                    {
                        QuickOptionsDrawer.SelectPreviousSection();
                    }
                    else if (direction == FocusNavigationDirection.Right)
                    {
                        QuickOptionsDrawer.SelectNextSection();
                    }

                    e.Handled = true;
                    return;
                }
            }

            base.OnKeyDown(e);
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.GamepadY when ViewModel.ViewMode != WindowViewMode.Compact:
                ViewModel.ControlsHidden = false;
                PlayQueueFlyout.ShowAt(PlayQueueButton,
                    new FlyoutShowOptions { Placement = GlobalizationHelper.MirrorWhenRightToLeft(FlyoutPlacementMode.BottomEdgeAlignedLeft) });
                e.Handled = true;
                break;
            case VirtualKey.GamepadMenu:
                ViewModel.ControlsHidden = false;
                if (Common.IsTenFootEnabled)
                {
                    OpenQuickOptions();
                }
                else
                {
                    VideoView.ContextFlyout.ShowAt(PlayerControls,
                        new FlyoutShowOptions { Placement = GlobalizationHelper.MirrorWhenRightToLeft(FlyoutPlacementMode.TopEdgeAlignedRight) });
                }

                e.Handled = true;
                break;
            case VirtualKey.GamepadB:
                if (ViewModel.ViewMode != WindowViewMode.Default)
                {
                    ViewModel.GoBack();
                    e.Handled = true;
                }
                else if (!ViewModel.ControlsHidden)
                {
                    if (!ViewModel.AudioOnly && ViewModel.TryHideControls(skipFocusCheck: true, userInitiated: true))
                    {
                        e.Handled = true;
                    }
                    else if (ViewModel.AudioOnly)
                    {
                        ViewModel.GoBack();
                        e.Handled = true;
                    }
                    else
                    {
                        base.OnKeyDown(e);
                    }
                }
                else
                {
                    ViewModel.GoBack();
                    e.Handled = true;
                }

                break;
            default:
                base.OnKeyDown(e);
                return;
        }
    }

    private void AlbumArtImageOnSourceChanged(DependencyObject sender, DependencyProperty dp)
    {
        PlayBackgroundArtChangeCrossFadeAnimation();
    }

    private void OnLoading(FrameworkElement sender, object args)
    {
        if (ViewModel.PlayerVisibility == PlayerVisibilityState.Hidden)
            VisualStateManager.GoToState(this, "Hidden", false);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!WeakReferenceMessenger.Default.IsRegistered<TenFootModeChangedMessage>(this))
        {
            WeakReferenceMessenger.Default.Register(this);
        }

        UpdateBackgroundAcrylicOpacity(ActualTheme);
        UpdateMiniPlayerMargin();
        UpdateTenFootSurfaces();
        _playerFocusService.InputPaneVisibilityChanged -= PlayerFocusService_OnInputPaneVisibilityChanged;
        _playerFocusService.InputPaneVisibilityChanged += PlayerFocusService_OnInputPaneVisibilityChanged;

        if (LayoutRoot.Transitions.Count == 0)
        {
            PaneThemeTransition transition = new()
            {
                Edge = EdgeTransitionLocation.Bottom
            };

            LayoutRoot.Transitions.Add(transition);
        }

        if (ViewModel.PlayerVisibility == PlayerVisibilityState.Visible)
        {
            PlayerTitleBar.RefreshDragRegion();
            // Focus can fail if player is file activated
            // Controls are disabled by default until playback is ready
            PlayerControls.FocusFirstButton();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _playerFocusService.InputPaneVisibilityChanged -= PlayerFocusService_OnInputPaneVisibilityChanged;
        WeakReferenceMessenger.Default.UnregisterAll(this);
    }

    private void PlayerFocusService_OnInputPaneVisibilityChanged(object? sender, bool isOpen)
    {
        if (isOpen || ViewModel.PlayerVisibility != PlayerVisibilityState.Visible)
        {
            return;
        }

        DispatcherQueue.GetForCurrentThread().TryEnqueue(DispatcherQueuePriority.Low, RestoreFocusAfterInputPane);
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    private void RestoreFocusAfterInputPane()
    {
        if (ViewModel.PlayerVisibility != PlayerVisibilityState.Visible ||
            FocusManager.GetFocusedElement() is Control { IsLoaded: true, Visibility: Visibility.Visible } ||
            HasOpenModalPopup())
        {
            return;
        }

        if (ViewModel.IsQuickOptionsOpen)
        {
            QuickOptionsDrawer.FocusFirstElement();
        }
        else if (!ViewModel.ControlsHidden)
        {
            PlayerControls.FocusFirstButton();
        }
        else
        {
            HiddenButton.Focus(FocusState.Programmatic);
        }
    }

    private void BackgroundElementOnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double overshoot = 200;   // extra space for animation
        double edgeLength = Math.Ceiling(Math.Max(e.NewSize.Width, e.NewSize.Height) + overshoot);
        if (!double.IsNaN(BackgroundArt.Width) && Math.Abs(BackgroundArt.Width - edgeLength) < 1.0)
        {
            return;
        }

        BackgroundArt.Width = edgeLength;
        BackgroundArt.Height = edgeLength;
    }

    private void RegisterSeekBarPointerHandlers()
    {
        SeekBar? seekBar = PlayerControls.FindDescendant<SeekBar>();
        Guard.IsNotNull(seekBar, nameof(seekBar));
        seekBar.AddHandler(PointerPressedEvent, (PointerEventHandler)SeekBarPointerPressedOrEnteredEventHandler, true);
        seekBar.AddHandler(PointerReleasedEvent, (PointerEventHandler)SeekBarPointerReleasedEventHandler, true);
        seekBar.AddHandler(PointerCanceledEvent, (PointerEventHandler)SeekBarPointerReleasedEventHandler, true);
        seekBar.AddHandler(PointerEnteredEvent, (PointerEventHandler)SeekBarPointerPressedOrEnteredEventHandler, false);
        seekBar.AddHandler(PointerExitedEvent, (PointerEventHandler)SeekBarPointerExitedEventHandler, false);
    }

    private void SeekBarPointerPressedOrEnteredEventHandler(object s, PointerRoutedEventArgs e)
    {
        ViewModel.SeekBarPointerInteracting = true;
    }

    private void SeekBarPointerReleasedEventHandler(object s, PointerRoutedEventArgs e)
    {
        ViewModel.SeekBarPointerInteracting = false;
        if (ViewModel.PlayerVisibility == PlayerVisibilityState.Visible)
            PlayerControls.FocusFirstButton();
    }

    private void SeekBarPointerExitedEventHandler(object s, PointerRoutedEventArgs e)
    {
        ViewModel.SeekBarPointerInteracting = false;
    }

    private void OnLayoutVisualStateChanged(object _, VisualStateChangedEventArgs args)
    {
        bool expanding = args.OldState?.Name == nameof(MiniPlayer) || (args.OldState?.Name == nameof(Hidden) &&
            (args.NewState == null || args.NewState.Name == nameof(Normal)));

        bool collapsing = args.OldState?.Name == nameof(Normal) && args.NewState?.Name == nameof(MiniPlayer);

        if (expanding || collapsing) PlayerControls.FocusFirstButton();
        UpdateRootTheme();
        UpdateTenFootSurfaces();
    }

    private void ViewModelOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PlayerPageViewModel.ControlsHidden):
                VisualStateManager.GoToState(this, ViewModel.ControlsHidden ? "ControlsHidden" : "ControlsVisible", true);
                if (!ViewModel.ControlsHidden)
                {
                    PlayerControls.FocusFirstButton();
                }

                break;
            case nameof(PlayerPageViewModel.ViewMode):
                switch (ViewModel.ViewMode)
                {
                    case WindowViewMode.Default:
                        VisualStateManager.GoToState(this, "Normal", true);
                        break;
                    case WindowViewMode.Compact:
                        ViewModel.PlayerVisibility = PlayerVisibilityState.Visible;
                        VisualStateManager.GoToState(this, "CompactOverlay", true);
                        break;
                    case WindowViewMode.FullScreen:
                        ViewModel.PlayerVisibility = PlayerVisibilityState.Visible;
                        VisualStateManager.GoToState(this, "Fullscreen", true);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }

                UpdateContentState();
                break;
            case nameof(PlayerPageViewModel.AudioOnly):
                UpdateContentState();
                UpdateRootTheme();
                UpdatePreviewType();
                break;
            case nameof(PlayerPageViewModel.PlayerVisibility):
                switch (ViewModel.PlayerVisibility)
                {
                    case PlayerVisibilityState.Visible:
                        VisualStateManager.GoToState(this, "NoPreview", true);
                        VisualStateManager.GoToState(this, "Normal", true);
                        PlayerTitleBar.RefreshDragRegion();
                        break;
                    case PlayerVisibilityState.Minimal:
                        VisualStateManager.GoToState(this, "MiniPlayer", true);
                        break;
                    case PlayerVisibilityState.Hidden:
                        VisualStateManager.GoToState(this, "Hidden", true);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }

                UpdateContentState();
                UpdateRootTheme();
                UpdatePreviewType();
                UpdateMiniPlayerMargin();
                break;
            case nameof(PlayerPageViewModel.NavigationViewDisplayMode) when ViewModel.ViewMode == WindowViewMode.Default:
                UpdateMiniPlayerMargin();
                break;
            case nameof(PlayerPageViewModel.IsPlaying):
                if (ViewModel.IsPlaying)
                {
                    if (_startup)
                    {
                        // Only when the app is file activated
                        // Wait till playback starts then focus the player controls
                        _startup = false;
                        PlayerControls.FocusFirstButton();
                    }

                    BackgroundArtAnimation.Resume();
                }
                else
                {
                    BackgroundArtAnimation.Pause();
                }

                break;
            case nameof(PlayerPageViewModel.ShowVisualizer):
                if (ViewModel.ShowVisualizer)
                {
                    // Load the visualizer if not already
                    FindName(nameof(LivelyWallpaperPlayer));
                }

                UpdateContentState();
                break;
            case nameof(PlayerPageViewModel.ShouldClosePlayQueueFlyout) when ViewModel.ShouldClosePlayQueueFlyout:
                if (PlayQueueFlyout.IsOpen)
                {
                    PlayQueueFlyout.Hide();
                }

                ViewModel.ShouldClosePlayQueueFlyout = false;
                break;
        }
    }

    private async void PlayBackgroundArtChangeCrossFadeAnimation()
    {
        // AnimationSet does not throw exception on cancellation
        _animationCancellationTokenSource?.Cancel();
        if (BackgroundElement.Visibility == Visibility.Collapsed ||
        BackgroundArt.Visibility == Visibility.Collapsed)
        {
            BackgroundImage.Source = AlbumArtImage.ImageSource;
            return;
        }

        using CancellationTokenSource cts = _animationCancellationTokenSource = new CancellationTokenSource();
        if (ViewModel.Media == null)
        {
            await BackgroundArtFadeOutAnimation.StartAsync(cts.Token);
            BackgroundImage.Source = null;
        }
        else if (BackgroundImage.Source == null)
        {
            BackgroundImageNext.Visibility = Visibility.Collapsed;
            BackgroundImage.GetVisual().Opacity = 0;
            BackgroundImage.Source = AlbumArtImage.ImageSource;
            await BackgroundArtFadeInAnimation.StartAsync(cts.Token);
        }
        else
        {
            BackgroundImageNext.Visibility = Visibility.Visible;
            await BackgroundArtFadeOutAnimation.StartAsync(cts.Token);
            BackgroundImage.Source = AlbumArtImage.ImageSource;
            await BackgroundArtFadeInAnimation.StartAsync(cts.Token);
            BackgroundImageNext.Visibility = Visibility.Collapsed;
        }

        if (cts == _animationCancellationTokenSource)
            _animationCancellationTokenSource = null;
    }

    private void UpdateContentState()
    {
        var contentVisualStateName = ViewModel.AudioOnly
            ? (ViewModel is { ShowVisualizer: true, PlayerVisibility: PlayerVisibilityState.Visible, ViewMode: not WindowViewMode.Compact }
                ? "AudioWithVisualizer"
                : "AudioOnly")
            : "Video";
        VisualStateManager.GoToState(this, contentVisualStateName, true);

        // Update lively options button visibility
        // TODO: Use XAML visual state to encode this logic
        LivelyOptionsButton.Visibility = !DeviceInfoHelper.IsXbox &&
                                         ViewModel.PlayerVisibility == PlayerVisibilityState.Visible &&
                                         ViewModel.ViewMode != WindowViewMode.Compact &&
                                         ViewModel.AudioOnly
            ? Visibility.Visible
            : Visibility.Collapsed;

        UpdateTenFootSurfaces();
    }

    private void UpdatePreviewType()
    {
        if (ViewModel.PlayerVisibility == PlayerVisibilityState.Visible || ViewModel.ViewMode == WindowViewMode.Compact)
        {
            VisualStateManager.GoToState(this, "NoPreview", true);
        }
        else
        {
            VisualStateManager.GoToState(this, ViewModel.AudioOnly ? "AudioPreview" : "VideoPreview", true);
        }
    }

    private void UpdateMiniPlayerMargin()
    {
        if (ViewModel.PlayerVisibility == PlayerVisibilityState.Visible || ViewModel.ViewMode == WindowViewMode.Compact)
        {
            VisualStateManager.GoToState(this, "NoMargin", false);
        }
        else if (Common.IsTenFootEnabled)
        {
            VisualStateManager.GoToState(
                this,
                ViewModel.PlayerVisibility == PlayerVisibilityState.Hidden ? "HiddenTenFootMargin" : "TenFootNormalMargin",
                false);
        }
        else
        {
            switch (ViewModel.NavigationViewDisplayMode)
            {
                case NavigationViewDisplayMode.Minimal when ViewModel.PlayerVisibility == PlayerVisibilityState.Hidden:
                    VisualStateManager.GoToState(this, "HiddenMinimalMargin", false);
                    break;
                case NavigationViewDisplayMode.Minimal:
                    VisualStateManager.GoToState(this, "MinimalMargin", false);
                    break;
                case NavigationViewDisplayMode.Compact when ViewModel.PlayerVisibility == PlayerVisibilityState.Hidden:
                case NavigationViewDisplayMode.Expanded when ViewModel.PlayerVisibility == PlayerVisibilityState.Hidden:
                    VisualStateManager.GoToState(this, "HiddenNormalMargin", false);
                    break;
                case NavigationViewDisplayMode.Compact:
                case NavigationViewDisplayMode.Expanded:
                    VisualStateManager.GoToState(this, "NormalMargin", false);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
    }

    private void UpdateRootTheme()
    {
        LayoutRoot.RequestedTheme = !ViewModel.AudioOnly && ViewModel.PlayerVisibility == PlayerVisibilityState.Visible
            ? ElementTheme.Dark
            : ElementTheme.Default;
        UpdateTenFootSurfaces();
    }

    private void PlayQueueFlyout_OnOpening(object sender, object e)
    {
        // Delay load PlayQueueControl until flyout is opening
        // Save loading time when launching from file
        FindName(nameof(PlayQueue));
    }

    private async void PlayQueueFlyout_OnOpened(object sender, object e)
    {
        if (PlayQueue == null) return;
        await PlayQueue.SmoothScrollActiveItemIntoViewAsync();
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        UpdateBackgroundAcrylicOpacity(ActualTheme);
        UpdateTenFootSurfaces();
    }

    private void UpdateBackgroundAcrylicOpacity(ElementTheme theme)
    {
        // Set in code due to XAML compiler not setting it in Release
        BackgroundAcrylicBrush.TintLuminosityOpacity = theme == ElementTheme.Light ? 0.5 : 0.4;
        BackgroundAcrylicBrush.AlwaysUseFallback = Common.IsTenFootEnabled;
        if (Common.IsTenFootEnabled)
        {
            BackgroundAcrylicBrush.FallbackColor = Application.Current.Resources.TryGetValue("TvPlayerBackgroundFallbackColor", out object? tvColor) && tvColor is Windows.UI.Color color
                ? color
                : theme == ElementTheme.Light
                    ? Windows.UI.Color.FromArgb(0xFF, 0xE2, 0xE2, 0xE8)
                    : Windows.UI.Color.FromArgb(0xFF, 0x18, 0x18, 0x1B);
        }
        else if (Resources.TryGetValue("BackgroundAcrylicTintFallbackColor", out object? fallbackObj) && fallbackObj is Windows.UI.Color defaultColor)
        {
            BackgroundAcrylicBrush.FallbackColor = defaultColor;
        }
    }

    private void UpdateTenFootSurfaces()
    {
        PlayerControls.Padding = ViewModel.PlayerVisibility != PlayerVisibilityState.Visible
            ? new Thickness(0)
            : ViewModel.ViewMode switch
            {
                WindowViewMode.Compact => new Thickness(0, 4, 0, 0),
                _ when Common.IsTenFootEnabled => new Thickness(32, 16, 32, 12),
                WindowViewMode.FullScreen => new Thickness(20),
                _ => new Thickness(6, 20, 6, 12)
            };

        bool isHighContrast = _accessibilitySettings.HighContrast;
        ElementTheme effectiveTheme = LayoutRoot.ActualTheme;

        if (ViewModel.PlayerVisibility != PlayerVisibilityState.Visible)
        {
            string backgroundKey = Common.IsTenFootEnabled
                ? "TvCardSurfaceBrush"
                : "AcrylicInAppFillColorDefaultBrush";
            if (ResolveThemeBrush(Application.Current.Resources, backgroundKey, effectiveTheme, isHighContrast) is { } backgroundBrush)
            {
                LayoutRoot.Background = backgroundBrush;
            }

            if (Common.IsTenFootEnabled)
            {
                if (ResolveThemeBrush(Application.Current.Resources, "TvCardBorderBrush", effectiveTheme, isHighContrast) is { } tvBorderBrush)
                {
                    LayoutRoot.BorderBrush = tvBorderBrush;
                }
            }
            else
            {
                string borderKey = ViewModel.PlayerVisibility == PlayerVisibilityState.Minimal
                    ? "MiniPlayerRevealBorderBrush"
                    : "ControlElevationBorderBrush";
                Brush? desktopBorderBrush = ResolveThemeBrush(Resources, borderKey, effectiveTheme, isHighContrast) ??
                                            ResolveThemeBrush(Application.Current.Resources, borderKey, effectiveTheme, isHighContrast);
                if (desktopBorderBrush is not null)
                {
                    LayoutRoot.BorderBrush = desktopBorderBrush;
                }
            }
        }
        else
        {
            LayoutRoot.ClearValue(Panel.BackgroundProperty);
            LayoutRoot.ClearValue(Grid.BorderBrushProperty);
        }

        bool isAudioOnlyWithoutVisualizer = ViewModel.AudioOnly &&
                                            (!ViewModel.ShowVisualizer ||
                                             ViewModel.PlayerVisibility != PlayerVisibilityState.Visible ||
                                             ViewModel.ViewMode == WindowViewMode.Compact);
        if (isAudioOnlyWithoutVisualizer)
        {
            PlayerTitleBar.Background = _transparentBrush ??= new SolidColorBrush(Colors.Transparent);
        }
        else if (Common.IsTenFootEnabled)
        {
            if (ResolveThemeBrush(Application.Current.Resources, "TvTopScrimBrush", effectiveTheme, isHighContrast) is { } topScrimBrush)
            {
                PlayerTitleBar.Background = topScrimBrush;
            }
        }
        else if (ResolveThemeBrush(Resources, "PlayerTitleBarBackgroundBrush", effectiveTheme, isHighContrast) is { } titleBarBrush)
        {
            PlayerTitleBar.Background = titleBarBrush;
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

    private void PlayQueueButton_OnDragEnter(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        _delayFlyoutOpenTimer.Debounce(() => PlayQueueFlyout.ShowAt(PlayQueueButton), TimeSpan.FromMilliseconds(500));
    }

    private void PlayQueueButton_OnDragLeave(object sender, DragEventArgs e)
    {
        _delayFlyoutOpenTimer.Stop();
    }

    private void PlayerControlsBackground_OnTapped(object sender, TappedRoutedEventArgs e)
    {
        PlayerControls.FocusFirstButton(FocusState.Pointer);
        e.Handled = true;
    }

    private async void VideoView_OnManipulationCompleted(object sender, ManipulationCompletedRoutedEventArgs e)
    {
        // Reset focus after manipulation
        // Must be queued in Dispatcher or risk losing focus right after
        await Dispatcher.RunAsync(CoreDispatcherPriority.Low,
            () => PlayerControls.FocusFirstButton(FocusState.Programmatic));
    }

    private void ControlsVisibilityStates_OnCurrentStateChanged(object sender, VisualStateChangedEventArgs e)
    {
        if (e.NewState.Name == nameof(ControlsHidden))
        {
            // Handle Space key when the controls are not visible.
            // Also hide tooltip if there is any.
            HiddenButton.Focus(FocusState.Programmatic);
        }
    }

    private void VideoView_OnClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.OnPlayerClick())
        {
            PlayerControls.FocusFirstButton();
        }
    }

    private void VideoView_OnContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (!Common.IsTenFootEnabled || ViewModel.PlayerVisibility != PlayerVisibilityState.Visible)
        {
            return;
        }

        OpenQuickOptions();
        args.Handled = true;
    }

    private void PlayerControls_OnQuickOptionsRequested(object? sender, EventArgs e)
    {
        OpenQuickOptions();
    }

    private void QuickOptionsDrawer_OnCloseRequested(object? sender, EventArgs e)
    {
        if (ViewModel.PlayerVisibility == PlayerVisibilityState.Visible)
        {
            PlayerControls.FocusMoreButton();
        }
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    private void OpenQuickOptions(QuickOptionsSection? section = null)
    {
        if (ViewModel.PlayerVisibility != PlayerVisibilityState.Visible)
        {
            return;
        }

        ViewModel.ControlsHidden = false;
        Control? trigger = (FocusManager.GetFocusedElement() as Control) ?? PlayerControls;
        QuickOptionsDrawer.Open(trigger, section);
    }

    private void CloseQuickOptions()
    {
        QuickOptionsDrawer.Close(restoreFocus: true);
    }

    private bool HasOpenModalPopup()
    {
        return _playerFocusService.HasBlockingPopupOrEngagedSlider;
    }

    private bool IsNotQuickOptionsOpen(bool isQuickOptionsOpen)
    {
        return !isQuickOptionsOpen;
    }

    [DynamicWindowsRuntimeCast(typeof(DependencyObject))]
    private void LayoutRoot_OnGettingFocus(UIElement sender, GettingFocusEventArgs args)
    {
        if (!ViewModel.IsQuickOptionsOpen || HasOpenModalPopup())
        {
            return;
        }

        if (args.NewFocusedElement is not DependencyObject newElement ||
            IsDescendantOf(newElement, QuickOptionsDrawer) ||
            IsInsidePopupOrDialog(newElement))
        {
            return;
        }

        if (args.OldFocusedElement is DependencyObject oldElement &&
            IsDescendantOf(oldElement, QuickOptionsDrawer))
        {
            args.Cancel = true;
            return;
        }

        Control target = QuickOptionsDrawer.GetInitialFocusTarget();
        if (!args.TrySetNewFocusedElement(target))
        {
            args.Cancel = true;
            QuickOptionsDrawer.FocusFirstElement();
        }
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

    [DynamicWindowsRuntimeCast(typeof(ContentDialog))]
    [DynamicWindowsRuntimeCast(typeof(Popup))]
    private static bool IsInsidePopupOrDialog(DependencyObject element)
    {
        DependencyObject? current = element;
        while (current is not null)
        {
            if (current is Popup or ContentDialog)
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        Window? currentWindow = Window.Current;
        if (currentWindow is not null)
        {
            foreach (Popup popup in VisualTreeHelper.GetOpenPopups(currentWindow))
            {
                if (popup.IsOpen && popup.Child is not null && IsDescendantOf(element, popup.Child))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool IsPlayerOsdHintsHidden(bool controlsHidden, bool isQuickOptionsOpen, bool isModalDialogOpen)
    {
        return controlsHidden && !isQuickOptionsOpen && !isModalDialogOpen;
    }

    private Visibility IsPlayerOsdHintsHostVisible(bool shouldShowHints, bool isPlayerVisible, WindowViewMode viewMode)
    {
        return shouldShowHints && isPlayerVisible && viewMode != WindowViewMode.Compact
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private double GetPlayQueueMaxHeight(bool isTenFootEnabled)
    {
        return isTenFootEnabled ? 380 : 500;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.AcceptedOperation = DataPackageOperation.Link;
        if (e.DragUIOverride != null) e.DragUIOverride.Caption = Strings.Resources.Play;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        await ViewModel.OnDropAsync(e.DataView);
    }

    private void LayoutRoot_OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel.PlayerVisibility == PlayerVisibilityState.Visible)
        {
            if (ViewModel.ControlsHidden && XboxHelper.IsGamepadNavigationDirection(e.OriginalKey))
            {
                ViewModel.ControlsHidden = false;
                ViewModel.NotifyControlsInteraction();
                e.Handled = true;
                return;
            }

            if (!ViewModel.ControlsHidden && XboxHelper.IsGamepadNavigationInput(e.OriginalKey))
            {
                ViewModel.NotifyControlsInteraction();
            }
        }

        if (!ViewModel.IsQuickOptionsOpen &&
            e.OriginalKey is VirtualKey.Space or VirtualKey.GamepadX &&
            !KeyboardAcceleratorHelper.IsControlKeyDown &&
            !KeyboardAcceleratorHelper.IsShiftKeyDown &&
            !e.KeyStatus.IsMenuKeyDown)
        {
            e.Handled = true;
            ViewModel.HandlePlayPauseKeyDown();
        }
    }

    private void LayoutRoot_OnPreviewKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (!ViewModel.IsQuickOptionsOpen &&
            e.OriginalKey is VirtualKey.Space or VirtualKey.GamepadX &&
            !KeyboardAcceleratorHelper.IsControlKeyDown &&
            !KeyboardAcceleratorHelper.IsShiftKeyDown &&
            !e.KeyStatus.IsMenuKeyDown)
        {
            e.Handled = true;
            ViewModel.HandlePlayPauseKeyUp();
        }
    }

    private void ChangeVolumeKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.IsQuickOptionsOpen) return;
        ViewModel.HandleVolumeKey(args.KeyboardAccelerator.Key);
        args.Handled = true;
    }

    private void SeekKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.IsQuickOptionsOpen) return;
        ViewModel.HandleSeekKey(args.KeyboardAccelerator.Key, args.KeyboardAccelerator.Modifiers);
        args.Handled = true;
    }

    private void FrameSteppingKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.IsQuickOptionsOpen) return;
        ViewModel.HandleFrameSteppingKey(args.KeyboardAccelerator.Key);
        args.Handled = true;
    }

    private void PlaybackRateKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.IsQuickOptionsOpen) return;
        ViewModel.HandlePlaybackRateToggleKey(args.KeyboardAccelerator.Key, args.KeyboardAccelerator.Modifiers);
        args.Handled = true;
    }

    private void WindowResizeKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (DeviceInfoHelper.IsXbox || ViewModel.IsQuickOptionsOpen)
            return;

        var boundsRect = Window.Current.CoreWindow.Bounds;

        ViewModel.HandleResizeKey(args.KeyboardAccelerator.Key, args.KeyboardAccelerator.Modifiers, new Size(boundsRect.Width, boundsRect.Height));
        args.Handled = true;
    }

    private void SeekToPercentageKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.IsQuickOptionsOpen) return;
        ViewModel.HandlePercentJumpKey(args.KeyboardAccelerator.Key);
        args.Handled = true;
    }

    private void VideoView_OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        PlayerControls.ViewModel.ToggleFullscreenCommand.Execute(null);
    }

    private void EscapeKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.IsQuickOptionsOpen)
        {
            CloseQuickOptions();
            args.Handled = true;
            return;
        }

        switch (ViewModel.ViewMode)
        {
            case WindowViewMode.Compact:
            case WindowViewMode.FullScreen:
                ViewModel.GoBack();
                args.Handled = true;
                break;
            case WindowViewMode.Default:
                ViewModel.TryHideControls(userInitiated: true);
                args.Handled = true;
                break;
        }
    }

    private string GetMessageText(PlaybackCommandKind kind, object? value)
    {
        return kind switch
        {
            //PlaybackCommandKind.Rewind or PlaybackCommandKind.FastForward when value is TimeSpan time => Humanizer.ToDuration(time),
            // Use LRE/PDF marks to prevent RTL BiDi reordering, except for Arabic where it forces Western digit shaping.
            PlaybackCommandKind.Rewind or PlaybackCommandKind.FastForward when value is string timeStr
                => _isArabicLanguage ? timeStr : $"\u202A{timeStr}\u202C",
            PlaybackCommandKind.Volume when value is int volume => Strings.Resources.VolumeChangeStatusMessage(volume),
            // Use LRE/PDF marks to prevent RTL BiDi reordering, except for Arabic where it forces Western digit shaping.
            PlaybackCommandKind.RateUp or PlaybackCommandKind.RateDown when value is double rate
                => _isArabicLanguage ? $"{rate.ToString("0.##", CultureInfo.CurrentCulture)}×" : $"\u202A{rate.ToString("0.##", CultureInfo.CurrentCulture)}×\u202C",
            PlaybackCommandKind.AspectRatio when value is string ratio
                => Strings.Resources.AspectRatioStatusMessage(ItemLabelHelper.GetValueOrFallback(ResourceNameToResourceStringConverter.FromName(ratio), ratio)),
            PlaybackCommandKind.Scale when value is double scale => Strings.Resources.ScaleStatus($"{scale * 100:0.##}%"),
            PlaybackCommandKind.Subtitle when value is string label => Strings.Resources.SubtitleStatus(label),
            PlaybackCommandKind.SubtitleOff => Strings.Resources.SubtitleStatus(Strings.Resources.None),
            _ when value is string str => str,
            _ => string.Empty,
        };
    }

    private HorizontalAlignment GetBadgeHorizontalAlignment(PlaybackCommandKind kind)
    {
        if (ViewModel.PlayerVisibility == PlayerVisibilityState.Minimal)
            return HorizontalAlignment.Center;

        return kind switch
        {
            PlaybackCommandKind.Rewind => GlobalizationHelper.IsRightToLeftLanguage ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            PlaybackCommandKind.FastForward => GlobalizationHelper.IsRightToLeftLanguage ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            _ => HorizontalAlignment.Center,
        };
    }

    private bool ShouldMirrorBadgeIcon(PlaybackCommandKind kind)
    {
        return kind is not (PlaybackCommandKind.Rewind or PlaybackCommandKind.FastForward
                or PlaybackCommandKind.Next or PlaybackCommandKind.Previous
                or PlaybackCommandKind.RateUp or PlaybackCommandKind.RateDown);
    }
}
