namespace Screenbox.Core.Enums;

/// <summary>
/// Categorizes an entry returned when discovering or browsing network sources.
/// </summary>
public enum BrowseEntryKind
{
    Server = 0,
    Folder = 1,
    MediaFile = 2,
    Playlist = 3,
    Stream = 4
}
