using System;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Tracks gamepad vs. pointer input modality with cooldown hysteresis to prevent hint-bar flickering.
/// </summary>
public sealed class GamepadInputHysteresis
{
    /// <summary>
    /// Default minimum cooldown (in milliseconds) after gamepad input before pointer input can deactivate hints.
    /// </summary>
    public const long DefaultCooldownMs = 1500;

    /// <summary>
    /// Default number of sustained pointer events required after cooldown to deactivate gamepad hints.
    /// </summary>
    public const int DefaultRequiredSustainedPointerEvents = 3;

    /// <summary>
    /// Default minimum time span (in milliseconds) across sustained pointer events before deactivating hints.
    /// </summary>
    public const long DefaultSustainedPointerWindowMs = 600;

    private readonly long _cooldownMs;
    private readonly int _requiredSustainedPointerEvents;
    private readonly long _sustainedPointerWindowMs;

    private long? _lastGamepadTimestampMs;
    private long? _firstPointerCandidateTimestampMs;
    private int _pointerCandidateCount;

    /// <summary>
    /// Gets a value indicating whether gamepad input is currently considered active.
    /// </summary>
    public bool IsGamepadInputActive { get; private set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="GamepadInputHysteresis"/> class.
    /// </summary>
    /// <param name="cooldownMs">Minimum cooldown in milliseconds after gamepad input before pointer deactivation begins.</param>
    /// <param name="requiredSustainedPointerEvents">Minimum number of pointer events required after cooldown.</param>
    /// <param name="sustainedPointerWindowMs">Minimum span in milliseconds across sustained pointer events.</param>
    public GamepadInputHysteresis(
        long cooldownMs = DefaultCooldownMs,
        int requiredSustainedPointerEvents = DefaultRequiredSustainedPointerEvents,
        long sustainedPointerWindowMs = DefaultSustainedPointerWindowMs)
    {
        _cooldownMs = Math.Max(0, cooldownMs);
        _requiredSustainedPointerEvents = Math.Max(1, requiredSustainedPointerEvents);
        _sustainedPointerWindowMs = Math.Max(0, sustainedPointerWindowMs);
    }

    /// <summary>
    /// Records a gamepad input event, activating gamepad hint mode immediately.
    /// </summary>
    /// <param name="timestampMs">Monotonic timestamp in milliseconds.</param>
    /// <returns><see langword="true"/> if <see cref="IsGamepadInputActive"/> changed; otherwise, <see langword="false"/>.</returns>
    public bool OnGamepadInput(long timestampMs)
    {
        _lastGamepadTimestampMs = timestampMs;
        _firstPointerCandidateTimestampMs = null;
        _pointerCandidateCount = 0;

        if (!IsGamepadInputActive)
        {
            IsGamepadInputActive = true;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Records a pointer input event, deactivating gamepad hint mode only after the cooldown
    /// and sustained pointer input thresholds have elapsed.
    /// </summary>
    /// <param name="timestampMs">Monotonic timestamp in milliseconds.</param>
    /// <returns><see langword="true"/> if <see cref="IsGamepadInputActive"/> changed; otherwise, <see langword="false"/>.</returns>
    public bool OnPointerInput(long timestampMs)
    {
        if (!IsGamepadInputActive)
        {
            return false;
        }

        if (_lastGamepadTimestampMs is { } lastGamepadMs &&
            timestampMs - lastGamepadMs < _cooldownMs)
        {
            _firstPointerCandidateTimestampMs = null;
            _pointerCandidateCount = 0;
            return false;
        }

        _firstPointerCandidateTimestampMs ??= timestampMs;
        _pointerCandidateCount++;

        long elapsedPointerSpan = timestampMs - _firstPointerCandidateTimestampMs.Value;
        if (_pointerCandidateCount >= _requiredSustainedPointerEvents &&
            elapsedPointerSpan >= _sustainedPointerWindowMs)
        {
            IsGamepadInputActive = false;
            _firstPointerCandidateTimestampMs = null;
            _pointerCandidateCount = 0;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Determines whether contextual gamepad hints should be shown.
    /// </summary>
    /// <param name="isTenFootEnabled">Whether Ten-Foot UI mode is enabled.</param>
    /// <returns><see langword="true"/> when Ten-Foot mode is enabled or gamepad input is active.</returns>
    public bool ShouldShowHints(bool isTenFootEnabled) => isTenFootEnabled || IsGamepadInputActive;

    /// <summary>
    /// Resets tracked gamepad and pointer input state.
    /// </summary>
    public void Reset()
    {
        IsGamepadInputActive = false;
        _lastGamepadTimestampMs = null;
        _firstPointerCandidateTimestampMs = null;
        _pointerCandidateCount = 0;
    }
}
