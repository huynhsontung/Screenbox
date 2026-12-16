namespace Screenbox.Core.Messages;

/// <summary>Sent when the user gives a folder a custom title, or clears it.</summary>
/// <param name="Path">The folder's path.</param>
/// <param name="Title">The new custom title, or null when the folder's own name is used again.</param>
public sealed record FolderTitleChangedMessage(string Path, string? Title);
