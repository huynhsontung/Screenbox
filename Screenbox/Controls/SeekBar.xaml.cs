using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Numerics;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.WinUI;
using Screenbox.Core;
using Screenbox.Core.Helpers;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Input;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class SeekBar : UserControl
{
    public static readonly DependencyProperty ProgressOnlyProperty = DependencyProperty.Register(
        nameof(ProgressOnly),
        typeof(bool),
        typeof(SeekBar),
        new PropertyMetadata(false));

    public bool ProgressOnly
    {
        get => (bool)GetValue(ProgressOnlyProperty);
        set => SetValue(ProgressOnlyProperty, value);
    }

    internal SeekBarViewModel ViewModel => (SeekBarViewModel)DataContext;
    private readonly DispatcherQueueTimer _previewToolTipTimer;
    private Thumb? _seekBarThumb;

    private readonly ToolTip _previewToolTip;
    private readonly ValueTween _ripple;
    private bool _isExpressive;
    private double _drawnHandle;

    public SeekBar()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<SeekBarViewModel>();
        RegisterSeekBarPointerHandlers();
        DispatcherQueue dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _previewToolTipTimer = dispatcherQueue.CreateTimer();
        _previewToolTip = new ToolTip { Padding = new Thickness(8, 3, 8, 5), FontSize = 15, VerticalOffset = 13 };

        _ripple = new ValueTween(_ => DrawTrack());
        ViewModel.PropertyChanged += ViewModelOnPropertyChanged;
        SeekBarSlider.ValueChanged += (_, _) =>
        {
            // The position changes several times a second, which is rarely far enough to see.
            if (Math.Abs(GetHandlePosition() - _drawnHandle) >= 0.5) DrawTrack();
        };
    }

    private void ViewModelOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.ShouldShowPreview) && !ViewModel.ShouldShowPreview)
        {
            ResetPreviewToolTip();
        }
        else if (e.PropertyName is nameof(ViewModel.Chapters) or nameof(ViewModel.Length))
        {
            DrawTrack();
        }
    }

    /// <summary>Swaps between the Standard track and the Expressive one.</summary>
    /// <param name="isExpressive">Whether to draw the Expressive track.</param>
    /// <param name="isPlaying">Whether the played part ripples.</param>
    /// <param name="isClipping">Whether a clip is being marked, which keeps the line flat and the handle light.</param>
    internal void SetExpressive(bool isExpressive, bool isPlaying, bool isClipping)
    {
        bool isSwap = isExpressive != _isExpressive;
        _isExpressive = isExpressive;
        if (isSwap)
        {
            // Hidden rather than collapsed, so it keeps its width and its chapters are right when it comes back.
            PlayerProgressBar.Opacity = isExpressive ? 0 : 1;
            ExpressiveTrack.Visibility = isExpressive ? Visibility.Visible : Visibility.Collapsed;
            Margin = isExpressive ? new Thickness(8, 0, 8, 4) : new Thickness(12, 0, 12, 0);
            UpdateSlider();
        }

        if (!isExpressive) return;
        ClippingTrackHandle.Visibility = isClipping ? Visibility.Visible : Visibility.Collapsed;
        _ripple.MoveTo(isPlaying && !isClipping ? SeekTrackGeometry.RippleAmplitude : 0, !isSwap);
        DrawTrack();
    }

    /// <summary>
    /// Hides the slider's thumb under the Expressive handle, and lets the slider reach half a thumb past each end, so the
    /// handle sits exactly where the pointer presses.
    /// </summary>
    private void UpdateSlider()
    {
        if (_seekBarThumb is null) return;
        _seekBarThumb.Opacity = _isExpressive ? 0 : 1;
        double reach = _isExpressive ? -_seekBarThumb.Width / 2 : 0;
        SeekBarSlider.Margin = new Thickness(reach, 0, reach, 0);
    }

    private void ExpressiveTrack_OnSizeChanged(object sender, SizeChangedEventArgs e) => DrawTrack();

    private double GetHandlePosition() =>
        ViewModel.Length > 0 ? Math.Clamp(SeekBarSlider.Value / ViewModel.Length, 0, 1) * ExpressiveTrack.ActualWidth : 0;

    private void DrawTrack()
    {
        double width = ExpressiveTrack.ActualWidth;
        if (!_isExpressive || !(width > 0)) return;

        double middle = ExpressiveTrack.Height / 2;
        double length = ViewModel.Length;
        bool hasLength = length > 0;
        double handle = _drawnHandle = GetHandlePosition();
        double playedEnd = hasLength ? handle - SeekTrackGeometry.HandleGap : 0;
        double restStart = hasLength ? handle + SeekTrackGeometry.HandleGap : 0;

        PathGeometry played = new();
        PathGeometry rest = new();
        IEnumerable<double> chapterStarts = hasLength
            ? ViewModel.Chapters.Select(chapter => chapter.StartTime.TotalMilliseconds / length)
            : [];
        foreach ((double start, double end) in SeekTrackGeometry.GetSegments(chapterStarts, width))
        {
            AddLine(played, SeekTrackGeometry.GetLine(start, Math.Min(end, playedEnd), middle, _ripple.Value, PlayedPath.StrokeThickness / 2));
            AddLine(rest, SeekTrackGeometry.GetLine(Math.Max(start, restStart), end, middle, 0, RestPath.StrokeThickness / 2));
        }

        PlayedPath.Data = played;
        RestPath.Data = rest;
        TrackHandle.Visibility = hasLength ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetLeft(TrackHandle, handle - (TrackHandle.Width / 2));
        Canvas.SetLeft(ClippingTrackHandle, handle - (ClippingTrackHandle.Width / 2));
    }

    private static void AddLine(PathGeometry geometry, List<Point> points)
    {
        if (points.Count == 0) return;
        PolyLineSegment line = new();
        foreach (Point point in points.Skip(1))
        {
            line.Points.Add(point);
        }

        PathFigure figure = new() { StartPoint = points[0], IsClosed = false, IsFilled = false };
        figure.Segments.Add(line);
        geometry.Figures.Add(figure);
    }

    private void RegisterSeekBarPointerHandlers()
    {
        SeekBarSlider.AddHandler(PointerPressedEvent, (PointerEventHandler)PointerPressedEventHandler, true);
        SeekBarSlider.AddHandler(PointerReleasedEvent, (PointerEventHandler)PointerReleasedEventHandler, true);
        SeekBarSlider.AddHandler(PointerCanceledEvent, (PointerEventHandler)PointerReleasedEventHandler, true);
        SeekBarSlider.AddHandler(PointerMovedEvent, (PointerEventHandler)PointerMovedEventHandler, true);
    }

    private void PointerReleasedEventHandler(object sender, PointerRoutedEventArgs e)
    {
        ViewModel.OnSeekBarPointerEvent(false);
    }

    private void PointerPressedEventHandler(object sender, PointerRoutedEventArgs e)
    {
        ViewModel.OnSeekBarPointerEvent(true);
    }

    private void PointerMovedEventHandler(object s, PointerRoutedEventArgs e)
    {
        PointerPoint pointerPoint = e.GetCurrentPoint(SeekBarSlider);
        UpdatePreviewTime(pointerPoint);
        double halfWidth = SeekBarSlider.ActualWidth / 2;
        _previewToolTip.Translation = new Vector3((float)(-halfWidth + pointerPoint.Position.X), 0, 0);
        if (!ViewModel.ShouldShowPreview || !_previewToolTip.IsOpen) return;
        _previewToolTipTimer.Stop();
        _previewToolTip.IsOpen = true;
    }

    [DynamicWindowsRuntimeCast(typeof(ToolTip))]
    private void SeekBarSlider_OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (ToolTipService.GetToolTip(SeekBarSlider) is not ToolTip)
        {
            ToolTipService.SetToolTip(SeekBarSlider, _previewToolTip);
        }

        ViewModel.ShouldShowPreview = true;
        _previewToolTipTimer.Debounce(() => _previewToolTip.IsOpen = true, TimeSpan.FromMilliseconds(100));
    }

    private void SeekBarSlider_OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        ViewModel.ShouldShowPreview = false;
        _previewToolTipTimer.Stop();
        _previewToolTip.IsOpen = false;
        ToolTipService.SetToolTip(SeekBarSlider, null);
    }

    private void SeekBarSlider_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _previewToolTip.PlacementRect = new Rect(new Point(0, 0), e.NewSize);
    }

    private void SeekBarSlider_OnLoaded(object sender, RoutedEventArgs e)
    {
        _seekBarThumb = SeekBarSlider.FindDescendant<Thumb>();
        if (_seekBarThumb != null)
        {
            // When Thumb is pressed, it hijacks pointer events until it's released
            _seekBarThumb.PointerReleased += SeekBarThumb_PointerReleased;
            UpdateSlider();
        }
    }

    private void SeekBarThumb_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        var position = e.GetCurrentPoint(SeekBarSlider).Position;
        bool inBound = position.X >= 0 && position.X <= SeekBarSlider.ActualWidth &&
                       position.Y >= 0 && position.Y <= SeekBarSlider.ActualHeight;
        if (!inBound)
        {
            SeekBarSlider_OnPointerExited(sender, e);
        }
    }

    [DynamicWindowsRuntimeCast(typeof(UIElement))]
    private void SeekBarSlider_OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (e.IsGenerated) return;
        PointerPoint pointer = e.GetCurrentPoint((UIElement)sender);
        int mouseWheelDelta = pointer.Properties.MouseWheelDelta;
        ViewModel.OnSeekBarPointerWheelChanged(mouseWheelDelta, e.KeyModifiers);
    }

    private void ResetPreviewToolTip()
    {
        _previewToolTipTimer.Stop();
        _previewToolTip.IsOpen = false;
    }

    private void UpdatePreviewTime(PointerPoint pointerPoint)
    {
        double pointerOffset = pointerPoint.Position.X;
        double pointerOffsetRelative = pointerOffset / SeekBarSlider.ActualWidth; // have not accounted for padding
        double thumbOffset = 0;
        if (_seekBarThumb != null)
        {
            double thumbWidth = _seekBarThumb.ActualWidth;
            thumbOffset = thumbWidth * (pointerOffsetRelative - 0.5);
        }

        double normalizedPosition = (pointerOffset + thumbOffset) / SeekBarSlider.ActualWidth;
        ViewModel.UpdatePreviewTime(normalizedPosition);
        _previewToolTip.Content = Humanizer.ToDuration(ViewModel.PreviewTime);
    }
}
