namespace Screenbox.Core.Services;

/// <summary>
/// Securely stores and retrieves per-source network credentials outside SQLite and URIs.
/// </summary>
public interface ICredentialVaultService
{
    /// <summary>
    /// Stores or updates a secret associated with <paramref name="key"/> and <paramref name="username"/>.
    /// </summary>
    void SaveSecret(string key, string username, string secret);

    /// <summary>
    /// Retrieves a previously stored secret, or <see langword="null"/> if none exists or vault access is unavailable.
    /// </summary>
    string? TryGetSecret(string key, string username);

    /// <summary>
    /// Removes all secrets associated with <paramref name="key"/>.
    /// </summary>
    void RemoveSecret(string key);
}
