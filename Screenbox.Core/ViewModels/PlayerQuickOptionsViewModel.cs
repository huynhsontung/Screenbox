using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Windows.Foundation;
using Windows.Media;
using Windows.System;

namespace Screenbox.Core.ViewModels;

/// <summary>
/// Manages state and actions for the 10-foot player quick options drawer.
/// </summary>
public sealed partial class PlayerQuickOptionsViewModel : ObservableRecipient,
    IRecipient<PropertyChangedMessage<IMediaPlayer?>>,
    IRecipient<ChangeAspectRatioMessage>,
    IRecipient<SettingChangedMessage<PlayerSettingsContext, bool>>,
    IRecipient<TenFootModeChangedMessage>,
    IRecipient<PlayerQuickOptionsVisibilityChangedMessage>
{
    public const double TimingOffsetMin = -3000d;
    public const double TimingOffsetMax = 3000d;
    public const double SpeedMin = 0.25d;
    public const double SpeedMax = 4.0d;

    private const double FloatMachineEpsilon = 1.1920929E-07;

    private static readonly QuickOptionsSection[] SectionOrder =
    [
        QuickOptionsSection.PlaybackSpeed,
        QuickOptionsSection.AspectRatio,
        QuickOptionsSection.AudioAndSubtitles,
        QuickOptionsSection.Chapters,
        QuickOptionsSection.Cast,
        QuickOptionsSection.More,
    ];

    private readonly PlayerContext _playerContext;
    private readonly PlayerSettingsContext _playerSettings;
    private readonly GeneralSettingsContext _generalSettings;
    private readonly IPlatformInfoService _platformInfo;
    private readonly DispatcherQueue _dispatcherQueue;

    public PlayQueueContext PlayQueue { get; }

    public PlaybackSessionViewModel PlaybackSession { get; }

    public PlaylistsContext Playlists { get; }

    public bool ShowDesktopOnlyActions => !_platformInfo.IsXbox;

    [ObservableProperty]
    public partial IReadOnlyList<double> SpeedPresets { get; set; } =
        Array.AsReadOnly([0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0, 4.0]);

    [ObservableProperty]
    public partial IReadOnlyList<string> AspectRatioPresets { get; set; } =
        Array.AsReadOnly(["Fit", "Fill", "16:9", "4:3", "21:9", "1.85:1", "1:1"]);

    [ObservableProperty]
    public partial IReadOnlyList<PlaylistViewModel> PlaylistSnapshots { get; set; } =
        Array.AsReadOnly(Array.Empty<PlaylistViewModel>());

    [ObservableProperty] public partial bool IsOpen { get; set; }
    [ObservableProperty] public partial QuickOptionsSection ActiveSection { get; set; } = QuickOptionsSection.PlaybackSpeed;
    [ObservableProperty] public partial string SelectedAspectRatio { get; set; } = "Fit";
    [ObservableProperty] public partial bool HasActiveItem { get; set; }
    [ObservableProperty] public partial bool HasVideo { get; set; }
    [ObservableProperty] public partial bool ShowChapters { get; set; }
    [ObservableProperty] public partial bool IsAdvancedModeActive { get; set; }
    [ObservableProperty] public partial bool IsTenFootEnabled { get; set; }

    private IMediaPlayer? MediaPlayer => _playerContext.MediaPlayer;

    public PlayerQuickOptionsViewModel(
        PlayerContext playerContext,
        PlayQueueContext playQueue,
        PlaybackSessionViewModel playbackSession,
        PlayerSettingsContext playerSettings,
        GeneralSettingsContext generalSettings,
        PlaylistsContext playlistsContext,
        IPlatformInfoService platformInfo)
    {
        _playerContext = playerContext;
        PlayQueue = playQueue;
        PlaybackSession = playbackSession;
        _playerSettings = playerSettings;
        _generalSettings = generalSettings;
        Playlists = playlistsContext;
        _platformInfo = platformInfo;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        HasActiveItem = PlayQueue.CurrentItem is not null;
        HasVideo = MediaPlayer?.NaturalVideoHeight > 0;
        ShowChapters = _playerSettings.ShowChapters;
        IsAdvancedModeActive = _playerSettings.AdvancedMode;
        IsTenFootEnabled = _generalSettings.UseTenFootUi;
        RefreshPlaylistSnapshots();

        PlayQueue.PropertyChanged += PlayQueue_OnPropertyChanged;
        Playlists.Playlists.CollectionChanged += Playlists_OnCollectionChanged;
        if (MediaPlayer is not null)
        {
            MediaPlayer.NaturalVideoSizeChanged += MediaPlayer_OnNaturalVideoSizeChanged;
        }

        Messenger.Register<PropertyChangedMessage<IMediaPlayer?>>(this);
        Messenger.Register<ChangeAspectRatioMessage>(this);
        Messenger.Register<SettingChangedMessage<PlayerSettingsContext, bool>>(this);
        Messenger.Register<TenFootModeChangedMessage>(this);
        Messenger.Register<PlayerQuickOptionsVisibilityChangedMessage>(this);
    }

    public static bool IsSpeedClose(double a, double b) => Math.Abs(a - b) <= FloatMachineEpsilon;

    public void Open(QuickOptionsSection? section = null)
    {
        if (section.HasValue)
        {
            ActiveSection = section.Value;
        }

        RefreshPlaylistSnapshots();
        HasActiveItem = PlayQueue.CurrentItem is not null;
        HasVideo = MediaPlayer?.NaturalVideoHeight > 0;

        if (!IsOpen)
        {
            IsOpen = true;
            Messenger.Send(new PlayerQuickOptionsVisibilityChangedMessage(true));
        }
    }

    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        Messenger.Send(new PlayerQuickOptionsVisibilityChangedMessage(false));
    }

    public void Receive(PropertyChangedMessage<IMediaPlayer?> message)
    {
        if (message.Sender is not PlayerContext)
        {
            return;
        }

        if (message.OldValue is { } oldPlayer)
        {
            oldPlayer.NaturalVideoSizeChanged -= MediaPlayer_OnNaturalVideoSizeChanged;
        }

        if (MediaPlayer is not null)
        {
            MediaPlayer.NaturalVideoSizeChanged += MediaPlayer_OnNaturalVideoSizeChanged;
        }

        HasVideo = MediaPlayer?.NaturalVideoHeight > 0;
    }

    public void Receive(ChangeAspectRatioMessage message)
    {
        SelectedAspectRatio = AspectRatioHelper.Format(message.Value);
    }

    public void Receive(SettingChangedMessage<PlayerSettingsContext, bool> message)
    {
        if (message.PropertyName == nameof(PlayerSettingsContext.ShowChapters))
        {
            ShowChapters = message.NewValue;
        }
        else if (message.PropertyName == nameof(PlayerSettingsContext.AdvancedMode))
        {
            IsAdvancedModeActive = message.NewValue;
        }
    }

    public void Receive(TenFootModeChangedMessage message)
    {
        IsTenFootEnabled = message.IsTenFootEnabled;
    }

    public void Receive(PlayerQuickOptionsVisibilityChangedMessage message)
    {
        if (!message.IsOpen && IsOpen)
        {
            IsOpen = false;
        }
    }

    [RelayCommand]
    private void SelectSection(QuickOptionsSection section)
    {
        ActiveSection = section;
    }

    [RelayCommand]
    private void PreviousSection()
    {
        int currentIndex = Array.IndexOf(SectionOrder, ActiveSection);
        int previousIndex = currentIndex <= 0 ? SectionOrder.Length - 1 : currentIndex - 1;
        ActiveSection = SectionOrder[previousIndex];
    }

    [RelayCommand]
    private void NextSection()
    {
        int currentIndex = Array.IndexOf(SectionOrder, ActiveSection);
        int nextIndex = currentIndex < 0 ? 0 : (currentIndex + 1) % SectionOrder.Length;
        ActiveSection = SectionOrder[nextIndex];
    }

    [RelayCommand]
    private void SelectSpeed(double rate)
    {
        if (!double.IsFinite(rate))
        {
            return;
        }

        double clamped = Math.Clamp(rate, SpeedMin, SpeedMax);
        double previous = PlaybackSession.PlaybackRate;
        PlaybackSession.SetPlaybackRateCommand.Execute(clamped);
        PlaybackCommandKind kind = clamped < previous ? PlaybackCommandKind.RateDown : PlaybackCommandKind.RateUp;
        Messenger.Send(new PlayerOsdUpdateMessage(kind, value: clamped).ShowMessage());
    }

    [RelayCommand]
    private void StepSpeed(double delta)
    {
        if (!double.IsFinite(delta))
        {
            return;
        }

        double stepped = Math.Round((PlaybackSession.PlaybackRate + delta) * 100.0) / 100.0;
        SelectSpeed(stepped);
    }

    [RelayCommand]
    private void SelectAspectRatio(string aspect)
    {
        if (!AspectRatioHelper.TryParse(aspect, out Size size))
        {
            return;
        }

        SelectedAspectRatio = aspect;
        Messenger.Send(new ChangeAspectRatioMessage(size));
        Messenger.Send(new PlayerOsdUpdateMessage(PlaybackCommandKind.AspectRatio, value: aspect).ShowMessage());
    }

    [RelayCommand]
    private void AdjustAudioTimingOffset(double delta)
    {
        if (!double.IsFinite(delta))
        {
            return;
        }

        PlaybackSession.AudioTimingOffset = Math.Clamp(PlaybackSession.AudioTimingOffset + delta, TimingOffsetMin, TimingOffsetMax);
    }

    [RelayCommand]
    private void ResetAudioTimingOffset()
    {
        PlaybackSession.AudioTimingOffset = 0.0;
    }

    [RelayCommand]
    private void AdjustSubtitleTimingOffset(double delta)
    {
        if (!double.IsFinite(delta))
        {
            return;
        }

        PlaybackSession.SubtitleTimingOffset = Math.Clamp(PlaybackSession.SubtitleTimingOffset + delta, TimingOffsetMin, TimingOffsetMax);
    }

    [RelayCommand]
    private void ResetSubtitleTimingOffset()
    {
        PlaybackSession.SubtitleTimingOffset = 0.0;
    }

    [RelayCommand]
    private void CycleRepeatMode()
    {
        PlayQueue.RepeatMode = PlayQueue.RepeatMode switch
        {
            MediaPlaybackAutoRepeatMode.None => MediaPlaybackAutoRepeatMode.List,
            MediaPlaybackAutoRepeatMode.List => MediaPlaybackAutoRepeatMode.Track,
            _ => MediaPlaybackAutoRepeatMode.None,
        };
    }

    [RelayCommand]
    private void ToggleShuffle()
    {
        PlayQueue.ShuffleMode = !PlayQueue.ShuffleMode;
    }

    private void PlayQueue_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayQueueContext.CurrentItem))
        {
            HasActiveItem = PlayQueue.CurrentItem is not null;
        }
    }

    private void Playlists_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RefreshPlaylistSnapshots();
    }

    private void MediaPlayer_OnNaturalVideoSizeChanged(IMediaPlayer sender, object? args)
    {
        _dispatcherQueue.TryEnqueue(() => HasVideo = MediaPlayer?.NaturalVideoHeight > 0);
    }

    private void RefreshPlaylistSnapshots()
    {
        PlaylistSnapshots = Array.AsReadOnly(Playlists.Playlists.Where(p => p is not null).ToArray());
    }
}
