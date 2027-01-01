using System;
using System.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Core.Helpers;
using Screenbox.Core.ViewModels;
using Screenbox.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class VolumeControl : UserControl
{
    /// <summary>
    /// Identifies the <see cref="VolumeToggleButtonStyle"/> dependency property.
    /// </summary>
    public static readonly DependencyProperty VolumeToggleButtonStyleProperty = DependencyProperty.Register(
        nameof(VolumeToggleButtonStyle),
        typeof(Style),
        typeof(VolumeControl),
        new PropertyMetadata(null, OnVolumeToggleButtonStylePropertyChanged));

    /// <summary>
    /// Gets or sets the Style that defines the look of the volume toggle button.
    /// </summary>
    public Style? VolumeToggleButtonStyle
    {
        [DynamicWindowsRuntimeCast(typeof(Style))]
        get { return (Style?)GetValue(VolumeToggleButtonStyleProperty); }
        set { SetValue(VolumeToggleButtonStyleProperty, value); }
    }

    public static readonly DependencyProperty ShowValueTextProperty = DependencyProperty.Register(
        nameof(ShowValueText), typeof(bool), typeof(VolumeControl), new PropertyMetadata(true));

    public bool ShowValueText
    {
        get { return (bool)GetValue(ShowValueTextProperty); }
        set { SetValue(ShowValueTextProperty, value); }
    }

    internal VolumeViewModel ViewModel => (VolumeViewModel)DataContext;

    public VolumeControl()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<VolumeViewModel>();
        ViewModel.PropertyChanged += ViewModelOnPropertyChanged;
    }

    [DynamicWindowsRuntimeCast(typeof(Style))]
    private static void OnVolumeToggleButtonStylePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is VolumeControl control && control.VolumeToggleButton != null)
        {
            control.VolumeToggleButton.Style = (Style?)e.NewValue;
        }
    }

    private void ViewModelOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VolumeViewModel.MaxVolume))
        {
            UpdateIndicatorBoostWidth();
        }
    }

    [DynamicWindowsRuntimeCast(typeof(UIElement))]
    private void VolumeSlider_OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var pointer = e.GetCurrentPoint((UIElement)sender);
        int mouseWheelDelta = pointer.Properties.MouseWheelDelta;
        bool isTouchpad = TouchpadHelper.IsTouchpadDelta(mouseWheelDelta);
        int volumeChange = isTouchpad
            ? (mouseWheelDelta < 0 ? 5 : -5)
            : (mouseWheelDelta > 0 ? 5 : -5);
        ViewModel.SetVolume(volumeChange, true);
    }

    private void VolumeControl_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateIndicatorBoostWidth();
    }

    private void ToggleMuteKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ViewModel.HandleMuteToggleKey();
        args.Handled = true;
    }

    private void UpdateIndicatorBoostWidth()
    {
        int maxVolume = ViewModel.MaxVolume;
        double targetWidth = maxVolume < 100
            ? 0
            : Math.Floor(VolumeSlider.ActualWidth * (maxVolume - 100) / maxVolume);
        if (double.IsNaN(targetWidth) || targetWidth < 0)
        {
            return;
        }

        if (!double.IsNaN(BoostIndicator.Width) && Math.Abs(BoostIndicator.Width - targetWidth) < 0.5)
        {
            return;
        }

        BoostIndicator.Width = targetWidth;
    }

    private string GetVolumeButtonToolTip(bool isMute)
    {
        string text = Strings.Resources.MuteToggle(isMute);
        KeyboardAccelerator accelerator = VolumeToggleButton.KeyboardAccelerators[0];

        return ToolTipHelper.AppendKeyboardAccelerator(text, accelerator);
    }
}
