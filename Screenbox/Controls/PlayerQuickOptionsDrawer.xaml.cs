using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Commands;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.ViewModels;
using Screenbox.Dialogs;
using Windows.Media.Core;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace Screenbox.Controls;

/// <summary>
/// 10-foot gamepad-friendly overlay drawer replacing nested flyouts and text inputs in player OSD mode.
/// </summary>
public sealed partial class PlayerQuickOptionsDrawer : UserControl
{
    internal const double Speed025 = 0.25;
    internal const double Speed050 = 0.5;
    internal const double Speed075 = 0.75;
    internal const double Speed100 = 1.0;
    internal const double Speed125 = 1.25;
    internal const double Speed150 = 1.5;
    internal const double Speed175 = 1.75;
    internal const double Speed200 = 2.0;
    internal const double Speed400 = 4.0;
    internal const double SpeedStepNegative = -0.25;
    internal const double SpeedStepPositive = 0.25;
    internal const double TimingOffsetStepNegative = -50.0;
    internal const double TimingOffsetStepPositive = 50.0;

    private readonly DispatcherQueue _dispatcherQueue;
    private CompositeTrackPickerViewModel? _trackPicker;
    private SeekBarViewModel? _seekBar;
    private PlayerControlsViewModel? _playerControls;
    private WeakReference<Control>? _previousFocusedControl;
    private bool _isSyncingTrackSelection;
    private bool _isCastDiscovering;

    public event EventHandler? CloseRequested;

    internal PlayerQuickOptionsViewModel ViewModel => (PlayerQuickOptionsViewModel)DataContext;

    internal CommonViewModel Common { get; }

    internal CastControlViewModel CastViewModel { get; }

    internal CompositeTrackPickerViewModel? TrackPicker => _trackPicker;

    internal SeekBarViewModel? SeekBar => _seekBar;

    public ObservableCollection<string> VideoDisplayList { get; } = new();

    public ObservableCollection<string> AudioDisplayList { get; } = new();

    public ObservableCollection<string> SubtitleDisplayList { get; } = new();

    public PlayerQuickOptionsDrawer()
    {
        this.InitializeComponent();
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        DataContext = Ioc.Default.GetRequiredService<PlayerQuickOptionsViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        CastViewModel = Ioc.Default.GetRequiredService<CastControlViewModel>();
        ViewModel.PropertyChanged += ViewModel_OnPropertyChanged;
    }

    internal void Initialize(
        CompositeTrackPickerViewModel trackPicker,
        SeekBarViewModel seekBar,
        PlayerControlsViewModel playerControls)
    {
        if (_trackPicker is not null)
        {
            _trackPicker.PropertyChanged -= TrackPicker_OnPropertyChanged;
        }

        _trackPicker = trackPicker;
        _seekBar = seekBar;
        _playerControls = playerControls;
        _trackPicker.PropertyChanged += TrackPicker_OnPropertyChanged;

        Bindings.Update();
    }

    public void Open(Control? triggerControl, QuickOptionsSection? section = null)
    {
        _previousFocusedControl = triggerControl is not null ? new WeakReference<Control>(triggerControl) : null;
        _trackPicker?.OnFlyoutOpening();
        SyncTrackDisplayListsAndSelection();

        ViewModel.Open(section);
        Visibility = Visibility.Visible;
        UpdateCastDiscoveryState();
        FocusActiveSectionControl();
    }

    public void Close(bool restoreFocus = true)
    {
        StopCastDiscovery();
        _trackPicker?.OnFlyoutClosed();
        ViewModel.Close();
        Visibility = Visibility.Collapsed;

        if (!restoreFocus)
        {
            return;
        }

        WeakReference<Control>? targetRef = _previousFocusedControl;
        _previousFocusedControl = null;

        _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (targetRef is not null &&
                targetRef.TryGetTarget(out Control? target) &&
                target.IsLoaded &&
                target.IsEnabled &&
                target.Visibility == Visibility.Visible &&
                target.Focus(FocusState.Programmatic))
            {
                return;
            }

            CloseRequested?.Invoke(this, EventArgs.Empty);
        });
    }

    public void SelectPreviousSection()
    {
        ViewModel.PreviousSectionCommand.Execute(null);
        FocusActiveSectionControl();
    }

    public void SelectNextSection()
    {
        ViewModel.NextSectionCommand.Execute(null);
        FocusActiveSectionControl();
    }

    public void FocusFirstElement()
    {
        FocusActiveSectionControl();
    }

    internal Control GetInitialFocusTarget()
    {
        Control candidate = ViewModel.ActiveSection switch
        {
            QuickOptionsSection.PlaybackSpeed => SpeedTabButton,
            QuickOptionsSection.AspectRatio => AspectTabButton.IsEnabled ? AspectTabButton : SpeedTabButton,
            QuickOptionsSection.AudioAndSubtitles => AudioSubtitlesTabButton,
            QuickOptionsSection.Chapters => ChaptersTabButton,
            QuickOptionsSection.Cast => CastTabButton.IsEnabled ? CastTabButton : SpeedTabButton,
            QuickOptionsSection.More => MoreTabButton,
            _ => SpeedTabButton,
        };

        return candidate.IsEnabled ? candidate : CloseDrawerButton;
    }

    private void FocusActiveSectionControl()
    {
        _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (Visibility != Visibility.Visible || !ViewModel.IsOpen)
            {
                return;
            }

            Control target = GetInitialFocusTarget();
            if (!target.Focus(FocusState.Programmatic))
            {
                CloseDrawerButton.Focus(FocusState.Programmatic);
            }
        });
    }

    private void ViewModel_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PlayerQuickOptionsViewModel.ActiveSection):
                UpdateCastDiscoveryState();
                break;
            case nameof(PlayerQuickOptionsViewModel.IsOpen):
                if (!ViewModel.IsOpen)
                {
                    StopCastDiscovery();
                    _trackPicker?.OnFlyoutClosed();
                    Visibility = Visibility.Collapsed;
                }

                break;
        }
    }

    private void TrackPicker_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CompositeTrackPickerViewModel.VideoTracks):
                RebuildVideoDisplayList();
                SyncTrackSelectionIndices();
                break;
            case nameof(CompositeTrackPickerViewModel.AudioTracks):
                RebuildAudioDisplayList();
                SyncTrackSelectionIndices();
                break;
            case nameof(CompositeTrackPickerViewModel.SubtitleTracks):
                RebuildSubtitleDisplayList();
                SyncTrackSelectionIndices();
                break;
            case nameof(CompositeTrackPickerViewModel.VideoTrackIndex):
            case nameof(CompositeTrackPickerViewModel.AudioTrackIndex):
            case nameof(CompositeTrackPickerViewModel.SubtitleTrackIndex):
                SyncTrackSelectionIndices();
                break;
        }
    }

    private void SyncTrackDisplayListsAndSelection()
    {
        RebuildVideoDisplayList();
        RebuildAudioDisplayList();
        RebuildSubtitleDisplayList();
        SyncTrackSelectionIndices();
    }

    private void RebuildVideoDisplayList()
    {
        if (_trackPicker is null)
        {
            return;
        }

        _isSyncingTrackSelection = true;
        try
        {
            var items = _trackPicker.VideoTracks.Select((label, index) => GetTrackDisplayName(label, index + 1)).ToList();
            VideoDisplayList.SyncItems(items);
        }
        finally
        {
            _isSyncingTrackSelection = false;
        }
    }

    private void RebuildAudioDisplayList()
    {
        if (_trackPicker is null)
        {
            return;
        }

        _isSyncingTrackSelection = true;
        try
        {
            var items = _trackPicker.AudioTracks.Select((label, index) => GetTrackDisplayName(label, index + 1)).ToList();
            AudioDisplayList.SyncItems(items);
        }
        finally
        {
            _isSyncingTrackSelection = false;
        }
    }

    private void RebuildSubtitleDisplayList()
    {
        if (_trackPicker is null)
        {
            return;
        }

        _isSyncingTrackSelection = true;
        try
        {
            var items = new List<string> { Strings.Resources.Disable };
            for (int i = 0; i < _trackPicker.SubtitleTracks.Count; i++)
            {
                items.Add(GetTrackDisplayName(_trackPicker.SubtitleTracks[i], i + 1));
            }

            SubtitleDisplayList.SyncItems(items);
        }
        finally
        {
            _isSyncingTrackSelection = false;
        }
    }

    private void SyncTrackSelectionIndices()
    {
        if (_trackPicker is null)
        {
            return;
        }

        _isSyncingTrackSelection = true;
        try
        {
            VideoTracksListView.SelectedIndex = _trackPicker.VideoTrackIndex >= 0 && _trackPicker.VideoTrackIndex < VideoDisplayList.Count
                ? _trackPicker.VideoTrackIndex
                : -1;
            AudioTracksListView.SelectedIndex = _trackPicker.AudioTrackIndex >= 0 && _trackPicker.AudioTrackIndex < AudioDisplayList.Count
                ? _trackPicker.AudioTrackIndex
                : -1;
            SubtitleTracksListView.SelectedIndex = _trackPicker.SubtitleTrackIndex >= 0 && _trackPicker.SubtitleTrackIndex < SubtitleDisplayList.Count
                ? _trackPicker.SubtitleTrackIndex
                : -1;
        }
        finally
        {
            _isSyncingTrackSelection = false;
        }
    }

    private void UpdateCastDiscoveryState()
    {
        if (ViewModel.IsOpen && ViewModel.ActiveSection == QuickOptionsSection.Cast)
        {
            if (!_isCastDiscovering)
            {
                _isCastDiscovering = true;
                CastViewModel.StartDiscovering();
            }
        }
        else
        {
            StopCastDiscovery();
        }
    }

    private void StopCastDiscovery()
    {
        if (_isCastDiscovering)
        {
            _isCastDiscovering = false;
            CastViewModel.StopDiscovering();
        }
    }

    private static string GetTrackDisplayName(string trackLabel, int oneBasedIndex) =>
        !string.IsNullOrEmpty(trackLabel)
            ? trackLabel
            : Strings.Resources.TrackIndex(oneBasedIndex);

    private void ScrimBorder_OnTapped(object sender, TappedRoutedEventArgs e)
    {
        Close();
        e.Handled = true;
    }

    private void CloseDrawerButton_OnClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void SpeedTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SelectSectionCommand.Execute(QuickOptionsSection.PlaybackSpeed);
    }

    private void AspectTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SelectSectionCommand.Execute(QuickOptionsSection.AspectRatio);
    }

    private void AudioSubtitlesTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SelectSectionCommand.Execute(QuickOptionsSection.AudioAndSubtitles);
    }

    private void ChaptersTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SelectSectionCommand.Execute(QuickOptionsSection.Chapters);
    }

    private void CastTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SelectSectionCommand.Execute(QuickOptionsSection.Cast);
    }

    private void MoreTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SelectSectionCommand.Execute(QuickOptionsSection.More);
    }

    private void VideoTracksListView_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingTrackSelection || _trackPicker is null || VideoTracksListView.SelectedIndex < 0)
        {
            return;
        }

        _trackPicker.VideoTrackIndex = VideoTracksListView.SelectedIndex;
    }

    private void AudioTracksListView_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingTrackSelection || _trackPicker is null || AudioTracksListView.SelectedIndex < 0)
        {
            return;
        }

        _trackPicker.AudioTrackIndex = AudioTracksListView.SelectedIndex;
    }

    private void SubtitleTracksListView_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingTrackSelection || _trackPicker is null || SubtitleTracksListView.SelectedIndex < 0)
        {
            return;
        }

        _trackPicker.SubtitleTrackIndex = SubtitleTracksListView.SelectedIndex;
    }

    [DynamicWindowsRuntimeCast(typeof(ChapterCue))]
    private void ChaptersListView_OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ChapterCue chapter)
        {
            _seekBar?.SeekToChapterCommand.Execute(chapter);
        }
    }

    private void SetPlaybackOptionsButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.PlayQueue.CurrentItem is not { } currentItem)
        {
            return;
        }

        var command = new SetPlaybackOptionsCommand
        {
            PlayCommand = _playerControls?.ResetMediaPlaybackCommand
        };
        command.Execute(currentItem);
    }

    private async void CreatePlaylistButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.PlayQueue.CurrentItem?.Media is not { } currentMedia)
        {
            return;
        }

        try
        {
            string? playlistName = await CreatePlaylistDialog.GetPlaylistNameAsync();
            if (string.IsNullOrWhiteSpace(playlistName))
            {
                return;
            }

            PlaylistViewModel playlist = Ioc.Default.GetRequiredService<PlaylistViewModel>();
            playlist.Name = playlistName!;
            playlist.Items.Add(new PlaylistItemViewModel(currentMedia));
            await playlist.SaveAsync();
            ViewModel.Playlists.Playlists.Insert(0, playlist);
            if (ViewModel.IsOpen && Visibility == Visibility.Visible)
            {
                ViewModel.Open(QuickOptionsSection.More);
            }
        }
        catch (Exception)
        {
            // Ignore dialog/storage cancellation errors.
        }
    }

    private void PlaylistsListView_OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PlaylistViewModel playlist && ViewModel.PlayQueue.CurrentItem?.Media is { } currentMedia)
        {
            MediaViewModel[] itemsToAdd = [currentMedia];
            if (playlist.AddItemsCommand.CanExecute(itemsToAdd))
            {
                playlist.AddItemsCommand.Execute(itemsToAdd);
            }
        }
    }

    private bool IsSectionSelected(QuickOptionsSection active, QuickOptionsSection target) => active == target;

    private Visibility GetSectionVisibility(QuickOptionsSection active, QuickOptionsSection target) =>
        active == target ? Visibility.Visible : Visibility.Collapsed;

    private bool IsAspectSelected(string selected, string candidate) =>
        string.Equals(selected, candidate, StringComparison.OrdinalIgnoreCase);

    private bool IsCastSectionEnabled(bool hasActiveItem, bool isCasting) => hasActiveItem || isCasting;

    private Visibility GetCountVisibility(int count) => count > 0 ? Visibility.Visible : Visibility.Collapsed;

    private Visibility GetEmptyCountVisibility(int count) => count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private Visibility GetEmptyChaptersVisibility(int count) => count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private Visibility GetInverseBoolVisibility(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    private string FormatPlaybackRate(double rate) => $"{rate:0.##} ×";

    private string FormatTimingOffset(double offset) => $"{offset:0} ms";
}
