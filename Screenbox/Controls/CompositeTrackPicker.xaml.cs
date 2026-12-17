using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class CompositeTrackPicker : UserControl
{
    public const double TimingOffsetMax = 3000d;
    public const double TimingOffsetMin = -3000d;
    public const double TimingOffsetStep = 50d;

    /// <summary>
    /// View-level subtitle track list that prepends a localized "Disable" entry to
    /// <see cref="CompositeTrackPickerViewModel.SubtitleTracks"/> and applies "Track N"
    /// fallback labels for unlabeled tracks. The subtitle ListView binds to this list.
    /// </summary>
    public ObservableCollection<TrackRow> SubtitleDisplayList { get; } = new();

    /// <summary>
    /// View-level audio track list with "Track N" fallback labels for unlabeled tracks.
    /// </summary>
    public ObservableCollection<TrackRow> AudioDisplayList { get; } = new();

    /// <summary>
    /// View-level video track list with "Track N" fallback labels for unlabeled tracks.
    /// </summary>
    public ObservableCollection<string> VideoDisplayList { get; } = new();

    internal CompositeTrackPickerViewModel ViewModel => (CompositeTrackPickerViewModel)DataContext;

    internal PlaybackSessionViewModel PlaybackSession { get; }

    /// <summary>The player's controls, set by <see cref="PlayerControls"/>, for the subtitle size slider.</summary>
    internal PlayerControlsViewModel? Controls { get; set; }

    public CompositeTrackPicker()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<CompositeTrackPickerViewModel>();
        PlaybackSession = Ioc.Default.GetRequiredService<PlaybackSessionViewModel>();

        ViewModel.PropertyChanged += ViewModel_OnPropertyChanged;

        // A middle-click makes a track the show's default. ListView marks pointer presses handled, so this asks to see them anyway.
        AudioTrackListView.AddHandler(PointerPressedEvent, new PointerEventHandler(TrackList_OnPointerPressed), true);
        SubtitleTrackListView.AddHandler(PointerPressedEvent, new PointerEventHandler(TrackList_OnPointerPressed), true);

        string timingOffset = Strings.Resources.TimingOffset.ToLowerInvariant();
        string decreaseTimingOffsetToolTip = Strings.Resources.DecreaseValue(timingOffset);
        string increaseTimingOffsetToolTip = Strings.Resources.IncreaseValue(timingOffset);

        ToolTipService.SetToolTip(DecreaseAudioTimingOffsetButton, decreaseTimingOffsetToolTip);
        ToolTipService.SetToolTip(IncreaseAudioTimingOffsetButton, increaseTimingOffsetToolTip);
        ToolTipService.SetToolTip(DecreaseSubtitleTimingOffsetButton, decreaseTimingOffsetToolTip);
        ToolTipService.SetToolTip(IncreaseSubtitleTimingOffsetButton, increaseTimingOffsetToolTip);
    }

    /// <summary>
    /// Almost every file has one video track, often named only "und" (language undetermined). A section with a single
    /// row offers no choice, so it shows only when there are two or more.
    /// </summary>
    public static Visibility VisibleWhenThereIsAChoice(int count) => count > 1 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Why the show's default could not be used for this episode, or empty.</summary>
    public static string GetWarningText(TrackPreference? missingAudio, TrackPreference? missingSubtitle, bool failed, string? showName)
    {
        string show = showName ?? string.Empty;
        if (failed) return Strings.Resources.TrackDefaultsFailed(show);

        List<string> lines = [];
        if (missingSubtitle is not null) lines.Add(Strings.Resources.NoSubtitlesForDefault(Describe(missingSubtitle), show));
        if (missingAudio is not null) lines.Add(Strings.Resources.NoAudioForDefault(Describe(missingAudio), show));
        return string.Join(Environment.NewLine, lines);

        static string Describe(TrackPreference preference) => preference.Language.Length > 0 ? preference.Language : preference.Label;
    }

    /// <summary>The Audio and captions button's name, with the reason for its "!" when it has one.</summary>
    public static string GetButtonName(string name, TrackPreference? missingAudio, TrackPreference? missingSubtitle, bool failed, string? showName)
    {
        string warning = GetWarningText(missingAudio, missingSubtitle, failed, showName);
        return warning.Length == 0 ? name : Strings.Resources.AudioAndCaptionWarning(warning);
    }


    private void AddSubtitleListViewFooterItem_OnTapped(object sender, TappedRoutedEventArgs e)
    {
        ViewModel.AddSubtitleCommand.Execute(null);
        e.Handled = true;
    }

    private void AddSubtitleListViewFooterItem_OnKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is not (VirtualKey.Enter or VirtualKey.Space or VirtualKey.GamepadA))
            return;

        ViewModel.AddSubtitleCommand.Execute(null);
        e.Handled = true;
    }

    private void DecreaseAudioTimingOffsetButton_OnClick(object sender, RoutedEventArgs e)
    {
        AdjustTimingOffset(isAudio: true, delta: -TimingOffsetStep, notificationSource: DecreaseAudioTimingOffsetButton);
    }

    private void IncreaseAudioTimingOffsetButton_OnClick(object sender, RoutedEventArgs e)
    {
        AdjustTimingOffset(isAudio: true, delta: TimingOffsetStep, notificationSource: IncreaseAudioTimingOffsetButton);
    }

    private void DecreaseSubtitleTimingOffsetButton_OnClick(object sender, RoutedEventArgs e)
    {
        AdjustTimingOffset(isAudio: false, delta: -TimingOffsetStep, notificationSource: DecreaseSubtitleTimingOffsetButton);
    }

    private void IncreaseSubtitleTimingOffsetButton_OnClick(object sender, RoutedEventArgs e)
    {
        AdjustTimingOffset(isAudio: false, delta: TimingOffsetStep, notificationSource: IncreaseSubtitleTimingOffsetButton);
    }

    /// <summary>
    /// Formats a track's display name, falling back to "Track N" when the label is empty or only "und", the code files
    /// carry for a language nobody set.
    /// </summary>
    private static string GetTrackDisplayName(string trackLabel, int oneBasedIndex) =>
        !string.IsNullOrEmpty(trackLabel) && !trackLabel.Equals("und", StringComparison.OrdinalIgnoreCase)
            ? trackLabel
            : Screenbox.Strings.Resources.TrackIndex(oneBasedIndex);

    private void RebuildSubtitleDisplayList()
    {
        // Index 0 = "Disable" in the display list (maps to VM SubtitleTrackIndex = -1)
        var newList = new List<TrackRow>();
        newList.Add(new TrackRow(Screenbox.Strings.Resources.Disable));
        for (int i = 0; i < ViewModel.SubtitleTracks.Count; i++)
        {
            newList.Add(new TrackRow(GetTrackDisplayName(ViewModel.SubtitleTracks[i], i + 1)));
        }

        // Avoid clearing and repopulating the existing ObservableCollection to prevent unexpected SelectedIndex change.
        SubtitleDisplayList.SyncItems(newList);
        UpdateDefaultNotes();
    }

    private void RebuildAudioDisplayList()
    {
        var newList = ViewModel.AudioTracks.Select((label, index) => new TrackRow(GetTrackDisplayName(label, index + 1))).ToList();

        // Avoid clearing and repopulating the existing ObservableCollection to prevent unexpected SelectedIndex change.
        AudioDisplayList.SyncItems(newList);
        UpdateDefaultNotes();
    }

    private void RebuildVideoDisplayList()
    {
        var newList = ViewModel.VideoTracks.Select((label, index) => GetTrackDisplayName(label, index + 1)).ToList();

        // Avoid clearing and repopulating the existing ObservableCollection to prevent unexpected SelectedIndex change.
        VideoDisplayList.SyncItems(newList);
    }

    private void ViewModel_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CompositeTrackPickerViewModel.SubtitleTracks):
                RebuildSubtitleDisplayList();
                break;
            case nameof(CompositeTrackPickerViewModel.AudioTracks):
                RebuildAudioDisplayList();
                break;
            case nameof(CompositeTrackPickerViewModel.VideoTracks):
                RebuildVideoDisplayList();
                break;
            case nameof(CompositeTrackPickerViewModel.ShowName):
            case nameof(CompositeTrackPickerViewModel.AudioDefaultIndex):
            case nameof(CompositeTrackPickerViewModel.SubtitleDefaultIndex):
                UpdateDefaultNotes();
                break;
        }
    }

    /// <summary>Puts "Default for" the show under the rows its defaults chose, and takes it off the others.</summary>
    private void UpdateDefaultNotes()
    {
        string? note = ViewModel.ShowName is { } show ? Strings.Resources.DefaultForShow(show) : null;
        for (int i = 0; i < AudioDisplayList.Count; i++)
        {
            AudioDisplayList[i].Note = i == ViewModel.AudioDefaultIndex ? note : null;
        }

        for (int i = 0; i < SubtitleDisplayList.Count; i++)
        {
            SubtitleDisplayList[i].Note = i == ViewModel.SubtitleDefaultIndex ? note : null;
        }
    }

    private async void TrackList_OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!e.GetCurrentPoint(null).Properties.IsMiddleButtonPressed || ViewModel.ShowName is null) return;
        if (sender is not ListView list || FindContainer(e.OriginalSource) is not { } container) return;

        int index = list.IndexFromContainer(container);
        if (index < 0) return;
        e.Handled = true;
        await ToggleDefaultAsync(list, index, container);
    }

    /// <summary>Right-click, Shift+F10 and the menu key: the same choice as a middle-click, for any mouse or none.</summary>
    private void TrackList_OnContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (ViewModel.ShowName is not { } show || sender is not ListView list) return;
        if (FindContainer(args.OriginalSource) is not { } container) return;

        int index = list.IndexFromContainer(container);
        if (index < 0) return;

        bool isDefault = index == (list == AudioTrackListView ? ViewModel.AudioDefaultIndex : ViewModel.SubtitleDefaultIndex);
        var item = new MenuFlyoutItem
        {
            Text = isDefault ? Strings.Resources.StopUsingForShow(show) : Strings.Resources.UseForEveryEpisode(show),
            Icon = new FontIcon { Glyph = isDefault ? "" : "" }
        };
        item.Click += async (_, _) => await ToggleDefaultAsync(list, index, container);

        var flyout = new MenuFlyout();
        flyout.Items.Add(item);
        if (args.TryGetPosition(container, out Point point)) flyout.ShowAt(container, point);
        else flyout.ShowAt(container);
        args.Handled = true;
    }

    private Task ToggleDefaultAsync(ListView list, int index, ListViewItem container) =>
        ViewModel.ToggleShowDefaultAsync(list == AudioTrackListView ? TrackKind.Audio : TrackKind.Subtitle, index,
            (container.Content as TrackRow)?.Label ?? string.Empty);

    private static ListViewItem? FindContainer(object? source)
    {
        for (DependencyObject? element = source as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is ListViewItem container) return container;
        }

        return null;
    }

    private void AdjustTimingOffset(bool isAudio, double delta, FrameworkElement notificationSource)
    {
        double currentValue = isAudio
            ? PlaybackSession.AudioTimingOffset
            : PlaybackSession.SubtitleTimingOffset;
        double newValue = Math.Clamp(currentValue + delta, TimingOffsetMin, TimingOffsetMax);

        if (isAudio)
        {
            PlaybackSession.AudioTimingOffset = newValue;
        }
        else
        {
            PlaybackSession.SubtitleTimingOffset = newValue;
        }

        string trackType = isAudio ? "Audio" : "Subtitle";
        string direction = delta > 0 ? "Increased" : "Decreased";

        var peer = FrameworkElementAutomationPeer.FromElement(notificationSource)
            ?? FrameworkElementAutomationPeer.CreatePeerForElement(notificationSource);

        peer.RaiseNotificationEvent(
            AutomationNotificationKind.ActionCompleted,
            AutomationNotificationProcessing.CurrentThenMostRecent,
            $"{Strings.Resources.TimingOffset}: {newValue:0} ms",
            $"{trackType}TimingOffset{direction}Notification");
    }

    private bool IsTrackPickerDisplayMode(TrackPickerDisplayMode current, TrackPickerDisplayMode target)
    {
        return current == target;
    }

    private void DisplayModeStates_OnCurrentStateChanged(object sender, VisualStateChangedEventArgs e)
    {
        if (e.NewState?.Name == nameof(AudioOptionsVisible)) MotionHelper.SkipIfStill(AudioOptionsEntrance);
        else if (e.NewState?.Name == nameof(SubtitleOptionsVisible)) MotionHelper.SkipIfStill(SubtitleOptionsEntrance);
    }
}
