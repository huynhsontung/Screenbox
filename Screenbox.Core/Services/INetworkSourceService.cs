using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;

namespace Screenbox.Core.Services;

/// <summary>
/// Manages durable saved network sources, LAN discovery, and unified directory browsing.
/// </summary>
public interface INetworkSourceService
{
    /// <summary>
    /// Lists all persisted network sources ordered by pinned state, last accessed time, and name.
    /// </summary>
    Task<IReadOnlyList<NetworkSource>> ListSourcesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists only pinned network sources.
    /// </summary>
    Task<IReadOnlyList<NetworkSource>> GetPinnedSourcesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates, normalizes, and saves a network source while storing any password exclusively in the credential vault.
    /// </summary>
    Task<NetworkSource> AddOrUpdateSourceAsync(NetworkSourceInput input, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a saved network source and its stored credentials.
    /// </summary>
    Task RemoveSourceAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates the pinned state of a saved network source.
    /// </summary>
    Task SetPinnedAsync(string id, bool isPinned, CancellationToken cancellationToken = default);

    /// <summary>
    /// Discovers available media servers from Windows MediaServerDevices and LibVLC LAN discovery.
    /// </summary>
    Task<IReadOnlyList<BrowseEntry>> DiscoverServersAsync(IMediaPlayer? mediaPlayer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Browses a folder, saved network source, or URI target.
    /// </summary>
    Task<NetworkBrowseResult> BrowseAsync(BrowseTarget target, IMediaPlayer? mediaPlayer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Browses a folder, saved network source, or URI target, optionally filtering files to <paramref name="allowedExtensions"/>
    /// (or default supported media when null).
    /// </summary>
    Task<NetworkBrowseResult> BrowseAsync(
        BrowseTarget target,
        IMediaPlayer? mediaPlayer,
        IReadOnlyCollection<string>? allowedExtensions,
        CancellationToken cancellationToken = default);
}
