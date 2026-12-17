namespace Screenbox.Core.Models;

/// <summary>How far a library scan has got.</summary>
/// <param name="Folder">The folder being checked, counting from one.</param>
/// <param name="FolderCount">How many folders the scan checks.</param>
public readonly record struct MetadataScanProgress(int Folder, int FolderCount);
