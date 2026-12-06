namespace Screenbox.Core.Messages;

/// <summary>
/// Message broadcast when a modal <see cref="Windows.UI.Xaml.Controls.ContentDialog"/> opens or closes.
/// </summary>
/// <param name="IsOpen"><see langword="true"/> if a modal dialog opened; <see langword="false"/> if it closed.</param>
public sealed record ModalDialogVisibilityChangedMessage(bool IsOpen);
