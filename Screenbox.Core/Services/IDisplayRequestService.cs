namespace Screenbox.Core.Services;

/// <summary>
/// Manages reference-counted display keep-awake requests so the screen does not dim or lock during active video playback.
/// </summary>
public interface IDisplayRequestService
{
    /// <summary>
    /// Gets the number of currently active display requests.
    /// </summary>
    int ActiveCount { get; }

    /// <summary>
    /// Gets a value indicating whether at least one display request is currently active.
    /// </summary>
    bool IsActive { get; }

    /// <summary>
    /// Increments the reference count and requests that the display remain active.
    /// </summary>
    void RequestActive();

    /// <summary>
    /// Decrements the reference count and releases a display request if one is active.
    /// </summary>
    void RequestRelease();

    /// <summary>
    /// Releases all active display requests immediately.
    /// </summary>
    void ReleaseAll();
}
