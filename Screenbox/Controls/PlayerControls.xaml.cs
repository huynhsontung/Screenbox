using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml.Controls;
using Screenbox.Core.Enums;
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
using Windows.UI.Xaml.Shapes;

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

    private const double PausedPlayRadius = 28;
    private const double PlayingPlayRadius = 16;

    // A FontIcon's own size when none is set, which Play's icon has at 100%.
    private const double PlayIconSize = 20;

    // What the Expressive bar or the Bar size has changed, with the Standard bar's values to put back.
    private readonly Dictionary<(DependencyObject Target, DependencyProperty Property), object> _standardValues = [];
    private bool _isExpressiveApplied;
    private readonly ValueTween _playRadius;
    private Flyout? _castFlyout;

    public PlayerControls()
    {
        Clip = Ioc.Default.GetRequiredService<ClipViewModel>();
        this.InitializeComponent();
        _playRadius = new ValueTween(radius =>
        {
            if (IsExpressive) PlayPauseButton.CornerRadius = new CornerRadius(radius);
        });
        DataContext = Ioc.Default.GetRequiredService<PlayerControlsViewModel>();
        Clip.PropertyChanged += Clip_OnPropertyChanged;
        ViewModel.PropertyChanged += ViewModel_OnPropertyChanged;
        SeekBar.ViewModel.PropertyChanged += SeekBarViewModel_OnPropertyChanged;
        SizeChanged += OnSizeChanged;
        Loaded += (_, _) => UpdateBar();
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

    private void AudioAndCaptionMenuItem_OnClick(object sender, RoutedEventArgs e)
    {
        AudioSubtitlePickerFlyout.ShowAt(MoreButton, new FlyoutShowOptions { Placement = GlobalizationHelper.MirrorWhenRightToLeft(FlyoutPlacementMode.TopEdgeAlignedRight) });
    }

    private void ChaptersMenuItem_OnClick(object sender, RoutedEventArgs e)
    {
        ChapterButton.Flyout.ShowAt(MoreButton, new FlyoutShowOptions { Placement = GlobalizationHelper.MirrorWhenRightToLeft(FlyoutPlacementMode.TopEdgeAlignedRight) });
    }

    private void SeparateSubtitlesNote_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        SeparateSubtitlesNote.Margin = new Thickness(8, -e.NewSize.Height - 12, 8, 0);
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

    private Visibility GetChapterVisibility(bool isEnabled, int count, bool isClipping, PlayBarLayout layout)
    {
        return isEnabled && count > 0 && !isClipping && layout != PlayBarLayout.Tiny ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool IsExpressive => ViewModel.BarLayout != PlayBarLayout.Standard;

    /// <summary>The space round the Expressive bar, which floats. The Standard bar fills its row.</summary>
    public static Thickness GetBarMargin(PlayBarLayout layout, PlayBarSizeOption size) => layout switch
    {
        PlayBarLayout.Standard => default,
        PlayBarLayout.Small or PlayBarLayout.Tiny => Scale(new Thickness(8, 12, 8, 8), size),
        _ => Scale(new Thickness(16, 12, 16, 16), size)
    };

    /// <summary>The space inside the bar, its 1 px edge included. The page sets the Standard bar's.</summary>
    public static Thickness GetBarPadding(PlayBarLayout layout, Thickness standard, PlayBarSizeOption size) => layout switch
    {
        PlayBarLayout.Standard => standard,
        PlayBarLayout.Small or PlayBarLayout.Tiny => Scale(new Thickness(9, 11, 9, 9), size),
        _ => Scale(new Thickness(15, 11, 15, 15), size)
    };

    /// <summary>Takes the Expressive bar's surface back out to the bar's edges, past the padding.</summary>
    public static Thickness GetSurfaceMargin(PlayBarLayout layout, PlayBarSizeOption size)
    {
        Thickness padding = GetBarPadding(layout, default, size);
        return new Thickness(-padding.Left, -padding.Top, -padding.Right, -padding.Bottom);
    }

    private static Thickness Scale(Thickness value, PlayBarSizeOption size)
    {
        double scale = PlayBarLayouts.GetScale(size);
        return new Thickness(Math.Round(value.Left * scale), Math.Round(value.Top * scale), Math.Round(value.Right * scale), Math.Round(value.Bottom * scale));
    }

    public static int GetPlayColumn(PlayBarLayout layout) => layout == PlayBarLayout.Standard ? 0 : 1;

    /// <summary>The column for Previous or Next. Previous stays on the left when the rest of the bar is mirrored.</summary>
    public static int GetSkipColumn(PlayBarLayout layout, bool isNext)
    {
        bool isFirst = isNext == GlobalizationHelper.IsRightToLeftLanguage;
        if (!isFirst) return 2;
        return layout == PlayBarLayout.Standard ? 1 : 0;
    }

    /// <summary>The corners of two buttons that sit together: round on the outside in the Standard bar, pills in the Expressive one.</summary>
    public static CornerRadius GetPairCorners(PlayBarLayout layout, PlayBarSizeOption size, bool isSecond)
    {
        if (layout != PlayBarLayout.Standard) return new CornerRadius(Math.Round(24 * PlayBarLayouts.GetScale(size)));
        double radius = AppearanceResources.ControlRadius;
        return isSecond ? new CornerRadius(0, radius, radius, 0) : new CornerRadius(radius, 0, 0, radius);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ViewModel.BarWidth = e.NewSize.Width;
        UpdateMiniPlayer();

        // Words give way to icons at widths of their own while clipping.
        if (Clip.IsClipping && IsExpressive) UpdateBar();
    }

    /// <summary>Makes room for the time in a narrow mini player: the length goes first, then Shuffle, which the play queue has too.</summary>
    private void UpdateMiniPlayer()
    {
        if (IsExpressive) return;
        double width = ViewModel.IsMinimal ? ViewModel.BarWidth : double.PositiveInfinity;
        TimeDisplay.SetFigure(null, width >= 420, PlayBarLayouts.GetScale(ViewModel.BarSize));

        // Picture in picture hides Shuffle with a visual state, which a value set here would undo.
        if (!ViewModel.IsCompact) ShuffleButton.Visibility = ShowWhen(width >= 340 && !Clip.IsClipping);
    }

    private void ViewModel_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlayerControlsViewModel.BarLayout) or nameof(PlayerControlsViewModel.IsPlaying)
            or nameof(PlayerControlsViewModel.PlayerShowChapters) or nameof(PlayerControlsViewModel.BarSize))
        {
            UpdateBar();
        }

        if (e.PropertyName is nameof(PlayerControlsViewModel.BarLayout) or nameof(PlayerControlsViewModel.IsMinimal)
            or nameof(PlayerControlsViewModel.IsCompact))
        {
            UpdateMiniPlayer();
        }
    }

    private void SeekBarViewModel_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SeekBarViewModel.Chapters) or nameof(SeekBarViewModel.Length)) UpdateBar();
    }

    /// <summary>
    /// Dresses the controls as the Expressive bar for its current layout, or puts the Standard bar back. Both bars are
    /// the same buttons, so names, keys and access keys cannot differ.
    /// </summary>
    private void UpdateBar()
    {
        // Not before the bindings have set the Standard bar's values. Loaded calls this again.
        if (!IsLoaded) return;

        PlayBarLayout layout = ViewModel.BarLayout;
        bool isClipping = Clip.IsClipping;
        double width = ViewModel.BarWidth;
        LimitedAudioNote.Visibility = ShowWhen(Clip.HasLimitedAudio && (!IsExpressive || PlayBarLayouts.ShowsLimitedAudioWords(width)));
        SeekBar.SetExpressive(IsExpressive, ViewModel.IsPlaying, isClipping);
        PlayBarSizeOption size = ViewModel.BarSize;
        double scale = PlayBarLayouts.GetScale(size);
        double S(double value) => Math.Round(value * scale);
        bool wasExpressive = _isExpressiveApplied;
        _isExpressiveApplied = IsExpressive;

        // The Standard bar starts again from its own values each time; the Expressive bar only when it first appears.
        if (!IsExpressive || !wasExpressive)
        {
            foreach (((DependencyObject target, DependencyProperty property), object value) in _standardValues)
            {
                if (value == DependencyProperty.UnsetValue) target.ClearValue(property);
                else target.SetValue(property, value);
            }

            _standardValues.Clear();
        }

        if (!IsExpressive)
        {
            if (scale != 1) ScaleStandardBar(size);
            UpdateMiniPlayer();
            return;
        }

        bool isTight = layout is PlayBarLayout.Small or PlayBarLayout.Tiny;
        Set(BarSurface, VisibilityProperty, Visibility.Visible);
        Set(AdaptiveHiddenControlSizeTrigger, ControlSizeTrigger.MaxWidthProperty, S(PlayBarLayouts.MediumMinWidth));

        // Groups
        Thickness groupPadding = isTight ? default : new Thickness(4, 0, 4, 0);
        foreach ((Grid group, Border fill, FrameworkElement buttons) in new (Grid, Border, FrameworkElement)[]
                 {
                     (TransportGroup, TransportFill, TransportButtons),
                     (VolumeGroup, VolumeFill, VolumeButtons),
                     (TrackGroup, TrackFill, TrackButtons),
                     (WindowGroup, WindowFill, WindowButtons)
                 })
        {
            Set(group, HeightProperty, S(56));
            Set(fill, VisibilityProperty, Visibility.Visible);
            Set(fill, Border.CornerRadiusProperty, new CornerRadius(S(28)));
            Set(buttons, MarginProperty, groupPadding);
        }

        // Play is alone while clipping, and is its own shape.
        if (isClipping) Set(TransportFill, VisibilityProperty, Visibility.Collapsed);

        foreach (StackPanel buttons in new[] { VolumeButtons, TrackButtons, WindowButtons })
        {
            Set(buttons, StackPanel.SpacingProperty, isTight || scale < 0.9 ? 0d : 2d);
        }

        Set(SecondaryControls, StackPanel.SpacingProperty, S(isTight ? 4 : 8));

        // A group with nothing left in it goes too.
        Set(TrackGroup, VisibilityProperty, ShowWhen(!isClipping));
        Set(WindowGroup, VisibilityProperty, ShowWhen(!isClipping || layout is PlayBarLayout.Wide or PlayBarLayout.Medium));

        // Buttons
        object buttonStyle = Resources["PlayBarButtonStyle"];
        object toggleStyle = Resources["PlayBarToggleButtonStyle"];
        double iconSize = PlayBarLayouts.GetIconSize(size, true);
        foreach (ButtonBase button in new ButtonBase[]
                 {
                     PreviousButton, NextButton, VolumeButton, AudioAndCaptionButton, CompactOverlayButton,
                     FullscreenButton, MoreButton, ShuffleButton, RepeatButton
                 })
        {
            Set(button, StyleProperty, button is ToggleButton ? toggleStyle : buttonStyle);
            Set(button, MarginProperty, default(Thickness));
            Set(button, WidthProperty, S(48));
            Set(button, HeightProperty, S(48));
            // Previous and Next take their corners from GetPairCorners.
            if (button != PreviousButton && button != NextButton) Set(button, CornerRadiusProperty, new CornerRadius(S(24)));
            SetIconSize(button.Content, iconSize);
        }

        SetIconSize(AudioAndCaptionIcon, iconSize);
        Set(TrackWarningBadge, MarginProperty, new Thickness(0, 0, 7, 7));

        // Tab follows the order on screen.
        Set(PreviousButton, TabIndexProperty, 0);
        Set(PlayPauseButton, TabIndexProperty, 1);
        Set(NextButton, TabIndexProperty, 2);

        Set(PlayPauseButton, WidthProperty, S(84));
        Set(PlayPauseButton, HeightProperty, S(56));
        Set(PlayPauseButton, MarginProperty, isTight || isClipping ? default : new Thickness(S(6), 0, S(6), 0));
        Set(PlayPauseButton, CornerRadiusProperty, new CornerRadius(_playRadius.Value));
        SetIconSize(PlayPauseButton.Content, S(PlayIconSize));
        _playRadius.MoveTo(S(ViewModel.IsPlaying ? PlayingPlayRadius : PausedPlayRadius), wasExpressive);

        // While clipping, the volume slider sits in its button's flyout, which leaves room for the marks' times.
        bool hasSlider = layout == PlayBarLayout.Wide && !isClipping;
        Set(VolumeButton, VisibilityProperty, ShowWhen(!hasSlider));
        Set(VolumeControl, VisibilityProperty, ShowWhen(hasSlider));
        Set(VolumeControl, VolumeControl.VolumeToggleButtonStyleProperty, toggleStyle);
        Set(VolumeControl, WidthProperty, S(156));
        Set(VolumeControl, MarginProperty, new Thickness(0, 0, 10, 0));
        Set(VolumeControl.VolumeToggleButton, WidthProperty, S(48));
        Set(VolumeControl.VolumeToggleButton, HeightProperty, S(48));
        Set(VolumeControl.VolumeToggleButton, CornerRadiusProperty, new CornerRadius(S(24)));
        SetIconSize(VolumeControl.VolumeIcon, iconSize);

        // Time and chapter
        bool hasChapter = GetChapterVisibility(
            ViewModel.PlayerShowChapters, SeekBar.ViewModel.Chapters.Count, isClipping, layout) == Visibility.Visible;
        bool hasLength = !isClipping && layout != PlayBarLayout.Tiny && !(layout == PlayBarLayout.Small && hasChapter);
        // An hour or more takes two more figures, which the narrowest bar only has room for at a smaller size.
        bool isLong = SeekBar.ViewModel.Length >= TimeSpan.FromHours(1).TotalMilliseconds;
        TimeDisplay.SetFigure(S(layout switch { PlayBarLayout.Tiny => isLong ? 22 : 28, PlayBarLayout.Small => 32, _ => 40 }), hasLength);
        Set(TimeDisplay, MarginProperty, new Thickness(isTight ? 8 : 10, 0, 0, 0));
        Set(TimeDisplay, VisibilityProperty, ShowWhen(!isClipping || layout != PlayBarLayout.Tiny));
        Set(ChaptersMenuItem, VisibilityProperty, ShowWhen(layout == PlayBarLayout.Tiny && !isClipping
            && ViewModel.PlayerShowChapters && SeekBar.ViewModel.Chapters.Count > 0));
        Set(ChapterButton, StyleProperty, buttonStyle);
        Set(ChapterButton, PaddingProperty, new Thickness(12, 0, 12, 1));
        Set(ChapterButton, HeightProperty, S(48));
        Set(ChapterButton, CornerRadiusProperty, new CornerRadius(S(24)));

        UpdateClipControls(width, isTight, scale);
    }

    /// <summary>Resizes the Standard bar's buttons for the Bar size setting. Its icons change less than the buttons.</summary>
    private void ScaleStandardBar(PlayBarSizeOption size)
    {
        double scale = PlayBarLayouts.GetScale(size);
        double S(double value) => Math.Round(value * scale);
        double iconSize = PlayBarLayouts.GetIconSize(size, false);
        foreach (ButtonBase button in new ButtonBase[]
                 {
                     PreviousButton, NextButton, VolumeButton, AudioAndCaptionButton, CompactOverlayButton, FullscreenButton,
                     MoreButton, ShuffleButton, RepeatButton, VolumeControl.VolumeToggleButton, MarkInButton, MarkOutButton,
                     CancelClipButton, ChapterButton, SaveClipButton, ConvertAudioButton
                 })
        {
            // Buttons sized by their words keep an automatic width.
            if (!double.IsNaN(button.Width)) Set(button, WidthProperty, S(button.Width));
            Set(button, HeightProperty, S(button.Height));
            SetIconSize(button.Content, iconSize);
        }

        SetIconSize(AudioAndCaptionIcon, iconSize);
        SetIconSize(VolumeControl.VolumeIcon, iconSize);
        SetIconSize(PlayPauseButton.Content, S(PlayIconSize));
        Set(PlayPauseButton, WidthProperty, S(PlayPauseButton.Width));
        Set(PlayPauseButton, HeightProperty, S(PlayPauseButton.Height));
        Set(VolumeControl, WidthProperty, S(VolumeControl.Width));
        Set(AdaptiveHiddenControlSizeTrigger, ControlSizeTrigger.MaxWidthProperty, S(AdaptiveHiddenControlSizeTrigger.MaxWidth));
    }

    /// <summary>Dresses the clipping controls for the Expressive bar.</summary>
    private void UpdateClipControls(double width, bool isTight, double scale)
    {
        double S(double value) => Math.Round(value * scale);
        bool hasWords = PlayBarLayouts.ShowsClipWords(width / scale, Clip.HasLimitedAudio);
        bool hasConvertWords = PlayBarLayouts.ShowsConvertWords(width / scale);
        double gap = isTight ? 4 : 8;
        Thickness wordPadding = new(20, 0, 20, 0);

        Set(ClipBand, MarginProperty, new Thickness(8, 0, 8, 4));
        foreach (Rectangle band in new[] { BandFill, BandOutline })
        {
            Set(band, HeightProperty, S(34));
            Set(band, Rectangle.RadiusXProperty, 12d);
            Set(band, Rectangle.RadiusYProperty, 12d);
        }

        Set(BandFill, OpacityProperty, 0.26);
        Set(BandOutline, Shape.StrokeThicknessProperty, 2d);
        Set(BandStart, VisibilityProperty, Visibility.Collapsed);
        Set(BandEnd, VisibilityProperty, Visibility.Collapsed);
        Set(ClipGrips, VisibilityProperty, ShowWhen(Clip.HasMarkIn));

        Set(MarkButtons, MarginProperty, new Thickness(gap, 0, 0, 0));
        Set(MarkButtons, StackPanel.SpacingProperty, gap);
        Set(ClipButtons, StackPanel.SpacingProperty, gap);
        Set(ClipDivider, VisibilityProperty, Visibility.Collapsed);
        Set(LimitedAudioNote, MarginProperty, default(Thickness));

        object outlineStyle = Resources["PlayBarOutlineButtonStyle"];
        foreach ((Button button, object icon, string words) in new (Button, object, string)[]
                 {
                     (MarkInButton, MarkInIcon, Strings.Resources.ClipMarkIn),
                     (MarkOutButton, MarkOutIcon, Strings.Resources.ClipMarkOut),
                     (CancelClipButton, CancelClipIcon, Strings.Resources.Cancel)
                 })
        {
            Set(button, StyleProperty, outlineStyle);
            Set(button, MarginProperty, default(Thickness));
            Set(button, HeightProperty, S(48));
            Set(button, MinWidthProperty, S(48));
            if (button == CancelClipButton) Set(button, CornerRadiusProperty, new CornerRadius(S(24)));
            Set(button, PaddingProperty, hasWords ? wordPadding : default);
            Set(button, ContentControl.ContentProperty, hasWords ? words : icon);
        }

        Set(SaveClipButton, StyleProperty, Resources["PlayBarAccentButtonStyle"]);
        Set(SaveClipButton, HeightProperty, S(48));
        Set(SaveClipButton, MinWidthProperty, S(48));
        Set(SaveClipButton, CornerRadiusProperty, new CornerRadius(S(24)));
        Set(SaveClipButton, PaddingProperty, hasWords ? wordPadding : default);
        Set(SaveClipIcon, VisibilityProperty, ShowWhen(!hasWords));
        Set(SaveClipText, VisibilityProperty, ShowWhen(hasWords));
        Set(SaveClipText, TextBlock.TextProperty, Strings.Resources.ClipSave);

        Set(ConvertAudioButton, StyleProperty, Resources["PlayBarOutlineToggleButtonStyle"]);
        Set(ConvertAudioButton, HeightProperty, S(48));
        Set(ConvertAudioButton, MinWidthProperty, S(48));
        Set(ConvertAudioButton, CornerRadiusProperty, new CornerRadius(S(24)));
        Set(ConvertAudioButton, PaddingProperty, hasConvertWords ? wordPadding : new Thickness(8, 0, 8, 0));
        Set(ConvertAudioText, VisibilityProperty, ShowWhen(hasConvertWords));
        Set(ConvertAudioIcon, VisibilityProperty, ShowWhen(!hasConvertWords));
    }

    [DynamicWindowsRuntimeCast(typeof(FontIcon))]
    private void SetIconSize(object? content, double size)
    {
        if (content is FontIcon icon) Set(icon, FontIcon.FontSizeProperty, size);
    }

    /// <summary>Changes a property for the Expressive bar, and remembers the Standard bar's value the first time.</summary>
    private void Set(DependencyObject target, DependencyProperty property, object value)
    {
        if (!_standardValues.ContainsKey((target, property)))
        {
            // Unset is remembered as unset, so the Standard style decides again later. Otherwise the base value, as a
            // visual state for a narrow window may be holding the property now.
            object local = target.ReadLocalValue(property);
            _standardValues[(target, property)] = local == DependencyProperty.UnsetValue ? local : target.GetAnimationBaseValue(property);
        }

        target.SetValue(property, value);
    }

    private static Visibility ShowWhen(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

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

    private void Clip_OnPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        UpdateClipReadout();
        UpdateBar();
    }

    /// <summary>Fills the readout: the marked range with its times in bold, or why the file can't be clipped.</summary>
    private void UpdateClipReadout()
    {
        AutomationProperties.SetName(MarkInButton, MarkName(Strings.Resources.ClipMarkIn, Clip.MarkIn));
        LimitedAudioText.Text = Clip.LimitedAudio is { } codec ? Strings.Resources.ClipLimitedAudio(codec) : string.Empty;
        AutomationProperties.SetHelpText(ConvertAudioButton, LimitedAudioText.Text);
        AutomationProperties.SetHelpText(SaveClipButton, Clip.HasSeparateSubtitles ? Strings.Resources.ClipSeparateSubtitles : string.Empty);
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

    private void AdaptiveControlStates_OnCurrentStateChanged(object sender, VisualStateChangedEventArgs e)
    {
        if (e.NewState?.Name == nameof(AdaptiveHidden)) MotionHelper.SkipIfStill(AdaptiveHiddenEntrance);
    }
}
