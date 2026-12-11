using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using CommunityToolkit.WinUI;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Media.Core;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class ChapterProgressBar : UserControl
{
    public static readonly DependencyProperty ChaptersProperty = DependencyProperty.Register(
        nameof(Chapters),
        typeof(IReadOnlyCollection<ChapterCue>),
        typeof(ChapterProgressBar),
        new PropertyMetadata(null, OnChaptersChanged));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value),
        typeof(double),
        typeof(ChapterProgressBar),
        new PropertyMetadata(0d, OnValueChanged));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum),
        typeof(double),
        typeof(ChapterProgressBar),
        new PropertyMetadata(0d, OnMaximumChanged));

    public static readonly DependencyProperty ChapterIndexProperty = DependencyProperty.Register(
        nameof(ChapterIndex),
        typeof(int),
        typeof(ChapterProgressBar),
        new PropertyMetadata(-1));

    public IReadOnlyCollection<ChapterCue>? Chapters
    {
        get => (IReadOnlyCollection<ChapterCue>?)GetValue(ChaptersProperty);
        set => SetValue(ChaptersProperty, value);
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public int ChapterIndex
    {
        get => (int)GetValue(ChapterIndexProperty);
        private set => SetValue(ChapterIndexProperty, value);
    }

    private ObservableCollection<ChapterViewModel> ProgressItems { get; }

    private readonly DispatcherQueueTimer _chaptersUpdateTimer;
    private readonly double _chapterSpacing;
    private readonly ILogger<ChapterProgressBar> _logger;
    private double _lastWidth = -1;

    public ChapterProgressBar()
    {
        _logger = DefaultLogging.CreateLogger<ChapterProgressBar>();
        _chaptersUpdateTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        ProgressItems = new ObservableCollection<ChapterViewModel>();
        this.InitializeComponent();
        SizeChanged += OnSizeChanged;

        _chapterSpacing = (double)Resources["ChaptersSpacing"];
    }

    private static void OnChaptersChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ChapterProgressBar view = (ChapterProgressBar)d;
        if (e.OldValue is INotifyCollectionChanged oldObservable)
        {
            oldObservable.CollectionChanged -= view.ChaptersOnCollectionChanged;
        }

        if (e.NewValue is INotifyCollectionChanged newObservable)
        {
            newObservable.CollectionChanged += view.ChaptersOnCollectionChanged;
        }

        view.PopulateProgressItems();
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ChapterProgressBar view = (ChapterProgressBar)d;
        view.UpdateProgress();
    }

    private static void OnMaximumChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ChapterProgressBar view = (ChapterProgressBar)d;
        if (view.ProgressItems.Count == 1)
        {
            if (view.ProgressItems[0].Width == 0)
            {
                double width = Math.Floor(view.ActualWidth);
                view._lastWidth = width;
                view.ProgressItems[0].Width = width;
            }

            view.ProgressItems[0].Maximum = (double)e.NewValue;
        }
        else if (view.ProgressItems.Count > 1)
        {
            view.PopulateProgressItems();
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double newWidth = Math.Floor(e.NewSize.Width);
        if (double.IsNaN(newWidth) || newWidth < 0 || Math.Abs(newWidth - _lastWidth) < 0.5)
        {
            return;
        }

        _lastWidth = newWidth;
        UpdateItemWidths(newWidth);
    }

    private void ChaptersOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _chaptersUpdateTimer.Debounce(PopulateProgressItems, TimeSpan.FromMilliseconds(100));
    }

    private void UpdateProgress()
    {
        if (ProgressItems.Count == 0)
        {
            return;
        }

        if (ProgressItems.Count == 1)
        {
            ProgressItems[0].Value = Value;
            return;
        }

        // One easy way to handle progress update is to loop the progress items
        // and update the Value property. However, it invokes UI update on every
        // progress item, on every value change, which is expensive.
        // So we do all the logic below just to update 1 item at a time.

        int activeIndex = ChapterIndex;

        // Find the chapter to change value to minimize UI update
        if (activeIndex == -1 ||
            activeIndex >= ProgressItems.Count ||
            ProgressItems[activeIndex].Maximum < Value ||
            ProgressItems[activeIndex].Minimum > Value)
        {
            if (Value > Maximum)
            {
                activeIndex = -1;
            }
            else
            {
                for (int i = 0; i < ProgressItems.Count; i++)
                {
                    if (Value <= ProgressItems[i].Maximum)
                    {
                        activeIndex = i;
                        break;
                    }
                }
            }
        }

        // Actually update the chapter progress
        if (activeIndex != ChapterIndex)
        {
            // activeIndex == -1 when Value > total duration of all chapters
            if (activeIndex == -1 || ChapterIndex == -1)
            {
                foreach (ChapterViewModel item in ProgressItems)
                {
                    item.Value = Value;
                }
            }
            else
            {
                int from = Math.Min(activeIndex, ChapterIndex);
                int to = Math.Max(activeIndex, ChapterIndex);
                for (int i = from; i <= to; i++)
                {
                    ProgressItems[i].Value = Value;
                }
            }

            ChapterIndex = activeIndex;
        }
        else if (activeIndex >= 0)
        {
            ProgressItems[activeIndex].Value = Value;
        }
    }

    private void PopulateProgressItems()
    {
        ProgressItems.Clear();
        if (Chapters?.Count > 0 && Maximum > 0)
        {
            ChapterIndex = -1;
            var maxTime = TimeSpan.FromMilliseconds(Maximum);
            var validChapters = ChapterHelper.Sanitize(Chapters, maxTime);

            if (validChapters.Count > 0)
            {
                var lastChapterEndTime = TimeSpan.Zero;
                for (int i = 0; i < validChapters.Count; i++)
                {
                    ChapterCue cue = validChapters[i];
                    var gap = cue.StartTime - lastChapterEndTime;
                    if (gap > TimeSpan.FromMilliseconds(500))
                    {
                        // If there is a gap between chapters, we need to add a dummy chapter
                        ChapterViewModel gapChapter = new()
                        {
                            Minimum = lastChapterEndTime.TotalMilliseconds,
                            Maximum = cue.StartTime.TotalMilliseconds,
                        };

                        ProgressItems.Add(gapChapter);
                    }

                    lastChapterEndTime = cue.StartTime + cue.Duration;
                    var startTime = cue.StartTime.TotalMilliseconds;
                    var endTime = lastChapterEndTime.TotalMilliseconds;
                    ChapterViewModel chapter = new()
                    {
                        Minimum = startTime,
                        Maximum = endTime,
                    };

                    ProgressItems.Add(chapter);
                }

                // Check if the last chapter end time matches the media length
                if (Maximum - lastChapterEndTime.TotalMilliseconds > 500)
                {
                    // If not, we need to add a dummy chapter to fill the gap
                    ChapterViewModel gapChapter = new()
                    {
                        Minimum = lastChapterEndTime.TotalMilliseconds,
                        Maximum = Maximum,
                    };

                    ProgressItems.Add(gapChapter);
                    _logger.LogWarning("Chapter duration does not match the media length.");
                }

                // Update the width of each chapter
                double width = Math.Floor(ActualWidth);
                _lastWidth = width;
                UpdateItemWidths(width);

                return;
            }
        }

        ChapterIndex = 0;
        double fallbackWidth = Math.Floor(ActualWidth);
        _lastWidth = fallbackWidth;
        ProgressItems.Add(new ChapterViewModel
        {
            Maximum = Maximum,
            Width = fallbackWidth
        });
    }

    private void UpdateItemWidths(double totalWidth)
    {
        if (ProgressItems.Count == 1)
        {
            ProgressItems[0].Width = totalWidth;
            return;
        }

        if (ProgressItems.Count == 0 || Maximum <= 0)
        {
            return;
        }

        const int AlignmentAdjustment = 1; // Tested value to make the items aligned visually
        double totalChapterSpacing = _chapterSpacing * (ProgressItems.Count - 1);
        double availableWidth = totalWidth - totalChapterSpacing - AlignmentAdjustment;
        if (availableWidth <= 0)
        {
            foreach (ChapterViewModel item in ProgressItems)
            {
                item.Width = 0;
            }

            return;
        }

        // Round cumulative chapter end boundaries instead of flooring each segment independently
        // so integer DIP rounding errors do not accumulate and drift left on videos with many chapters.
        double previousRight = 0;
        foreach (ChapterViewModel item in ProgressItems)
        {
            double normalizedEnd = Math.Clamp(item.Maximum / Maximum, 0, 1);
            double targetRight = Math.Round(normalizedEnd * availableWidth);
            double itemWidth = Math.Max(0, targetRight - previousRight);
            item.Width = itemWidth;
            previousRight += itemWidth;
        }
    }
}
