using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubNetworkSourceService : INetworkSourceService
{
    private readonly IMessenger _messenger;
    private readonly object _sourcesLock = new();

    public List<NetworkSource> Sources { get; } = [];

    public List<BrowseEntry> DiscoveredServers { get; set; } = [];

    public Func<BrowseTarget, NetworkBrowseResult>? BrowseHandler { get; set; }

    public Func<BrowseTarget, CancellationToken, Task<NetworkBrowseResult>>? AsyncBrowseHandler { get; set; }

    public Func<CancellationToken, Task<IReadOnlyList<BrowseEntry>>>? AsyncDiscoverHandler { get; set; }

    public Func<Task>? BeforeGetPinnedSourcesAsync { get; set; }

    public Func<Task>? BeforeListSourcesAsync { get; set; }

    public List<BrowseTarget> BrowseCalls { get; } = [];

    public List<IReadOnlyCollection<string>?> BrowseExtensionCalls { get; } = [];

    public StubNetworkSourceService(IMessenger? messenger = null)
    {
        _messenger = messenger ?? WeakReferenceMessenger.Default;
    }

    public async Task<IReadOnlyList<NetworkSource>> ListSourcesAsync(CancellationToken cancellationToken = default)
    {
        if (BeforeListSourcesAsync is { } hook)
        {
            await hook();
        }

        lock (_sourcesLock)
        {
            return Sources
                .OrderByDescending(s => s.IsPinned)
                .ThenByDescending(s => s.LastAccessedUtc)
                .ThenBy(s => s.Name, StringComparer.Ordinal)
                .ToList();
        }
    }

    public async Task<IReadOnlyList<NetworkSource>> GetPinnedSourcesAsync(CancellationToken cancellationToken = default)
    {
        if (BeforeGetPinnedSourcesAsync is { } hook)
        {
            await hook();
        }

        lock (_sourcesLock)
        {
            return Sources.Where(s => s.IsPinned).ToList();
        }
    }

    public Task<NetworkSource> AddOrUpdateSourceAsync(NetworkSourceInput input, CancellationToken cancellationToken = default)
    {
        string id = string.IsNullOrWhiteSpace(input.Id) ? Guid.NewGuid().ToString("N") : input.Id;
        var source = new NetworkSource(
            id,
            input.Name.Trim(),
            input.Protocol,
            input.Host.Trim(),
            input.ShareOrPath.Trim('/'),
            input.Port,
            input.Username,
            input.IsPinned,
            DateTimeOffset.UtcNow);

        lock (_sourcesLock)
        {
            int existingIndex = Sources.FindIndex(s => string.Equals(s.Id, id, StringComparison.Ordinal));
            if (existingIndex >= 0)
            {
                Sources[existingIndex] = source;
            }
            else
            {
                Sources.Add(source);
            }
        }

        _messenger.Send(new NetworkSourcesChangedMessage());
        return Task.FromResult(source);
    }

    public Task RemoveSourceAsync(string id, CancellationToken cancellationToken = default)
    {
        lock (_sourcesLock)
        {
            Sources.RemoveAll(s => string.Equals(s.Id, id, StringComparison.Ordinal));
        }

        _messenger.Send(new NetworkSourcesChangedMessage());
        return Task.CompletedTask;
    }

    public Task SetPinnedAsync(string id, bool isPinned, CancellationToken cancellationToken = default)
    {
        bool updated = false;
        lock (_sourcesLock)
        {
            int index = Sources.FindIndex(s => string.Equals(s.Id, id, StringComparison.Ordinal));
            if (index >= 0)
            {
                Sources[index] = Sources[index] with { IsPinned = isPinned };
                updated = true;
            }
        }

        if (updated)
        {
            _messenger.Send(new NetworkSourcesChangedMessage());
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<BrowseEntry>> DiscoverServersAsync(IMediaPlayer? mediaPlayer, CancellationToken cancellationToken = default)
    {
        if (AsyncDiscoverHandler is { } asyncDiscover)
        {
            return asyncDiscover(cancellationToken);
        }

        return Task.FromResult<IReadOnlyList<BrowseEntry>>(DiscoveredServers.ToList());
    }

    public Task<NetworkBrowseResult> BrowseAsync(BrowseTarget target, IMediaPlayer? mediaPlayer, CancellationToken cancellationToken = default) =>
        BrowseAsync(target, mediaPlayer, allowedExtensions: null, cancellationToken);

    public async Task<NetworkBrowseResult> BrowseAsync(
        BrowseTarget target,
        IMediaPlayer? mediaPlayer,
        IReadOnlyCollection<string>? allowedExtensions,
        CancellationToken cancellationToken = default)
    {
        BrowseCalls.Add(target);
        BrowseExtensionCalls.Add(allowedExtensions);
        NetworkBrowseResult result;
        if (AsyncBrowseHandler is { } asyncBrowse)
        {
            result = await asyncBrowse(target, cancellationToken);
        }
        else if (BrowseHandler is not null)
        {
            result = BrowseHandler(target);
        }
        else
        {
            result = NetworkBrowseResult.Success(Array.Empty<BrowseEntry>());
        }

        if (!result.IsSuccess || allowedExtensions is null)
        {
            return result;
        }

        var allowedSet = new HashSet<string>(
            allowedExtensions.Select(e => e.StartsWith('.') ? e : "." + e),
            StringComparer.OrdinalIgnoreCase);

        var filtered = new List<BrowseEntry>(result.Entries.Count);
        foreach (BrowseEntry entry in result.Entries)
        {
            if (entry.IsBrowsable)
            {
                filtered.Add(entry);
                continue;
            }

            string ext = entry.File is not null
                ? entry.File.FileType
                : entry.Uri is not null
                    ? Path.GetExtension(entry.Uri.AbsolutePath)
                    : Path.GetExtension(entry.Name);
            if (!string.IsNullOrEmpty(ext) && allowedSet.Contains(ext))
            {
                filtered.Add(entry);
            }
        }

        return NetworkBrowseResult.Success(filtered);
    }
}
