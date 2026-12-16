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
    public const string DefaultAspectRatio = "Fit";

    [ObservableProperty]
    public partial double PlaybackRate { get; set; }

    [ObservableProperty]
    public partial double AudioTimingOffset { get; set; }

    [ObservableProperty]
    public partial double SubtitleTimingOffset { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResetVideoSettingsCommand))]
    public partial VideoTransform VideoTransform { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResetVideoSettingsCommand))]
    public partial string AspectRatio { get; set; }

    private bool CanResetVideoSettings =>
        VideoTransform != VideoTransform.Normal
        || !string.Equals(AspectRatio, DefaultAspectRatio, StringComparison.Ordinal);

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
        VideoTransform next = VideoTransformHelper.RotateBy(VideoTransform, degrees);
        if (VideoTransform == next)
        {
            return;
        }

        VideoTransform = next;
        ApplyVideoTransform(PlaybackCommandKind.VideoRotate, degrees);
    }

    [RelayCommand]
    private void FlipVideoHorizontal()
    {
        VideoTransform = VideoTransformHelper.FlipHorizontal(VideoTransform);
        ApplyVideoTransform(PlaybackCommandKind.VideoFlipHorizontal);
    }

    [RelayCommand]
    private void FlipVideoVertical()
    {
        VideoTransform = VideoTransformHelper.FlipVertical(VideoTransform);
        ApplyVideoTransform(PlaybackCommandKind.VideoFlipVertical);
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

    [RelayCommand(CanExecute = nameof(CanResetVideoSettings))]
    private void ResetVideoSettings()
    {
        bool aspectRatioChanged = !string.Equals(AspectRatio, DefaultAspectRatio, StringComparison.Ordinal);
        bool transformChanged = VideoTransform != VideoTransform.Normal;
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
            VideoTransform = VideoTransform.Normal;
            Messenger.Send(new ChangeVideoTransformMessage(VideoTransform));
        }

        Messenger.Send(new PlayerOsdUpdateMessage(PlaybackCommandKind.VideoSettingsReset).ShowMessage());
    }

    private void ResetVideoTransform()
    {
        if (VideoTransform == VideoTransform.Normal)
        {
            return;
        }

        VideoTransform = VideoTransform.Normal;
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



