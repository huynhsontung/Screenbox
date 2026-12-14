using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubNetworkBrowserBackend : INetworkBrowserBackend
{
    public IReadOnlyList<BrowseEntry> DiscoveredServers { get; set; } = Array.Empty<BrowseEntry>();

    public Func<Uri, NetworkProtocol, string?, string?, string?, NetworkBrowseResult>? BrowseHandler { get; set; }

    public List<(Uri Uri, NetworkProtocol Protocol, string? Username, string? Password, string? SourceId)> BrowseCalls { get; } = [];

    public IReadOnlyCollection<string>? LastAllowedExtensions { get; private set; }

    public int DiscoverCallCount { get; private set; }

    public Task<IReadOnlyList<BrowseEntry>> DiscoverLanServersAsync(
        IMediaPlayer? mediaPlayer,
        TimeSpan discoveryWindow,
        CancellationToken cancellationToken = default)
    {
        DiscoverCallCount++;
        return Task.FromResult(DiscoveredServers);
    }

    public Task<NetworkBrowseResult> BrowseUriAsync(
        Uri uri,
        NetworkProtocol protocol,
        string? username,
        string? password,
        string? sourceId,
        IMediaPlayer? mediaPlayer,
        TimeSpan timeout,
        CancellationToken cancellationToken = default) =>
        BrowseUriAsync(uri, protocol, username, password, sourceId, mediaPlayer, timeout, allowedExtensions: null, cancellationToken);

    public Task<NetworkBrowseResult> BrowseUriAsync(
        Uri uri,
        NetworkProtocol protocol,
        string? username,
        string? password,
        string? sourceId,
        IMediaPlayer? mediaPlayer,
        TimeSpan timeout,
        IReadOnlyCollection<string>? allowedExtensions,
        CancellationToken cancellationToken = default)
    {
        LastAllowedExtensions = allowedExtensions;
        BrowseCalls.Add((uri, protocol, username, password, sourceId));
        if (BrowseHandler is not null)
        {
            return Task.FromResult(BrowseHandler(uri, protocol, username, password, sourceId));
        }

        return Task.FromResult(NetworkBrowseResult.Success(Array.Empty<BrowseEntry>()));
    }
}
