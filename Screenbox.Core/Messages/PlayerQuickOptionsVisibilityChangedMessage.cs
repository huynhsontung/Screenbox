namespace Screenbox.Core.Messages;

/// <summary>
/// Message broadcast when the 10-foot player quick options drawer opens or closes.
/// </summary>
/// <param name="IsOpen"><see langword="true"/> if the quick options drawer opened; <see langword="false"/> if it closed.</param>
public sealed record PlayerQuickOptionsVisibilityChangedMessage(bool IsOpen);
