using System.Collections.Generic;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Evaluates the contextual gamepad button hints for the current UI state without localization dependencies.
/// </summary>
public static class GamepadHintsEvaluator
{
    /// <summary>
    /// Computes the ordered list of <see cref="GamepadHintItem"/> entries for the given UI state.
    /// </summary>
    /// <param name="mode">The active interaction mode.</param>
    /// <param name="hasActivePlayback">Whether the play queue currently has active or queued media.</param>
    /// <param name="canGoBack">Whether back navigation is currently available.</param>
    /// <param name="isModalDialogOpen">Whether a modal dialog currently overlays the UI.</param>
    /// <param name="isPlaying">Whether active media playback is currently playing.</param>
    /// <returns>An ordered read-only list of contextual button hints.</returns>
    public static IReadOnlyList<GamepadHintItem> Evaluate(
        GamepadHintMode mode,
        bool hasActivePlayback,
        bool canGoBack,
        bool isModalDialogOpen,
        bool isPlaying = false)
    {
        if (isModalDialogOpen || mode == GamepadHintMode.Dialog)
        {
            return (GamepadHintItem[])
            [
                new GamepadHintItem(GamepadHintButton.A, GamepadHintAction.Confirm),
                new GamepadHintItem(GamepadHintButton.B, GamepadHintAction.Cancel)
            ];
        }

        switch (mode)
        {
            case GamepadHintMode.PlayerOsd:
                return (GamepadHintItem[])
                [
                    new GamepadHintItem(GamepadHintButton.A, GamepadHintAction.PlayPause),
                    new GamepadHintItem(GamepadHintButton.LeftRightShoulder, GamepadHintAction.Skip),
                    new GamepadHintItem(GamepadHintButton.Y, GamepadHintAction.Queue),
                    new GamepadHintItem(GamepadHintButton.Menu, GamepadHintAction.Options),
                    new GamepadHintItem(GamepadHintButton.B, GamepadHintAction.HideOsd)
                ];

            case GamepadHintMode.QuickOptions:
                return (GamepadHintItem[])
                [
                    new GamepadHintItem(GamepadHintButton.A, GamepadHintAction.Select),
                    new GamepadHintItem(GamepadHintButton.B, GamepadHintAction.Back)
                ];

            case GamepadHintMode.Browse:
            default:
                var hints = new List<GamepadHintItem>(5)
                {
                    new(GamepadHintButton.A, GamepadHintAction.Select)
                };

                if (hasActivePlayback)
                {
                    hints.Add(new GamepadHintItem(GamepadHintButton.X, GamepadHintAction.Play));
                }

                hints.Add(new GamepadHintItem(GamepadHintButton.Y, GamepadHintAction.Search));
                hints.Add(new GamepadHintItem(GamepadHintButton.Menu, GamepadHintAction.Options));

                if (canGoBack)
                {
                    hints.Add(new GamepadHintItem(GamepadHintButton.B, GamepadHintAction.Back));
                }

                return hints;
        }
    }
}
