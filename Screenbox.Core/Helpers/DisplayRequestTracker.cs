using Screenbox.Core.Services;
using Windows.Media.Playback;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Coordinates display keep-awake requests for an active video playback session.
/// </summary>
public sealed class DisplayRequestTracker
{
    private readonly IDisplayRequestService _displayRequestService;
    private readonly object _lock = new();
    private bool _isActive;

    /// <summary>
    /// Gets a value indicating whether this tracker currently holds an active display request.
    /// </summary>
    public bool IsActive
    {
        get
        {
            lock (_lock)
            {
                return _isActive;
            }
        }
    }

    public DisplayRequestTracker(IDisplayRequestService displayRequestService)
    {
        _displayRequestService = displayRequestService;
    }

    /// <summary>
    /// Evaluates whether the display should remain active based on playback state and video presence.
    /// </summary>
    public void UpdatePlaybackState(MediaPlaybackState state, bool hasVideo)
    {
        bool shouldBeActive = hasVideo && state
            is MediaPlaybackState.Playing
            or MediaPlaybackState.Buffering
            or MediaPlaybackState.Opening;

        lock (_lock)
        {
            if (shouldBeActive && !_isActive)
            {
                _displayRequestService.RequestActive();
                _isActive = true;
            }
            else if (!shouldBeActive && _isActive)
            {
                _displayRequestService.RequestRelease();
                _isActive = false;
            }
        }
    }

    /// <summary>
    /// Releases any held display request for this playback session.
    /// </summary>
    public void Reset()
    {
        lock (_lock)
        {
            if (!_isActive)
            {
                return;
            }

            _displayRequestService.RequestRelease();
            _isActive = false;
        }
    }

    /// <summary>
    /// Releases all active display requests when the application suspends.
    /// </summary>
    public void OnSuspending()
    {
        lock (_lock)
        {
            _isActive = false;
            _displayRequestService.ReleaseAll();
        }
    }
}
