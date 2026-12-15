using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Events;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Playback;
using Windows.Foundation;
using Windows.System;

namespace Screenbox.Core.ViewModels;

public sealed partial class PlaybackSessionViewModel : ObservableRecipient,
    IRecipient<ChangePlaybackRateRequestMessage>,
    IRecipient<PropertyChangedMessage<IMediaPlayer?>>,
    IRecipient<ResetPlaybackSessionMessage>
{
    public const int Rotation0 = 0;
    public const int Rotation90 = 90;
    public const int Rotation180 = 180;
    public const int Rotation270 = 270;
    public const string DefaultAspectRatio = "Fit";

    [ObservableProperty]
    public partial double PlaybackRate { get; set; }

    [ObservableProperty]
    public partial double AudioTimingOffset { get; set; }

    [ObservableProperty]
    public partial double SubtitleTimingOffset { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoTransform), nameof(HasVideoTransform), nameof(HasVideoSettingsChanges))]
    [NotifyCanExecuteChangedFor(nameof(ResetVideoSettingsCommand))]
    public partial int VideoRotation { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoTransform), nameof(HasVideoTransform), nameof(HasVideoSettingsChanges))]
    [NotifyCanExecuteChangedFor(nameof(ResetVideoSettingsCommand))]
    public partial bool IsVideoFlippedHorizontally { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoTransform), nameof(HasVideoTransform), nameof(HasVideoSettingsChanges))]
    [NotifyCanExecuteChangedFor(nameof(ResetVideoSettingsCommand))]
    public partial bool IsVideoFlippedVertically { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomAspectRatio), nameof(HasVideoSettingsChanges))]
    [NotifyCanExecuteChangedFor(nameof(ResetVideoSettingsCommand))]
    public partial string AspectRatio { get; set; }

    /// <summary>
    /// Gets the composed <see cref="Enums.VideoTransform"/> representing the current
    /// rotation and flip settings.
    /// </summary>
    public VideoTransform VideoTransform =>
        VideoTransformHelper.Compose(VideoRotation, IsVideoFlippedHorizontally, IsVideoFlippedVertically);

    /// <summary>
    /// Gets a value indicating whether any video rotation or flip transform is active.
    /// </summary>
    public bool HasVideoTransform =>
        VideoRotation != 0 || IsVideoFlippedHorizontally || IsVideoFlippedVertically;

    /// <summary>
    /// Gets a value indicating whether a non-default aspect ratio is active.
    /// </summary>
    public bool HasCustomAspectRatio =>
        !string.Equals(AspectRatio, DefaultAspectRatio, StringComparison.Ordinal);

    /// <summary>
    /// Gets a value indicating whether any video setting (rotation, flip, or aspect ratio) differs from its default.
    /// </summary>
    public bool HasVideoSettingsChanges =>
        HasVideoTransform || HasCustomAspectRatio;

    private IMediaPlayer? MediaPlayer => _playerContext.MediaPlayer;

    private readonly PlayerContext _playerContext;
    private readonly DispatcherQueue _dispatcherQueue;

    public PlaybackSessionViewModel(PlayerContext playerContext)
    {
        _playerContext = playerContext;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        PlaybackRate = 1.0;
        AudioTimingOffset = 0.0;
        SubtitleTimingOffset = 0.0;
        AspectRatio = DefaultAspectRatio;

        Messenger.Register<ChangePlaybackRateRequestMessage>(this);
        Messenger.Register<PropertyChangedMessage<IMediaPlayer?>>(this);
        Messenger.Register<ResetPlaybackSessionMessage>(this);
    }

    public void Receive(PropertyChangedMessage<IMediaPlayer?> message)
    {
        if (message.Sender is not PlayerContext)
            return;

        if (message.OldValue is { } oldPlayer)
        {
            oldPlayer.PlaybackRateChanged -= OnPlayerPlaybackRateChanged;
        }

        if (MediaPlayer is not { } newPlayer)
            return;

        newPlayer.PlaybackRateChanged += OnPlayerPlaybackRateChanged;
        newPlayer.PlaybackRate = PlaybackRate;

        if (newPlayer is not null)
        {
            newPlayer.AudioDelay = AudioTimingOffset;
            newPlayer.SubtitleDelay = SubtitleTimingOffset;
        }
    }

    public void Receive(ChangePlaybackRateRequestMessage message)
    {
        SetPlaybackRate(message.Value);
        message.Reply(PlaybackRate);
    }

    public void Receive(ResetPlaybackSessionMessage message)
    {
        ResetTimingOffsets();
        ResetVideoTransform();
    }

    partial void OnPlaybackRateChanged(double value)
    {
        if (MediaPlayer is null)
            return;

        MediaPlayer.PlaybackRate = value;
    }

    partial void OnAudioTimingOffsetChanged(double value)
    {
        if (MediaPlayer is null)
            return;

        MediaPlayer.AudioDelay = value;
    }

    partial void OnSubtitleTimingOffsetChanged(double value)
    {
        if (MediaPlayer is null)
            return;

        MediaPlayer.SubtitleDelay = value;
    }

    [RelayCommand]
    private void SetPlaybackRate(double rate)
    {
        PlaybackRate = rate;
    }

    [RelayCommand]
    private void RotateVideoBy(int degrees)
    {
        int normalized = VideoTransformHelper.NormalizeRotation(VideoRotation + degrees);
        if (VideoRotation == normalized)
        {
            return;
        }

        VideoRotation = normalized;
        ApplyVideoTransform(PlaybackCommandKind.VideoRotate, VideoRotation);
    }

    [RelayCommand]
    private void ToggleFlipVideoHorizontal()
    {
        IsVideoFlippedHorizontally = !IsVideoFlippedHorizontally;
        ApplyVideoTransform(PlaybackCommandKind.VideoFlip, (IsVideoFlippedHorizontally, IsVideoFlippedVertically));
    }

    [RelayCommand]
    private void ToggleFlipVideoVertical()
    {
        IsVideoFlippedVertically = !IsVideoFlippedVertically;
        ApplyVideoTransform(PlaybackCommandKind.VideoFlip, (IsVideoFlippedHorizontally, IsVideoFlippedVertically));
    }

    [RelayCommand]
    private void SetAspectRatio(string aspect)
    {
        Size aspectRatio;
        switch (aspect)
        {
            case DefaultAspectRatio:
                aspectRatio = new Size(0, 0);
                break;
            case "Fill":
                aspectRatio = new Size(double.NaN, double.NaN);
                break;
            default:
                string[] values = aspect.Split(':', StringSplitOptions.RemoveEmptyEntries);
                if (values.Length != 2) return;
                if (!double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double width)) return;
                if (!double.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double height)) return;
                aspectRatio = new Size(width, height);
                break;
        }

        AspectRatio = aspectRatio is { Width: 0, Height: 0 } ? DefaultAspectRatio : aspect;
        Messenger.Send(new ChangeAspectRatioMessage(aspectRatio));
        Messenger.Send(new PlayerOsdUpdateMessage(PlaybackCommandKind.AspectRatio, value: AspectRatio).ShowMessage());
    }

    [RelayCommand(CanExecute = nameof(HasVideoSettingsChanges))]
    private void ResetVideoSettings()
    {
        bool aspectRatioChanged = HasCustomAspectRatio;
        bool transformChanged = HasVideoTransform;
        if (!aspectRatioChanged && !transformChanged)
        {
            return;
        }

        if (aspectRatioChanged)
        {
            AspectRatio = DefaultAspectRatio;
            Messenger.Send(new ChangeAspectRatioMessage(new Size(0, 0)));
        }

        if (transformChanged)
        {
            VideoRotation = Rotation0;
            IsVideoFlippedHorizontally = false;
            IsVideoFlippedVertically = false;
            Messenger.Send(new ChangeVideoTransformMessage(VideoTransform));
        }

        Messenger.Send(new PlayerOsdUpdateMessage(PlaybackCommandKind.VideoSettingsReset).ShowMessage());
    }

    private void ResetVideoTransform()
    {
        if (!HasVideoTransform)
        {
            return;
        }

        VideoRotation = Rotation0;
        IsVideoFlippedHorizontally = false;
        IsVideoFlippedVertically = false;
        ApplyVideoTransform(osdKind: null);
    }

    private void ApplyVideoTransform(PlaybackCommandKind? osdKind, object? osdValue = null)
    {
        Messenger.Send(new ChangeVideoTransformMessage(VideoTransform));

        if (osdKind is { } kind)
        {
            Messenger.Send(new PlayerOsdUpdateMessage(kind, value: osdValue).ShowMessage());
        }
    }

    private void OnPlayerPlaybackRateChanged(IMediaPlayer sender, ValueChangedEventArgs<double> args)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            sender.PlaybackRate = PlaybackRate;
        });
    }

    private void ResetTimingOffsets()
    {
        AudioTimingOffset = 0.0;
        SubtitleTimingOffset = 0.0;
    }
}



