using Screenbox.Core.Enums;

namespace Screenbox.Core.Models;

/// <summary>
/// Represents a single contextual gamepad hint pairing a button badge with an action.
/// </summary>
/// <param name="Button">The gamepad button or shoulder pair.</param>
/// <param name="Action">The contextual action triggered by the button.</param>
public sealed record GamepadHintItem(GamepadHintButton Button, GamepadHintAction Action);
