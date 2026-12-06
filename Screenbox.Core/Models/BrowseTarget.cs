using System;
using Screenbox.Core.Enums;
using Windows.Storage;

namespace Screenbox.Core.Models;

/// <summary>
/// Identifies a browsable network or storage target.
/// </summary>
public sealed record BrowseTarget(
    string? SourceId,
    NetworkProtocol Protocol,
    string Title,
    Uri? Uri,
    StorageFolder? Folder)
{
    /// <summary>
    /// Creates a <see cref="BrowseTarget"/> backed by a <see cref="StorageFolder"/>.
    /// </summary>
    public static BrowseTarget FromFolder(StorageFolder folder, NetworkProtocol protocol = NetworkProtocol.Upnp)
    {
        ArgumentNullException.ThrowIfNull(folder);
        string title = string.IsNullOrWhiteSpace(folder.DisplayName) ? folder.Name : folder.DisplayName;
        return new BrowseTarget(null, protocol, title, null, folder);
    }

    /// <summary>
    /// Creates a <see cref="BrowseTarget"/> backed by a saved <see cref="NetworkSource"/>.
    /// </summary>
    public static BrowseTarget FromNetworkSource(NetworkSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new BrowseTarget(source.Id, source.Protocol, source.Name, source.ToSanitizedUri(), null);
    }

    /// <summary>
    /// Creates a <see cref="BrowseTarget"/> backed by a sanitized <see cref="Uri"/>.
    /// </summary>
    public static BrowseTarget FromUri(Uri uri, NetworkProtocol protocol, string? title = null, string? sourceId = null)
    {
        ArgumentNullException.ThrowIfNull(uri);
        string effectiveTitle = !string.IsNullOrWhiteSpace(title)
            ? title
            : uri.AbsolutePath.TrimEnd('/').Split('/')[^1] is { Length: > 0 } segment
                ? Uri.UnescapeDataString(segment)
                : uri.Host;
        return new BrowseTarget(sourceId, protocol, effectiveTitle, uri, null);
    }
}
