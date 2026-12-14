namespace Screenbox.Core.Messages;

/// <summary>
/// Message broadcast when the TV / Ten-Foot UI mode setting changes.
/// </summary>
/// <param name="IsTenFootEnabled"><see langword="true"/> if Ten-Foot UI mode is enabled; otherwise, <see langword="false"/>.</param>
public sealed record TenFootModeChangedMessage(bool IsTenFootEnabled);
