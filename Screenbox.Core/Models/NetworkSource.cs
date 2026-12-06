using System;
using Screenbox.Core.Enums;

namespace Screenbox.Core.Models;

/// <summary>
/// Represents a user-configured network media source persisted without secrets.
/// </summary>
public sealed record NetworkSource(
    string Id,
    string Name,
    NetworkProtocol Protocol,
    string Host,
    string ShareOrPath,
    int? Port,
    string? Username,
    bool IsPinned,
    DateTimeOffset LastAccessedUtc)
{
    /// <summary>
    /// Gets the default port associated with <see cref="Protocol"/>, or <see langword="null"/> if none applies.
    /// </summary>
    public static int? GetDefaultPort(NetworkProtocol protocol) => protocol switch
    {
        NetworkProtocol.Smb => 445,
        NetworkProtocol.Http => 80,
        NetworkProtocol.Https => 443,
        NetworkProtocol.Ftp => 21,
        NetworkProtocol.WebDav => 80,
        _ => null
    };

    /// <summary>
    /// Gets the effective port for this network source.
    /// </summary>
    public int? EffectivePort => Port ?? GetDefaultPort(Protocol);

    /// <summary>
    /// Builds a sanitized <see cref="Uri"/> for this source without embedding usernames or passwords.
    /// Custom-port HTTPS/TLS WebDAV endpoints (for example <c>:8443</c> or <c>:5006</c>) should use
    /// <see cref="NetworkProtocol.Https"/>, which falls back to WebDAV <c>PROPFIND</c> over TLS.
    /// </summary>
    public Uri? ToSanitizedUri()
    {
        if (string.IsNullOrWhiteSpace(Host))
        {
            return null;
        }

        string scheme = Protocol switch
        {
            NetworkProtocol.Smb => "smb",
            NetworkProtocol.Http => "http",
            NetworkProtocol.Https => "https",
            NetworkProtocol.Ftp => "ftp",
            NetworkProtocol.WebDav => Port == 443 ? "https" : "http",
            NetworkProtocol.Upnp => "http",
            _ => "http"
        };

        string cleanHost = Host.Trim();
        if (cleanHost.Contains(':') && !cleanHost.StartsWith('[') && !cleanHost.EndsWith(']'))
        {
            cleanHost = $"[{cleanHost}]";
        }

        string trimmedPath = ShareOrPath.Trim().Replace('\\', '/').TrimStart('/');
        string portSegment = Port.HasValue ? $":{Port.Value}" : string.Empty;
        string pathSegment = string.IsNullOrEmpty(trimmedPath) ? "/" : $"/{trimmedPath}";
        string uriString = $"{scheme}://{cleanHost}{portSegment}{pathSegment}";

        return Uri.TryCreate(uriString, UriKind.Absolute, out Uri? uri) ? uri : null;
    }
}
