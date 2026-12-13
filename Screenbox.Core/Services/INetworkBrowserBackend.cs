using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;

namespace Screenbox.Core.Services;

/// <summary>
/// Engine-agnostic boundary for LAN media server discovery and network share directory browsing.
/// </summary>
public interface INetworkBrowserBackend
{
    /// <summary>
    /// Discovers LAN media servers (such as UPnP/DLNA and mDNS/Bonjour services) during <paramref name="discoveryWindow"/>.
    /// </summary>
    Task<IReadOnlyList<BrowseEntry>> DiscoverLanServersAsync(
        IMediaPlayer? mediaPlayer,
        TimeSpan discoveryWindow,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Browses a network directory or share at <paramref name="uri"/> and returns unified <see cref="BrowseEntry"/> results.
    /// </summary>
    Task<NetworkBrowseResult> BrowseUriAsync(
        Uri uri,
        NetworkProtocol protocol,
        string? username,
        string? password,
        string? sourceId,
        IMediaPlayer? mediaPlayer,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Browses a network directory or share at <paramref name="uri"/> and returns unified <see cref="BrowseEntry"/> results
    /// optionally filtered to <paramref name="allowedExtensions"/> (or default supported media when null).
    /// </summary>
    Task<NetworkBrowseResult> BrowseUriAsync(
        Uri uri,
        NetworkProtocol protocol,
        string? username,
        string? password,
        string? sourceId,
        IMediaPlayer? mediaPlayer,
        TimeSpan timeout,
        IReadOnlyCollection<string>? allowedExtensions,
        CancellationToken cancellationToken = default);
}
