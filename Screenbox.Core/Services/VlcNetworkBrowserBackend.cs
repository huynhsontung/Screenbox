using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using LibVLCSharp.Shared;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;

namespace Screenbox.Core.Services;

/// <summary>
/// <see cref="INetworkBrowserBackend"/> implementation using LibVLC <see cref="MediaDiscoverer"/> / <see cref="Media"/>
/// for SMB, FTP, UPnP/mDNS, and HTTP, plus AOT-safe <see cref="HttpClient"/> WebDAV <c>PROPFIND</c>.
/// </summary>
public sealed partial class VlcNetworkBrowserBackend : INetworkBrowserBackend
{
    private static readonly HttpMethod PropfindMethod = new("PROPFIND");
    private static readonly string[] LanDiscoveryServices = ["upnp", "microdns"];
    private readonly ILogger<VlcNetworkBrowserBackend> _logger;

    [GeneratedRegex("""<a\b(?<attrs>(?:"[^"]*"|'[^']*'|[^>"'])*)>""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AnchorTagRegex();

    [GeneratedRegex("""(?<![a-zA-Z0-9_.:-])(?<name>[a-zA-Z0-9_.:-]+)(?:\s*=\s*(?:"(?<val>[^"]*)"|'(?<val>[^']*)'|(?<val>[^\s>]+)))?""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlAttributeRegex();

    public VlcNetworkBrowserBackend(ILogger<VlcNetworkBrowserBackend> logger)
    {
        _logger = logger;
    }

    public async Task<IReadOnlyList<BrowseEntry>> DiscoverLanServersAsync(
        IMediaPlayer? mediaPlayer,
        TimeSpan discoveryWindow,
        CancellationToken cancellationToken = default)
    {
        LibVLC? libVlc = (mediaPlayer as VlcMediaPlayer)?.LibVlc;
        if (libVlc is null)
        {
            return Array.Empty<BrowseEntry>();
        }

        var bufferLock = new object();
        var discoveredByMrl = new Dictionary<string, (string Title, string Mrl, MediaType MediaType)>(StringComparer.OrdinalIgnoreCase);
        var discoverers = new List<(MediaDiscoverer Discoverer, MediaList? MediaList, EventHandler<MediaListItemAddedEventArgs> Handler)>();

        try
        {
            foreach (string serviceName in LanDiscoveryServices)
            {
                MediaDiscoverer? discoverer = null;
                MediaList? mediaList = null;
                EventHandler<MediaListItemAddedEventArgs>? handler = null;
                bool added = false;

                try
                {
                    discoverer = new MediaDiscoverer(libVlc, serviceName);
                    mediaList = discoverer.MediaList;

                    handler = (_, args) =>
                    {
                        Media? media = args.Media;
                        if (media is null)
                        {
                            return;
                        }

                        // Escape LibVLC native callback immediately: copy primitive values only.
                        string? mrl = media.Mrl;
                        if (string.IsNullOrWhiteSpace(mrl))
                        {
                            return;
                        }

                        string title = media.Meta(MetadataType.Title) ?? mrl;
                        MediaType type = media.Type;
                        lock (bufferLock)
                        {
                            if (!discoveredByMrl.ContainsKey(mrl))
                            {
                                discoveredByMrl[mrl] = (title, mrl, type);
                            }
                        }
                    };

                    if (mediaList is not null)
                    {
                        mediaList.ItemAdded += handler;
                    }

                    if (discoverer.Start())
                    {
                        discoverers.Add((discoverer, mediaList, handler));
                        added = true;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to start LibVLC discovery service '{ServiceName}'.", serviceName);
                }
                finally
                {
                    if (!added)
                    {
                        if (mediaList is not null)
                        {
                            if (handler is not null)
                            {
                                mediaList.ItemAdded -= handler;
                            }

                            mediaList.Dispose();
                        }

                        discoverer?.Dispose();
                    }
                }
            }

            if (discoverers.Count > 0 && discoveryWindow > TimeSpan.Zero)
            {
                try
                {
                    await Task.Delay(discoveryWindow, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
            }

            foreach ((MediaDiscoverer discoverer, MediaList? mediaList, _) in discoverers)
            {
                try
                {
                    discoverer.Stop();
                }
                catch (Exception)
                {
                    // Ignore stop failures on shutdown.
                }

                if (mediaList is null)
                {
                    continue;
                }

                foreach (Media? item in mediaList)
                {
                    if (item is null)
                    {
                        continue;
                    }

                    using (item)
                    {
                        if (string.IsNullOrWhiteSpace(item.Mrl))
                        {
                            continue;
                        }

                        string title = item.Meta(MetadataType.Title) ?? item.Mrl;
                        MediaType type = item.Type;
                        lock (bufferLock)
                        {
                            if (!discoveredByMrl.ContainsKey(item.Mrl))
                            {
                                discoveredByMrl[item.Mrl] = (title, item.Mrl, type);
                            }
                        }
                    }
                }
            }
        }
        finally
        {
            foreach ((MediaDiscoverer discoverer, MediaList? mediaList, EventHandler<MediaListItemAddedEventArgs> handler) in discoverers)
            {
                if (mediaList is not null)
                {
                    mediaList.ItemAdded -= handler;
                    mediaList.Dispose();
                }

                discoverer.Dispose();
            }
        }

        var entries = new List<BrowseEntry>(discoveredByMrl.Count);
        lock (bufferLock)
        {
            foreach ((string title, string mrl, MediaType mediaType) in discoveredByMrl.Values)
            {
                if (!Uri.TryCreate(mrl, UriKind.Absolute, out Uri? uri))
                {
                    continue;
                }

                Uri sanitized = SanitizeUri(uri);
                NetworkProtocol protocol = InferProtocol(sanitized);
                entries.Add(new BrowseEntry(
                    string.IsNullOrWhiteSpace(title) ? sanitized.Host : title,
                    sanitized.Host,
                    BrowseEntryKind.Server,
                    protocol,
                    sanitized,
                    null,
                    null,
                    null,
                    MediaPlaybackType.Unknown,
                    IsPlayable: false,
                    IsBrowsable: true));
            }
        }

        return entries;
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

    public async Task<NetworkBrowseResult> BrowseUriAsync(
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
        ArgumentNullException.ThrowIfNull(uri);

        HashSet<string>? allowedExtensionSet = NormalizeAllowedExtensions(allowedExtensions);
        Uri sanitizedUri = SanitizeUri(uri);
        if (protocol == NetworkProtocol.WebDav)
        {
            return await BrowseWebDavAsync(sanitizedUri, protocol, username, password, sourceId, timeout, allowedExtensionSet, cancellationToken);
        }

        LibVLC? libVlc = (mediaPlayer as VlcMediaPlayer)?.LibVlc;
        if (libVlc is null)
        {
            if (protocol is NetworkProtocol.Http or NetworkProtocol.Https)
            {
                return await BrowseHttpOrWebDavFallbackAsync(sanitizedUri, protocol, username, password, sourceId, timeout, allowedExtensionSet, cancellationToken);
            }

            return NetworkBrowseResult.Failure(
                NetworkBrowseErrorKind.Unreachable,
                "Media player is still initializing.");
        }

        List<string> mediaOptions = BuildCredentialOptions(protocol, username, password);
        using var media = new Media(libVlc, sanitizedUri, mediaOptions.ToArray());

        try
        {
            await media.ParseAsync(timeout, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return NetworkBrowseResult.Failure(
                NetworkBrowseErrorKind.Timeout,
                "Timed out waiting for network location to respond.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse network URI '{Host}'.", sanitizedUri.Host);
            return NetworkBrowseResult.Failure(NetworkBrowseErrorKind.Unreachable, ex.Message);
        }

        if (media.ParsedStatus == MediaParsedStatus.Failed)
        {
            if (protocol is NetworkProtocol.Http or NetworkProtocol.Https)
            {
                return await BrowseHttpOrWebDavFallbackAsync(sanitizedUri, protocol, username, password, sourceId, timeout, allowedExtensionSet, cancellationToken);
            }

            return NetworkBrowseResult.Failure(
                NetworkBrowseErrorKind.Unreachable,
                "Unable to reach network location.");
        }

        using MediaList? subItems = media.SubItems;
        if (subItems is null || subItems.Count == 0)
        {
            if (protocol is NetworkProtocol.Http or NetworkProtocol.Https)
            {
                return await BrowseHttpOrWebDavFallbackAsync(sanitizedUri, protocol, username, password, sourceId, timeout, allowedExtensionSet, cancellationToken);
            }

            return NetworkBrowseResult.Success(Array.Empty<BrowseEntry>());
        }

        var entries = new List<BrowseEntry>(subItems.Count);
        foreach (Media? child in subItems)
        {
            if (child is null)
            {
                continue;
            }

            using (child)
            {
                if (string.IsNullOrWhiteSpace(child.Mrl))
                {
                    continue;
                }

                if (!Uri.TryCreate(child.Mrl, UriKind.Absolute, out Uri? childUri))
                {
                    continue;
                }

                Uri cleanChildUri = SanitizeUri(childUri);
                string name = child.Meta(MetadataType.Title) ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = GetFallbackEntryName(cleanChildUri);
                }

                BrowseEntry? entry = CreateEntryFromVlcItem(name, cleanChildUri, child.Type, protocol, sourceId, allowedExtensionSet);
                if (entry is not null)
                {
                    entries.Add(entry);
                }
            }
        }

        return NetworkBrowseResult.Success(entries);
    }

    private static List<string> BuildCredentialOptions(NetworkProtocol protocol, string? username, string? password)
    {
        var options = new List<string>(2);
        if (protocol == NetworkProtocol.Smb)
        {
            if (!string.IsNullOrEmpty(username))
            {
                options.Add($":smb-user={username}");
            }

            if (!string.IsNullOrEmpty(password))
            {
                options.Add($":smb-pwd={password}");
            }
        }
        else if (protocol == NetworkProtocol.Ftp)
        {
            if (!string.IsNullOrEmpty(username))
            {
                options.Add($":ftp-user={username}");
            }

            if (!string.IsNullOrEmpty(password))
            {
                options.Add($":ftp-pwd={password}");
            }
        }

        return options;
    }

    private static BrowseEntry? CreateEntryFromVlcItem(
        string name,
        Uri uri,
        MediaType mediaType,
        NetworkProtocol protocol,
        string? sourceId,
        HashSet<string>? allowedExtensionSet)
    {
        if (mediaType == MediaType.Directory)
        {
            return new BrowseEntry(
                name,
                null,
                BrowseEntryKind.Folder,
                protocol,
                uri,
                null,
                null,
                sourceId,
                MediaPlaybackType.Unknown,
                IsPlayable: false,
                IsBrowsable: true);
        }

        string extension = Path.GetExtension(uri.AbsolutePath);
        if (allowedExtensionSet is not null)
        {
            if (string.IsNullOrEmpty(extension) || !allowedExtensionSet.Contains(extension))
            {
                return null;
            }

            MediaPlaybackType filteredType = FilesHelpers.GetMediaTypeForExtension(extension);
            return new BrowseEntry(
                name,
                extension,
                filteredType == MediaPlaybackType.Playlist ? BrowseEntryKind.Playlist : BrowseEntryKind.MediaFile,
                protocol,
                uri,
                null,
                null,
                sourceId,
                filteredType,
                IsPlayable: true,
                IsBrowsable: false);
        }

        if (mediaType == MediaType.Playlist)
        {
            return new BrowseEntry(
                name,
                null,
                BrowseEntryKind.Playlist,
                protocol,
                uri,
                null,
                null,
                sourceId,
                MediaPlaybackType.Playlist,
                IsPlayable: true,
                IsBrowsable: false);
        }

        if (mediaType == MediaType.Stream)
        {
            return new BrowseEntry(
                name,
                null,
                BrowseEntryKind.Stream,
                protocol,
                uri,
                null,
                null,
                sourceId,
                MediaPlaybackType.Unknown,
                IsPlayable: true,
                IsBrowsable: false);
        }

        MediaPlaybackType playbackType = FilesHelpers.GetMediaTypeForExtension(extension);
        if (!string.IsNullOrEmpty(extension) && playbackType == MediaPlaybackType.Unknown)
        {
            return null;
        }

        return new BrowseEntry(
            name,
            null,
            playbackType == MediaPlaybackType.Playlist ? BrowseEntryKind.Playlist : BrowseEntryKind.MediaFile,
            protocol,
            uri,
            null,
            null,
            sourceId,
            playbackType,
            IsPlayable: true,
            IsBrowsable: false);
    }

    private async Task<NetworkBrowseResult> BrowseHttpOrWebDavFallbackAsync(
        Uri uri,
        NetworkProtocol protocol,
        string? username,
        string? password,
        string? sourceId,
        TimeSpan timeout,
        HashSet<string>? allowedExtensionSet,
        CancellationToken cancellationToken)
    {
        NetworkBrowseResult webDavResult = await BrowseWebDavAsync(uri, protocol, username, password, sourceId, timeout, allowedExtensionSet, cancellationToken);
        if (webDavResult.IsSuccess || webDavResult.ErrorKind == NetworkBrowseErrorKind.AuthenticationFailed)
        {
            return webDavResult;
        }

        return await BrowseHtmlDirectoryAsync(uri, protocol, username, password, sourceId, timeout, allowedExtensionSet, cancellationToken);
    }

    private async Task<NetworkBrowseResult> BrowseWebDavAsync(
        Uri uri,
        NetworkProtocol protocol,
        string? username,
        string? password,
        string? sourceId,
        TimeSpan timeout,
        HashSet<string>? allowedExtensionSet,
        CancellationToken cancellationToken)
    {
        using HttpClient client = CreateHttpClient(username, password, timeout);
        using var request = new HttpRequestMessage(PropfindMethod, uri);
        request.Headers.Add("Depth", "1");
        request.Content = new StringContent(
            """<?xml version="1.0" encoding="utf-8"?><d:propfind xmlns:d="DAV:"><d:prop><d:displayname/><d:resourcetype/><d:getcontenttype/></d:prop></d:propfind>""",
            Encoding.UTF8,
            "application/xml");

        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return NetworkBrowseResult.Failure(
                    NetworkBrowseErrorKind.AuthenticationFailed,
                    "Authentication required or rejected by server.");
            }

            if (response.StatusCode != HttpStatusCode.MultiStatus)
            {
                return NetworkBrowseResult.Failure(
                    NetworkBrowseErrorKind.Unreachable,
                    $"Server returned HTTP {(int)response.StatusCode} instead of 207 Multi-Status.");
            }

            string? mediaType = response.Content.Headers.ContentType?.MediaType;
            if (string.Equals(mediaType, "text/html", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(mediaType, "application/xhtml+xml", StringComparison.OrdinalIgnoreCase))
            {
                return NetworkBrowseResult.Failure(
                    NetworkBrowseErrorKind.Unreachable,
                    "Server returned HTML instead of a WebDAV Multi-Status response.");
            }

            string xml = await response.Content.ReadAsStringAsync(cancellationToken);
            IReadOnlyList<BrowseEntry> entries = ParseWebDavMultiStatus(xml, uri, protocol, sourceId, allowedExtensionSet);
            return NetworkBrowseResult.Success(entries);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return NetworkBrowseResult.Failure(
                NetworkBrowseErrorKind.Timeout,
                "Timed out waiting for WebDAV response.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Xml.XmlException)
        {
            _logger.LogWarning(ex, "WebDAV browse failed for host '{Host}'.", uri.Host);
            return NetworkBrowseResult.Failure(NetworkBrowseErrorKind.Unreachable, ex.Message);
        }
    }

    private async Task<NetworkBrowseResult> BrowseHtmlDirectoryAsync(
        Uri uri,
        NetworkProtocol protocol,
        string? username,
        string? password,
        string? sourceId,
        TimeSpan timeout,
        HashSet<string>? allowedExtensionSet,
        CancellationToken cancellationToken)
    {
        using HttpClient client = CreateHttpClient(username, password, timeout);
        try
        {
            using HttpResponseMessage response = await client.GetAsync(uri, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return NetworkBrowseResult.Failure(
                    NetworkBrowseErrorKind.AuthenticationFailed,
                    "Authentication required or rejected by server.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return NetworkBrowseResult.Failure(
                    NetworkBrowseErrorKind.Unreachable,
                    $"Server returned HTTP {(int)response.StatusCode}.");
            }

            string? mediaType = response.Content.Headers.ContentType?.MediaType;
            if (!string.Equals(mediaType, "text/html", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(mediaType, "application/xhtml+xml", StringComparison.OrdinalIgnoreCase))
            {
                return NetworkBrowseResult.Success(Array.Empty<BrowseEntry>());
            }

            string html = await response.Content.ReadAsStringAsync(cancellationToken);
            IReadOnlyList<BrowseEntry> entries = ParseHtmlLinks(html, uri, protocol, sourceId, allowedExtensionSet);
            return NetworkBrowseResult.Success(entries);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return NetworkBrowseResult.Failure(
                NetworkBrowseErrorKind.Timeout,
                "Timed out waiting for HTTP response.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "HTTP browse failed for host '{Host}'.", uri.Host);
            return NetworkBrowseResult.Failure(NetworkBrowseErrorKind.Unreachable, ex.Message);
        }
    }

    private static HttpClient CreateHttpClient(string? username, string? password, TimeSpan timeout)
    {
        var handler = new HttpClientHandler();
        if (!string.IsNullOrEmpty(username))
        {
            handler.Credentials = new NetworkCredential(username, password ?? string.Empty);
        }

        var client = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = timeout > TimeSpan.Zero ? timeout : TimeSpan.FromSeconds(8)
        };
        if (!string.IsNullOrEmpty(username))
        {
            string raw = $"{username}:{password ?? string.Empty}";
            string token = Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        }

        return client;
    }

    private static IReadOnlyList<BrowseEntry> ParseWebDavMultiStatus(
        string xml,
        Uri baseUri,
        NetworkProtocol protocol,
        string? sourceId,
        HashSet<string>? allowedExtensionSet)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            throw new System.Xml.XmlException("Empty WebDAV response body.");
        }

        var doc = XDocument.Parse(xml);
        XElement? root = doc.Root;
        if (root is null ||
            !string.Equals(root.Name.LocalName, "multistatus", StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrEmpty(root.Name.NamespaceName) &&
             !string.Equals(root.Name.NamespaceName, "DAV:", StringComparison.OrdinalIgnoreCase)))
        {
            throw new System.Xml.XmlException("Response root element is not a WebDAV multistatus element.");
        }

        var entries = new List<BrowseEntry>();
        string basePathNormalized = NormalizePath(baseUri.AbsolutePath);

        foreach (XElement responseEl in doc.Descendants())
        {
            if (!string.Equals(responseEl.Name.LocalName, "response", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? href = FindFirstDescendantValue(responseEl, "href");
            if (string.IsNullOrWhiteSpace(href) ||
                !Uri.TryCreate(baseUri, href, out Uri? entryUri) ||
                !string.Equals(entryUri.Scheme, baseUri.Scheme, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(entryUri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Uri sanitized = SanitizeUri(entryUri);
            if (string.Equals(NormalizePath(sanitized.AbsolutePath), basePathNormalized, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            bool isCollection = HasDescendantNamed(responseEl, "collection") ||
                                sanitized.AbsolutePath.EndsWith('/');
            string? displayName = FindFirstDescendantValue(responseEl, "displayname");
            string name = !string.IsNullOrWhiteSpace(displayName)
                ? displayName.Trim()
                : GetFallbackEntryName(sanitized);

            if (isCollection)
            {
                entries.Add(new BrowseEntry(
                    name,
                    null,
                    BrowseEntryKind.Folder,
                    protocol,
                    sanitized,
                    null,
                    null,
                    sourceId,
                    MediaPlaybackType.Unknown,
                    IsPlayable: false,
                    IsBrowsable: true));
            }
            else
            {
                string ext = Path.GetExtension(sanitized.AbsolutePath);
                MediaPlaybackType playbackType = FilesHelpers.GetMediaTypeForExtension(ext);
                if (allowedExtensionSet is not null)
                {
                    if (string.IsNullOrEmpty(ext) || !allowedExtensionSet.Contains(ext))
                    {
                        continue;
                    }
                }
                else if (!string.IsNullOrEmpty(ext) && playbackType == MediaPlaybackType.Unknown)
                {
                    continue;
                }

                entries.Add(new BrowseEntry(
                    name,
                    allowedExtensionSet is not null ? ext : null,
                    playbackType == MediaPlaybackType.Playlist ? BrowseEntryKind.Playlist : BrowseEntryKind.MediaFile,
                    protocol,
                    sanitized,
                    null,
                    null,
                    sourceId,
                    playbackType,
                    IsPlayable: true,
                    IsBrowsable: false));
            }
        }

        return entries;
    }

    private static IReadOnlyList<BrowseEntry> ParseHtmlLinks(
        string html,
        Uri baseUri,
        NetworkProtocol protocol,
        string? sourceId,
        HashSet<string>? allowedExtensionSet)
    {
        var entries = new List<BrowseEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string basePath = NormalizePath(baseUri.AbsolutePath);
        string basePrefix = basePath == "/" ? "/" : basePath + "/";

        foreach (Match tagMatch in AnchorTagRegex().Matches(html))
        {
            string? rawAttrHref = null;
            foreach (Match attrMatch in HtmlAttributeRegex().Matches(tagMatch.Groups["attrs"].Value))
            {
                if (string.Equals(attrMatch.Groups["name"].Value, "href", StringComparison.OrdinalIgnoreCase))
                {
                    Group valGroup = attrMatch.Groups["val"];
                    if (valGroup.Success)
                    {
                        rawAttrHref = valGroup.Value;
                    }

                    break;
                }
            }

            if (string.IsNullOrEmpty(rawAttrHref))
            {
                continue;
            }

            string rawHref = WebUtility.HtmlDecode(rawAttrHref).Trim();
            if (string.IsNullOrWhiteSpace(rawHref) ||
                rawHref.StartsWith('#') ||
                rawHref.StartsWith('?') ||
                rawHref.StartsWith("..", StringComparison.Ordinal))
            {
                continue;
            }

            if (!Uri.TryCreate(baseUri, rawHref, out Uri? childUri) ||
                !string.Equals(childUri.Scheme, baseUri.Scheme, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(childUri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase) ||
                childUri.Port != baseUri.Port)
            {
                continue;
            }

            Uri sanitized = SanitizeUri(childUri);
            string normalizedChildPath = NormalizePath(sanitized.AbsolutePath);
            if (!normalizedChildPath.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase) ||
                normalizedChildPath.Length <= basePrefix.Length ||
                !seen.Add(sanitized.AbsoluteUri))
            {
                continue;
            }

            bool isFolder = sanitized.AbsolutePath.EndsWith('/');
            string name = GetFallbackEntryName(sanitized);
            if (isFolder)
            {
                entries.Add(new BrowseEntry(
                    name,
                    null,
                    BrowseEntryKind.Folder,
                    protocol,
                    sanitized,
                    null,
                    null,
                    sourceId,
                    MediaPlaybackType.Unknown,
                    IsPlayable: false,
                    IsBrowsable: true));
            }
            else
            {
                string ext = Path.GetExtension(sanitized.AbsolutePath);
                MediaPlaybackType playbackType = FilesHelpers.GetMediaTypeForExtension(ext);
                if (allowedExtensionSet is not null)
                {
                    if (string.IsNullOrEmpty(ext) || !allowedExtensionSet.Contains(ext))
                    {
                        continue;
                    }
                }
                else if (playbackType == MediaPlaybackType.Unknown)
                {
                    continue;
                }

                entries.Add(new BrowseEntry(
                    name,
                    allowedExtensionSet is not null ? ext : null,
                    playbackType == MediaPlaybackType.Playlist ? BrowseEntryKind.Playlist : BrowseEntryKind.MediaFile,
                    protocol,
                    sanitized,
                    null,
                    null,
                    sourceId,
                    playbackType,
                    IsPlayable: true,
                    IsBrowsable: false));
            }
        }

        return entries;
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
            if (string.IsNullOrWhiteSpace(rawExt))
            {
                continue;
            }

            string trimmed = rawExt.Trim();
            set.Add(trimmed.StartsWith('.') ? trimmed : "." + trimmed);
        }

        return set;
    }

    private static string? FindFirstDescendantValue(XElement parent, string localName)
    {
        foreach (XElement el in parent.Descendants())
        {
            if (string.Equals(el.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase))
            {
                return el.Value;
            }
        }

        return null;
    }

    private static bool HasDescendantNamed(XElement parent, string localName)
    {
        foreach (XElement el in parent.Descendants())
        {
            if (string.Equals(el.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string NormalizePath(string path) =>
        path.TrimEnd('/') is { Length: > 0 } trimmed ? trimmed : "/";

    private static Uri SanitizeUri(Uri uri)
    {
        if (string.IsNullOrEmpty(uri.UserInfo))
        {
            return uri;
        }

        var builder = new UriBuilder(uri)
        {
            UserName = string.Empty,
            Password = string.Empty
        };
        return builder.Uri;
    }

    private static NetworkProtocol InferProtocol(Uri uri) => uri.Scheme.ToLowerInvariant() switch
    {
        "smb" => NetworkProtocol.Smb,
        "ftp" => NetworkProtocol.Ftp,
        "https" => NetworkProtocol.Https,
        "upnp" => NetworkProtocol.Upnp,
        _ => NetworkProtocol.Http
    };

    private static string GetFallbackEntryName(Uri uri)
    {
        string trimmed = uri.AbsolutePath.TrimEnd('/');
        if (string.IsNullOrEmpty(trimmed))
        {
            return uri.Host;
        }

        int slash = trimmed.LastIndexOf('/');
        string last = slash >= 0 ? trimmed[(slash + 1)..] : trimmed;
        return string.IsNullOrEmpty(last) ? uri.Host : Uri.UnescapeDataString(last);
    }
}
