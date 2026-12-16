using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Events;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Playback;
using Windows.System;

namespace Screenbox.Core.ViewModels;

/// <summary>
/// Shows Skip opening during the first half of a chapter named as an opening, and jumps to the end of it.
/// </summary>
public sealed partial class SkipOpeningViewModel : ObservableRecipient, IRecipient<PropertyChangedMessage<IMediaPlayer?>>
{
    /// <summary>True while the button should show.</summary>
    [ObservableProperty] public partial bool IsVisible { get; set; }

    private readonly PlayerContext _playerContext;
    private readonly DispatcherQueue _dispatcherQueue;
    private TimeSpan _skipTo;

    // The chapters of the item playing, kept between position updates.
    private IPlaybackItem? _chaptersItem;
    private int _chaptersCount = -1;
    private List<ChapterSpan> _chapters = [];

    public SkipOpeningViewModel(PlayerContext playerContext)
    {
        _playerContext = playerContext;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        Attach(playerContext.MediaPlayer);
        Messenger.Register<PropertyChangedMessage<IMediaPlayer?>>(this);
    }

    public void Receive(PropertyChangedMessage<IMediaPlayer?> message)
    {
        if (message.Sender is not PlayerContext) return;
        if (message.OldValue is { } oldPlayer) oldPlayer.PositionChanged -= OnPositionChanged;
        Attach(_playerContext.MediaPlayer);
    }

    /// <summary>Jumps to the first frame after the opening.</summary>
    [RelayCommand]
    private void Skip()
    {
        IsVisible = false;
        Messenger.Send(new ChangeTimeRequestMessage(_skipTo, debounce: false));
    }

    private void Attach(IMediaPlayer? player)
    {
        if (player is null) return;
        player.PositionChanged -= OnPositionChanged;
        player.PositionChanged += OnPositionChanged;
    }

    private void OnPositionChanged(IMediaPlayer sender, ValueChangedEventArgs<TimeSpan> args)
    {
        IPlaybackItem? item = sender.PlaybackItem;
        if (!ReferenceEquals(item, _chaptersItem) || item?.Chapters.Count != _chaptersCount)
        {
            _chaptersItem = item;
            _chaptersCount = item?.Chapters.Count ?? -1;
            _chapters = item?.Chapters.Select(c => new ChapterSpan(c.Title ?? string.Empty, c.StartTime, c.Duration)).ToList() ?? [];
        }

        (bool visible, TimeSpan skipTo) = OpeningChapter.Evaluate(_chapters, args.NewValue);
        _dispatcherQueue.TryEnqueue(() =>
        {
            _skipTo = skipTo;
            IsVisible = visible;
        });
    }
}
