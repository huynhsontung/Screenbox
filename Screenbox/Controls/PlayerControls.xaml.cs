using System;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Screenbox.Core.Helpers;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Screenbox.UI;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Input;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class PlayerControls : UserControl
{
    public static readonly DependencyProperty BackgroundTransitionProperty = DependencyProperty.Register(
        nameof(BackgroundTransition),
        typeof(BrushTransition),
        typeof(PlayerControls),
        new PropertyMetadata(null));

    public BrushTransition BackgroundTransition
    {
        [DynamicWindowsRuntimeCast(typeof(BrushTransition))]
        get => (BrushTransition)GetValue(BackgroundTransitionProperty);
        set => SetValue(BackgroundTransitionProperty, value);
    }

    public MenuFlyout? PlayerContextMenu
    {
        [DynamicWindowsRuntimeCast(typeof(MenuFlyout))]
        get => (MenuFlyout?)MoreButton.Flyout;
    }

    internal PlayerControlsViewModel ViewModel => (PlayerControlsViewModel)DataContext;

    internal CommonViewModel Common { get; }

    internal PlaybackSessionViewModel PlaybackSession { get; }

    internal ClipViewModel Clip { get; }

    // Key names written out: XAML reads [ and ] in a binding as part of its own syntax.
    private string MarkInHint => Strings.Resources.ClipKeyHint(Strings.Resources.ClipMarkIn, "[");

    private string MarkOutHint => Strings.Resources.ClipKeyHint(Strings.Resources.ClipMarkOut, "]");

    private string SaveClipHint => Strings.Resources.ClipKeyHint(Strings.Resources.ClipSaveAs, "Ctrl+Shift+S");

    private string CancelClipHint => Strings.Resources.ClipKeyHint(Strings.Resources.ClipCancel, "Esc");

    private static readonly double[] _playbackRates =
    [
        PlaybackSpeedControl.Speed025, PlaybackSpeedControl.Speed050, PlaybackSpeedControl.Speed075,
        PlaybackSpeedControl.Speed100, PlaybackSpeedControl.Speed125, PlaybackSpeedControl.Speed150, PlaybackSpeedControl.Speed175,
        PlaybackSpeedControl.Speed200, PlaybackSpeedControl.Speed400,
    ];

    private Flyout? _castFlyout;

    public PlayerControls()
    {
        Clip = Ioc.Default.GetRequiredService<ClipViewModel>();
        this.InitializeComponent();
        Clip.PropertyChanged += Clip_OnPropertyChanged;
        DataContext = Ioc.Default.GetRequiredService<PlayerControlsViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        PlaybackSession = Ioc.Default.GetRequiredService<PlaybackSessionViewModel>();
        AudioTrackSubtitlePicker.Controls = ViewModel;
    }

    public void FocusFirstButton(FocusState value = FocusState.Programmatic)
    {
        PlayPauseButton.Focus(value);
    }

    private void CastMenuFlyoutItem_OnClick(object sender, RoutedEventArgs e)
    {
        _castFlyout ??= CastControl.GetFlyout();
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

    private void PlayPauseKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ViewModel.HandlePlaybackStateToggleKey();
        args.Handled = true;
    }

    [DynamicWindowsRuntimeCast(typeof(SelectorItem))]
    private void PreviousNextKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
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
        // Ignore subtitle toggle when the key is pressed without modifiers and subtitles cannot be uniquely selected.
        if (args.KeyboardAccelerator.Modifiers == VirtualKeyModifiers.None && !ViewModel.HasSingleSubtitleTrackCount)
            return;

        ViewModel.HandleSubtitleToggleKey(args.KeyboardAccelerator.Modifiers);
        args.Handled = true;
    }

    private Visibility GetChapterVisibility(bool isEnabled, int count, bool isClipping)
    {
        return isEnabled && count > 0 && !isClipping ? Visibility.Visible : Visibility.Collapsed;
    }

    public static Visibility HideWhen(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility ShowUnless(bool shown, bool hidden) => shown && !hidden ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>A clip time to the tenth of a second: 4:58.6, or 1:04:58.6 past an hour.</summary>
    public static string ClipTime(TimeSpan time) => time.TotalHours >= 1
        ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds / 100}"
        : $"{(int)time.TotalMinutes}:{time.Seconds:00}.{time.Milliseconds / 100}";

    /// <summary>What Narrator reads for Mark in and Mark out: the action, then the mark's time once set.</summary>
    private static string MarkName(string action, TimeSpan? mark) =>
        mark is { } time ? Strings.Resources.ClipMarkName(action, ClipTime(time)) : action;

    // The band is the middle of three columns sized in milliseconds, so it lines up with the seek bar at any width.
    public static GridLength BandBefore(TimeSpan? markIn) => Star(markIn?.TotalMilliseconds ?? 0);

    public static GridLength BandRange(TimeSpan? markIn, TimeSpan? markOut, double time) =>
        Star((markOut?.TotalMilliseconds ?? time) - (markIn?.TotalMilliseconds ?? 0));

    public static GridLength BandAfter(TimeSpan? markIn, TimeSpan? markOut, double time, double length) =>
        Star(length - Math.Max(markOut?.TotalMilliseconds ?? time, markIn?.TotalMilliseconds ?? 0));

    private static GridLength Star(double value) => new(Math.Max(0, value), GridUnitType.Star);

    private void Clip_OnPropertyChanged(object sender, PropertyChangedEventArgs e) => UpdateClipReadout();

    /// <summary>Fills the readout: the marked range with its times in bold, or why the file can't be clipped.</summary>
    private void UpdateClipReadout()
    {
        AutomationProperties.SetName(MarkInButton, MarkName(Strings.Resources.ClipMarkIn, Clip.MarkIn));
        LimitedAudioText.Text = Clip.LimitedAudio is { } codec ? Strings.Resources.ClipLimitedAudio(codec) : string.Empty;
        AutomationProperties.SetHelpText(ConvertAudioButton, LimitedAudioText.Text);
        AutomationProperties.SetName(MarkOutButton, MarkName(Strings.Resources.ClipMarkOut, Clip.MarkOut));
        InlineCollection inlines = ClipReadout.Inlines;
        inlines.Clear();
        string? sentence = Clip.Problem switch
        {
            ClipOutcome.NotSupported => Strings.Resources.ClipNotSupported,
            ClipOutcome.CannotCut => Strings.Resources.ClipCannotCut,
            ClipOutcome.NothingInRange => Strings.Resources.ClipNothingInRange,
            _ => Clip.IsSaving ? Strings.Resources.ClipSaving(Clip.SavingName) : null
        };
        if (sentence is not null)
        {
            inlines.Add(new Run { Text = sentence });
            return;
        }

        if (Clip.MarkIn is not { } start) return;
        (string format, string[] values) = Clip.MarkOut is { } end
            ? (Strings.Resources.ClipRange("{0}", "{1}", "{2}"), new[] { ClipTime(start), ClipTime(end), ClipTime(end - start) })
            : (Strings.Resources.ClipRangeOpen("{0}"), new[] { ClipTime(start) });
        foreach (string part in Regex.Split(format, @"(\{\d\})"))
        {
            if (part.Length == 3 && part[0] == '{' && part[2] == '}' && part[1] - '0' is var index && index < values.Length)
            {
                inlines.Add(index < 2
                    ? new Run { Text = values[index], FontWeight = Windows.UI.Text.FontWeights.ExtraBold }
                    : new Run { Text = values[index] });
            }
            else if (part.Length > 0)
            {
                inlines.Add(new Run { Text = part });
            }
        }
    }

    private bool IsCustomPlaybackRateSelected(double currentRate)
    {
        foreach (double rate in _playbackRates)
        {
            if (DoubleHelper.AreClose(currentRate, rate))
                return false;
        }

        return true;
    }
}
