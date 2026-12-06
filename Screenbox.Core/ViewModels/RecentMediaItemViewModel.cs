using System;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;

namespace Screenbox.Core.ViewModels;

/// <summary>
/// Represents a single-media entry in Recent Media wrapping a canonical <see cref="MediaViewModel"/>
/// with recent-card-specific active and playing state (active only when playing outside a container origin).
/// </summary>
public sealed partial class RecentMediaItemViewModel : ObservableRecipient,
    IRecentItem,
    IMediaContainer,
    IMediaPlaybackState,
    IRecipient<QueuePlaybackStateChangedMessage>
{
    /// <inheritdoc/>
    public MediaViewModel Media { get; }

    /// <inheritdoc/>
    public string Name => Media.Name;

    /// <inheritdoc cref="IMediaPlaybackState.IsMediaActive"/>
    [ObservableProperty]
    public partial bool IsMediaActive { get; set; }

    /// <inheritdoc cref="IMediaPlaybackState.IsPlaying"/>
    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    /// <summary>
    /// Gets or sets the last saved resume position for this recent media item.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResumeProgressPercent))]
    [NotifyPropertyChangedFor(nameof(HasResumePosition))]
    public partial TimeSpan ResumePosition { get; set; }

    /// <summary>
    /// Gets a value indicating whether this recent item has a saved non-zero resume position.
    /// </summary>
    public bool HasResumePosition => ResumePosition > TimeSpan.Zero;

    /// <summary>
    /// Gets the resume progress percentage in the range [0, 100].
    /// </summary>
    public double ResumeProgressPercent => Media.Duration > TimeSpan.Zero && ResumePosition > TimeSpan.Zero
        ? Math.Clamp(ResumePosition.TotalSeconds / Media.Duration.TotalSeconds * 100.0, 0.0, 100.0)
        : 0.0;

    public RecentMediaItemViewModel(MediaViewModel media, IMessenger? messenger = null)
        : base(messenger ?? WeakReferenceMessenger.Default)
    {
        ArgumentNullException.ThrowIfNull(media);
        Media = media;

        _ = new WeakMediaPropertyChangedRelay(this, media);
        Messenger.Register<QueuePlaybackStateChangedMessage>(this);

        var request = new QueuePlaybackStateRequestMessage();
        Messenger.Send(request);
        if (request.HasReceivedResponse)
        {
            UpdatePlaybackState(request.Response);
        }
    }

    /// <summary>
    /// Re-notifies bindings that <see cref="ResumeProgressPercent"/> may have changed after metadata hydration.
    /// </summary>
    public void RefreshResumeProgress()
    {
        OnPropertyChanged(nameof(ResumeProgressPercent));
    }

    public void Receive(QueuePlaybackStateChangedMessage message)
    {
        UpdatePlaybackState(message.State);
    }

    private void UpdatePlaybackState(QueuePlaybackState state)
    {
        bool isActive = state.SessionId != Guid.Empty &&
                        state.CurrentItem is not null &&
                        (state.Origin is null || state.Origin.TrackItemsIndividually) &&
                        (ReferenceEquals(state.CurrentItem, Media) ||
                         (!string.IsNullOrEmpty(Media.Location) &&
                          string.Equals(
                              QueueOrigin.NormalizeLocation(state.CurrentItem.Location),
                              QueueOrigin.NormalizeLocation(Media.Location),
                              StringComparison.Ordinal)));
        IsMediaActive = isActive;
        IsPlaying = isActive && state.IsPlaying;
    }

    public override string ToString() => Media.ToString();

    private sealed class WeakMediaPropertyChangedRelay
    {
        private readonly WeakReference<RecentMediaItemViewModel> _target;

        public WeakMediaPropertyChangedRelay(RecentMediaItemViewModel target, MediaViewModel media)
        {
            _target = new WeakReference<RecentMediaItemViewModel>(target);
            media.PropertyChanged += OnMediaPropertyChanged;
        }

        private void OnMediaPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!_target.TryGetTarget(out RecentMediaItemViewModel? vm))
            {
                if (sender is INotifyPropertyChanged notify)
                {
                    notify.PropertyChanged -= OnMediaPropertyChanged;
                }

                return;
            }

            if (string.IsNullOrEmpty(e.PropertyName) ||
                e.PropertyName == nameof(MediaViewModel.Duration) ||
                e.PropertyName == nameof(MediaViewModel.MediaInfo))
            {
                vm.RefreshResumeProgress();
            }
        }
    }
}
