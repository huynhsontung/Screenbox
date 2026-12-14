using System;
using System.Linq;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml.Controls;
using Screenbox.Core.Messages;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Screenbox.UI;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class PlayerControls : UserControl, IRecipient<TenFootModeChangedMessage>
{
    public static readonly DependencyProperty BackgroundTransitionProperty = DependencyProperty.Register(
        nameof(BackgroundTransition),
        typeof(BrushTransition),
        typeof(PlayerControls),
        new PropertyMetadata(null));

    public static readonly DependencyProperty IsQuickOptionsOpenProperty = DependencyProperty.Register(
        nameof(IsQuickOptionsOpen),
        typeof(bool),
        typeof(PlayerControls),
        new PropertyMetadata(false));

    public bool IsQuickOptionsOpen
    {
        get => (bool)GetValue(IsQuickOptionsOpenProperty);
        set => SetValue(IsQuickOptionsOpenProperty, value);
    }

    public BrushTransition BackgroundTransition
    {
        [DynamicWindowsRuntimeCast(typeof(BrushTransition))]
        get => (BrushTransition)GetValue(BackgroundTransitionProperty);
        set => SetValue(BackgroundTransitionProperty, value);
    }

    public MenuFlyout? PlayerContextMenu
    {
        [DynamicWindowsRuntimeCast(typeof(MenuFlyout))]
        get => (MenuFlyout?)Resources["NormalPlayerContextMenu"];
    }

    public event EventHandler? QuickOptionsRequested;

    internal PlayerControlsViewModel ViewModel => (PlayerControlsViewModel)DataContext;

    internal CommonViewModel Common { get; }

    internal PlaybackSessionViewModel PlaybackSession { get; }

    internal CompositeTrackPickerViewModel TrackPickerViewModel => AudioTrackSubtitlePicker.ViewModel;

    internal SeekBarViewModel SeekBarViewModel => SeekBar.ViewModel;

    private Flyout? _castFlyout;

    public PlayerControls()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<PlayerControlsViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        PlaybackSession = Ioc.Default.GetRequiredService<PlaybackSessionViewModel>();
        Loaded += PlayerControls_OnLoaded;
        Unloaded += PlayerControls_OnUnloaded;
        UpdateMoreButtonFlyout();
    }

    public void Receive(TenFootModeChangedMessage message)
    {
        UpdateMoreButtonFlyout();
    }

    public void FocusFirstButton(FocusState value = FocusState.Programmatic)
    {
        PlayPauseButton.Focus(value);
    }

    public void FocusMoreButton(FocusState value = FocusState.Programmatic)
    {
        MoreButton.Focus(value);
    }

    private void PlayerControls_OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!WeakReferenceMessenger.Default.IsRegistered<TenFootModeChangedMessage>(this))
        {
            WeakReferenceMessenger.Default.Register(this);
        }

        UpdateMoreButtonFlyout();
    }

    private void PlayerControls_OnUnloaded(object sender, RoutedEventArgs e)
    {
        WeakReferenceMessenger.Default.UnregisterAll(this);
    }

    [DynamicWindowsRuntimeCast(typeof(MenuFlyout))]
    private void UpdateMoreButtonFlyout()
    {
        MoreButton.Flyout = Common.IsTenFootEnabled
            ? null
            : (MenuFlyout)Resources["NormalPlayerContextMenu"];
    }

    private void MoreButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (Common.IsTenFootEnabled)
        {
            QuickOptionsRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool ShouldUseDesktopAdaptive(bool shouldBeAdaptive, bool isTenFootEnabled)
    {
        return shouldBeAdaptive && !isTenFootEnabled;
    }

    private bool IsTenFootMini(bool isTenFootEnabled, bool isMinimal, bool isCompact)
    {
        return isTenFootEnabled && isMinimal && !isCompact;
    }

    private void CastMenuFlyoutItem_OnClick(object sender, RoutedEventArgs e)
    {
        if (_castFlyout is null)
        {
            _castFlyout = CastControl.GetFlyout();
            FocusRetentionHelper.Attach(_castFlyout);
        }

        _castFlyout.ShowAt(MoreButton, new FlyoutShowOptions { Placement = GlobalizationHelper.MirrorWhenRightToLeft(FlyoutPlacementMode.TopEdgeAlignedRight) });
    }

    [DynamicWindowsRuntimeCast(typeof(Flyout))]
    private void CustomSpeedMenuItem_OnClick(object sender, RoutedEventArgs e)
    {
        Flyout customSpeedFlyout = (Flyout)Resources["CustomPlaybackSpeedFlyout"];
        customSpeedFlyout.ShowAt(MoreButton);
    }

    [DynamicWindowsRuntimeCast(typeof(Flyout))]
    private void CustomAspectRatioMenuItem_OnClick(object sender, RoutedEventArgs e)
    {
        Flyout customAspectFlyout = (Flyout)Resources["CustomAspectRatioFlyout"];
        AspectRatioTextBox.Header = Strings.Resources.CustomAspectRatio;
        customAspectFlyout.ShowAt(MoreButton);
    }

    private bool IsCastButtonEnabled(bool hasActiveItem)
    {
        if (_castFlyout?.Content is CastControl control)
        {
            return control.ViewModel.IsCasting || hasActiveItem;
        }

        return hasActiveItem;
    }

    [DynamicWindowsRuntimeCast(typeof(RadioMenuFlyoutItem))]
    private void AspectRatioTextBox_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        string aspectRatio = AspectRatioTextBox.Text;
        if (!aspectRatio.Contains(':')) return;
        if (AspectRatioSubMenu.Items?.FirstOrDefault(x => (string)x.Tag == aspectRatio) is RadioMenuFlyoutItem
            matchItem)
        {
            matchItem.IsChecked = true;
            matchItem.Command?.Execute(matchItem.CommandParameter);
        }
        else
        {
            CustomAspectRatioMenuItem.IsChecked = true;
            ViewModel.SetAspectRatioCommand.Execute(aspectRatio);
        }
    }

    private bool AreShortcutsEnabled(bool isQuickOptionsOpen) => !isQuickOptionsOpen;

    private bool AreDesktopShortcutsEnabled(bool isQuickOptionsOpen) => DeviceInfoHelper.IsDesktop && !isQuickOptionsOpen;

    private void PlayPauseKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (IsQuickOptionsOpen)
        {
            args.Handled = true;
            return;
        }

        ViewModel.HandlePlaybackStateToggleKey();
        args.Handled = true;
    }

    [DynamicWindowsRuntimeCast(typeof(SelectorItem))]
    private void PreviousNextKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (IsQuickOptionsOpen)
        {
            args.Handled = true;
            return;
        }

        if (FocusManager.GetFocusedElement() is SelectorItem && args.KeyboardAccelerator.Key is VirtualKey.PageUp or VirtualKey.PageDown)
        {
            args.Handled = true;
            return;
        }

        ViewModel.HandleTrackNavigationKey(args.KeyboardAccelerator.Key, args.KeyboardAccelerator.Modifiers);
        args.Handled = true;
    }

    private void ToggleSubtitleKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (IsQuickOptionsOpen)
        {
            args.Handled = true;
            return;
        }

        // Ignore subtitle toggle when the key is pressed without modifiers and subtitles cannot be uniquely selected.
        if (args.KeyboardAccelerator.Modifiers == VirtualKeyModifiers.None && !ViewModel.HasSingleSubtitleTrackCount)
            return;

        ViewModel.HandleSubtitleToggleKey(args.KeyboardAccelerator.Modifiers);
        args.Handled = true;
    }

    private Visibility GetChapterVisibility(bool isEnabled, int count)
    {
        return isEnabled && count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool IsCustomPlaybackRate(double playbackRate)
    {
        foreach (var item in PlaybackSpeedSubMenu.Items.OfType<RadioMenuFlyoutItem>())
        {
            if (item.CommandParameter is double presetRate
                && DoubleHelper.AreClose(playbackRate, presetRate))
            {
                return false;
            }
        }

        return true;
    }
}
