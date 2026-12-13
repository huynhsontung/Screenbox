using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Windows.Storage;

namespace Screenbox.Core.Services;

/// <summary>
/// <see cref="INetworkSourceService"/> coordinating SQLite durable network sources,
/// <see cref="ICredentialVaultService"/> secrets, <see cref="KnownFolders.MediaServerDevices"/>,
/// and <see cref="INetworkBrowserBackend"/> discovery/browsing.
/// </summary>
public sealed class NetworkSourceService : INetworkSourceService
{
    private static readonly TimeSpan DefaultDiscoveryWindow = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan DefaultBrowseTimeout = TimeSpan.FromSeconds(8);
    private static readonly HashSet<string> AllowedUriSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "smb",
        "http",
        "https",
        "ftp"
    };

    private readonly IDatabaseService _databaseService;
    private readonly ICredentialVaultService _credentialVault;
    private readonly INetworkBrowserBackend _browserBackend;
    private readonly ILogger<NetworkSourceService> _logger;
    private readonly IMessenger _messenger;

    public NetworkSourceService(
        IDatabaseService databaseService,
        ICredentialVaultService credentialVault,
        INetworkBrowserBackend browserBackend,
        ILogger<NetworkSourceService> logger,
        IMessenger? messenger = null)
    {
        _databaseService = databaseService;
        _credentialVault = credentialVault;
        _browserBackend = browserBackend;
        _logger = logger;
        _messenger = messenger ?? WeakReferenceMessenger.Default;
    }

    public async Task<IReadOnlyList<NetworkSource>> ListSourcesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _databaseService.ListNetworkSourcesAsync();
    }

    public async Task<IReadOnlyList<NetworkSource>> GetPinnedSourcesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<NetworkSource> all = await _databaseService.ListNetworkSourcesAsync();
        return all.Where(s => s.IsPinned).ToList();
    }

    public async Task<NetworkSource> AddOrUpdateSourceAsync(NetworkSourceInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        List<NetworkSource> existing = await _databaseService.ListNetworkSourcesAsync();
        NetworkSource normalized = ValidateAndNormalize(input, existing);
        NetworkSource? previous = existing.FirstOrDefault(s => string.Equals(s.Id, normalized.Id, StringComparison.Ordinal));

        await _databaseService.UpsertNetworkSourceAsync(normalized);

        if (!string.IsNullOrEmpty(input.Password))
        {
            if (previous is not null && !string.Equals(previous.Username, normalized.Username, StringComparison.Ordinal))
            {
                _credentialVault.RemoveSecret(normalized.Id);
            }

            _credentialVault.SaveSecret(normalized.Id, normalized.Username ?? string.Empty, input.Password);
        }
        else if (previous is not null)
        {
            _credentialVault.RemoveSecret(normalized.Id);
        }

        _logger.LogInformation(
            "Saved network source {SourceId} ({Protocol}://{Host}).",
            normalized.Id,
            normalized.Protocol,
            normalized.Host);

        _messenger.Send(new NetworkSourcesChangedMessage());
        return normalized;
    }

    public async Task RemoveSourceAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        cancellationToken.ThrowIfCancellationRequested();

        await _databaseService.DeleteNetworkSourceAsync(id);
        _credentialVault.RemoveSecret(id);
        _logger.LogInformation("Removed network source {SourceId}.", id);
        _messenger.Send(new NetworkSourcesChangedMessage());
    }

    public async Task SetPinnedAsync(string id, bool isPinned, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        cancellationToken.ThrowIfCancellationRequested();

        await _databaseService.SetNetworkSourcePinnedAsync(id, isPinned);
        _messenger.Send(new NetworkSourcesChangedMessage());
    }

    public async Task<IReadOnlyList<BrowseEntry>> DiscoverServersAsync(
        IMediaPlayer? mediaPlayer,
        CancellationToken cancellationToken = default)
    {
        var results = new List<BrowseEntry>();
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            IReadOnlyList<StorageFolder> dlnaServers =
                await KnownFolders.MediaServerDevices.GetFoldersAsync().AsTask(cancellationToken);
            foreach (StorageFolder folder in dlnaServers)
            {
                string title = string.IsNullOrWhiteSpace(folder.DisplayName) ? folder.Name : folder.DisplayName;
                string key = string.IsNullOrWhiteSpace(folder.Path) ? $"folder:{title}" : $"folder:{folder.Path}";
                if (seenKeys.Add(key))
                {
                    results.Add(new BrowseEntry(
                        title,
                        "DLNA",
                        BrowseEntryKind.Server,
                        NetworkProtocol.Upnp,
                        null,
                        folder,
                        null,
                        null,
                        MediaPlaybackType.Unknown,
                        IsPlayable: false,
                        IsBrowsable: true));
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or PlatformNotSupportedException)
        {
            _logger.LogWarning(ex, "Unable to enumerate Windows MediaServerDevices.");
        }

        IReadOnlyList<BrowseEntry> lanServers =
            await _browserBackend.DiscoverLanServersAsync(mediaPlayer, DefaultDiscoveryWindow, cancellationToken);
        foreach (BrowseEntry server in lanServers)
        {
            string key = server.Uri is not null
                ? $"uri:{server.Uri.Host}:{server.Uri.Port}:{server.Name}"
                : $"name:{server.Name}";
            if (seenKeys.Add(key))
            {
                results.Add(server);
            }
        }

        return results;
    }

    public Task<NetworkBrowseResult> BrowseAsync(
        BrowseTarget target,
        IMediaPlayer? mediaPlayer,
        CancellationToken cancellationToken = default) =>
        BrowseAsync(target, mediaPlayer, allowedExtensions: null, cancellationToken);

    public async Task<NetworkBrowseResult> BrowseAsync(
        BrowseTarget target,
        IMediaPlayer? mediaPlayer,
        IReadOnlyCollection<string>? allowedExtensions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();

        if (target.Folder is not null)
        {
            return await BrowseStorageFolderAsync(target.Folder, target.Protocol, allowedExtensions, cancellationToken);
        }

        NetworkSource? savedSource = null;
        if (!string.IsNullOrWhiteSpace(target.SourceId))
        {
            List<NetworkSource> sources = await _databaseService.ListNetworkSourcesAsync();
            savedSource = sources.FirstOrDefault(s => string.Equals(s.Id, target.SourceId, StringComparison.Ordinal));
        }

        Uri? effectiveUri = target.Uri ?? savedSource?.ToSanitizedUri();
        if (effectiveUri is null || !effectiveUri.IsAbsoluteUri)
        {
            return NetworkBrowseResult.Failure(NetworkBrowseErrorKind.InvalidSource, "Invalid network target URI.");
        }

        if (!string.IsNullOrEmpty(effectiveUri.UserInfo))
        {
            return NetworkBrowseResult.Failure(
                NetworkBrowseErrorKind.InvalidSource,
                "Embedded URI credentials are not allowed.");
        }

        string? username = savedSource?.Username;
        string? password = savedSource is not null
            ? _credentialVault.TryGetSecret(savedSource.Id, savedSource.Username ?? string.Empty)
            : null;

        NetworkBrowseResult result = await _browserBackend.BrowseUriAsync(
            effectiveUri,
            target.Protocol,
            username,
            password,
            target.SourceId,
            mediaPlayer,
            DefaultBrowseTimeout,
            allowedExtensions,
            cancellationToken);

        if (result.IsSuccess && savedSource is not null)
        {
            NetworkSource accessed = savedSource with { LastAccessedUtc = DateTimeOffset.UtcNow };
            await _databaseService.UpsertNetworkSourceAsync(accessed);
        }

        return result;
    }

    private async Task<NetworkBrowseResult> BrowseStorageFolderAsync(
        StorageFolder folder,
        NetworkProtocol protocol,
        IReadOnlyCollection<string>? allowedExtensions,
        CancellationToken cancellationToken)
    {
        try
        {
            HashSet<string>? allowedSet = NormalizeAllowedExtensions(allowedExtensions);
            IReadOnlyList<StorageFolder> subFolders = await folder.GetFoldersAsync().AsTask(cancellationToken);
            IReadOnlyList<StorageFile> files = await folder.GetFilesAsync().AsTask(cancellationToken);

            var entries = new List<BrowseEntry>(subFolders.Count + files.Count);
            foreach (StorageFolder subFolder in subFolders)
            {
                string name = string.IsNullOrWhiteSpace(subFolder.DisplayName) ? subFolder.Name : subFolder.DisplayName;
                entries.Add(new BrowseEntry(
                    name,
                    null,
                    BrowseEntryKind.Folder,
                    protocol,
                    null,
                    subFolder,
                    null,
                    null,
                    MediaPlaybackType.Unknown,
                    IsPlayable: false,
                    IsBrowsable: true));
            }

            foreach (StorageFile file in files)
            {
                if (allowedSet is not null)
                {
                    string ext = NormalizeExtension(file.FileType);
                    if (string.IsNullOrEmpty(ext) || !allowedSet.Contains(ext))
                    {
                        continue;
                    }
                }
                else if (!file.IsSupported())
                {
                    continue;
                }

                MediaPlaybackType mediaType = FilesHelpers.GetMediaTypeForFile(file);
                entries.Add(new BrowseEntry(
                    file.DisplayName is { Length: > 0 } display ? display : file.Name,
                    file.FileType,
                    mediaType == MediaPlaybackType.Playlist ? BrowseEntryKind.Playlist : BrowseEntryKind.MediaFile,
                    protocol,
                    null,
                    null,
                    file,
                    null,
                    mediaType,
                    IsPlayable: true,
                    IsBrowsable: false));
            }

            return NetworkBrowseResult.Success(entries);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Access denied browsing network folder '{FolderName}'.", folder.Name);
            return NetworkBrowseResult.Failure(NetworkBrowseErrorKind.AuthenticationFailed, ex.Message);
        }
        catch (Exception ex) when (ex is COMException or IOException)
        {
            _logger.LogWarning(ex, "Failed browsing network folder '{FolderName}'.", folder.Name);
            return NetworkBrowseResult.Failure(NetworkBrowseErrorKind.Unreachable, ex.Message);
        }
    }

    private static HashSet<string>? NormalizeAllowedExtensions(IReadOnlyCollection<string>? allowedExtensions)
    {
        if (allowedExtensions is null)
        {
            return null;
        }

        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string rawExt in allowedExtensions)
        {
            string normalized = NormalizeExtension(rawExt);
            if (!string.IsNullOrEmpty(normalized))
            {
                set.Add(normalized);
            }
        }

        return set;
    }

    private static string NormalizeExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return string.Empty;
        }

        string trimmed = extension.Trim();
        return trimmed.StartsWith('.') ? trimmed : "." + trimmed;
    }

    private static NetworkSource ValidateAndNormalize(NetworkSourceInput input, IReadOnlyList<NetworkSource> existing)
    {
        if (!Enum.IsDefined(typeof(NetworkProtocol), input.Protocol))
        {
            throw new ArgumentException("Unsupported network protocol.", nameof(input));
        }

        string name = input.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Display name is required.", nameof(input));
        }

        string rawHost = input.Host?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(rawHost))
        {
            throw new ArgumentException("Host is required.", nameof(input));
        }

        if (ContainsDisallowedHostTokens(rawHost))
        {
            throw new ArgumentException("Host must not contain embedded schemes, paths, or credentials.", nameof(input));
        }

        string host = NormalizeHost(rawHost, out bool validHostSyntax);
        if (!validHostSyntax)
        {
            throw new ArgumentException("Host is not a valid hostname or IP address.", nameof(input));
        }

        if (input.Port is <= 0 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(input), "Port must be between 1 and 65535.");
        }

        string shareOrPath = (input.ShareOrPath ?? string.Empty).Trim().Replace('\\', '/').Trim('/');
        if (shareOrPath.Contains('@', StringComparison.Ordinal) ||
            shareOrPath.Contains("://", StringComparison.Ordinal) ||
            shareOrPath.Contains('?', StringComparison.Ordinal) ||
            shareOrPath.Contains('#', StringComparison.Ordinal))
        {
            throw new ArgumentException("Share or path contains invalid characters or embedded credentials.", nameof(input));
        }

        string? username = string.IsNullOrWhiteSpace(input.Username) ? null : input.Username.Trim();
        if (username is not null && (username.Contains('@', StringComparison.Ordinal) || username.Contains(':', StringComparison.Ordinal)))
        {
            throw new ArgumentException("Username contains invalid characters.", nameof(input));
        }

        string id = string.IsNullOrWhiteSpace(input.Id) ? Guid.NewGuid().ToString("N") : input.Id.Trim();
        var candidate = new NetworkSource(
            id,
            name,
            input.Protocol,
            host,
            shareOrPath,
            input.Port,
            username,
            input.IsPinned,
            DateTimeOffset.UtcNow);

        Uri? sanitizedUri = candidate.ToSanitizedUri();
        if (sanitizedUri is null || !AllowedUriSchemes.Contains(sanitizedUri.Scheme))
        {
            throw new ArgumentException("Network source does not produce a valid supported URI.", nameof(input));
        }

        if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
        {
            throw new ArgumentException("Host is not a valid hostname or IP address.", nameof(input));
        }

        foreach (NetworkSource other in existing)
        {
            if (string.Equals(other.Id, candidate.Id, StringComparison.Ordinal))
            {
                continue;
            }

            string otherNormalizedHost = TryNormalizeHostForComparison(other.Host);
            if (other.Protocol == candidate.Protocol &&
                string.Equals(otherNormalizedHost, candidate.Host, StringComparison.OrdinalIgnoreCase) &&
                other.EffectivePort == candidate.EffectivePort &&
                string.Equals(other.ShareOrPath, candidate.ShareOrPath, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("This network location is already saved.");
            }
        }

        return candidate;
    }

    private static bool ContainsDisallowedHostTokens(string host)
    {
        if (host.Contains('@', StringComparison.Ordinal) ||
            host.Contains("://", StringComparison.Ordinal) ||
            host.Contains('/', StringComparison.Ordinal) ||
            host.Contains('\\', StringComparison.Ordinal) ||
            host.Contains('?', StringComparison.Ordinal) ||
            host.Contains('#', StringComparison.Ordinal) ||
            host.Any(char.IsWhiteSpace))
        {
            return true;
        }

        if (host.Contains(':', StringComparison.Ordinal))
        {
            string unbracketed = host.StartsWith('[') && host.EndsWith(']') ? host[1..^1] : host;
            if (!IPAddress.TryParse(unbracketed, out IPAddress? ip) ||
                ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6)
            {
                return true;
            }
        }

        return false;
    }

    private static string NormalizeHost(string rawHost, out bool validSyntax)
    {
        if (rawHost.StartsWith('[') || rawHost.EndsWith(']'))
        {
            if (rawHost.Length >= 3 &&
                rawHost.StartsWith('[') &&
                rawHost.EndsWith(']') &&
                IPAddress.TryParse(rawHost[1..^1], out IPAddress? bracketedIp) &&
                bracketedIp.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            {
                validSyntax = true;
                return bracketedIp.ToString();
            }

            validSyntax = false;
            return rawHost;
        }

        if (IPAddress.TryParse(rawHost, out IPAddress? parsedIp))
        {
            validSyntax = true;
            return parsedIp.ToString();
        }

        validSyntax = Uri.CheckHostName(rawHost) != UriHostNameType.Unknown;
        return rawHost;
    }

    private static string TryNormalizeHostForComparison(string rawHost)
    {
        string trimmed = rawHost?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed))
        {
            return string.Empty;
        }

        string normalized = NormalizeHost(trimmed, out bool validSyntax);
        return validSyntax ? normalized : trimmed;
    }
}
