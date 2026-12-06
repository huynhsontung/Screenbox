using Windows.Storage;

namespace Screenbox.Core.Models;

/// <summary>
/// Represents a connected USB or removable storage root discovered via <see cref="KnownFolders.RemovableDevices"/>.
/// </summary>
public sealed record RemovableDriveInfo(
    string Name,
    string Path,
    StorageFolder? Folder,
    uint? SupportedItemCount = null,
    bool IsAccessible = true)
{
    /// <summary>
    /// Gets a value indicating whether the drive is accessible and contains zero supported media items.
    /// </summary>
    public bool IsEmpty => IsAccessible && SupportedItemCount == 0;
}
