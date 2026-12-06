using System;
using Screenbox.Core.Enums;
using Windows.Storage;

namespace Screenbox.Core.Models;

/// <summary>
/// Unified item returned from network server discovery or directory browsing.
/// </summary>
public sealed record BrowseEntry(
    string Name,
    string? Subtitle,
    BrowseEntryKind Kind,
    NetworkProtocol Protocol,
    Uri? Uri,
    StorageFolder? Folder,
    StorageFile? File,
    string? SourceId,
    MediaPlaybackType MediaType,
    bool IsPlayable,
    bool IsBrowsable);
