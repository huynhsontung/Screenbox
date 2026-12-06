using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using Windows.Security.Credentials;

namespace Screenbox.Core.Services;

/// <summary>
/// <see cref="ICredentialVaultService"/> implementation backed by <see cref="PasswordVault"/>.
/// </summary>
public sealed class CredentialVaultService : ICredentialVaultService
{
    private const string ResourcePrefix = "Screenbox.NetworkSource/";
    private readonly ILogger<CredentialVaultService> _logger;

    public CredentialVaultService(ILogger<CredentialVaultService> logger)
    {
        _logger = logger;
    }

    public void SaveSecret(string key, string username, string secret)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrEmpty(secret))
        {
            return;
        }

        string resource = BuildResourceName(key);
        string effectiveUser = string.IsNullOrWhiteSpace(username) ? "default" : username.Trim();

        try
        {
            var vault = new PasswordVault();
            RemoveAllForResource(vault, resource);
            vault.Add(new PasswordCredential(resource, effectiveUser, secret));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unable to store network credential in PasswordVault for source {SourceKey}.", key);
        }
    }

    public string? TryGetSecret(string key, string username)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        string resource = BuildResourceName(key);
        string effectiveUser = string.IsNullOrWhiteSpace(username) ? "default" : username.Trim();

        try
        {
            var vault = new PasswordVault();
            PasswordCredential? match = vault.Retrieve(resource, effectiveUser);
            match?.RetrievePassword();
            return match?.Password;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void RemoveSecret(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        try
        {
            var vault = new PasswordVault();
            RemoveAllForResource(vault, BuildResourceName(key));
        }
        catch (Exception)
        {
            // Entry may not exist or vault may be unavailable in unpackaged test hosts.
        }
    }

    private static string BuildResourceName(string key) => string.Concat(ResourcePrefix, key);

    private static void RemoveAllForResource(PasswordVault vault, string resource)
    {
        try
        {
            IReadOnlyList<PasswordCredential> existing = vault.FindAllByResource(resource);
            foreach (PasswordCredential credential in existing)
            {
                vault.Remove(credential);
            }
        }
        catch (Exception)
        {
            // Element not found (0x80070490) when no credentials exist for resource.
        }
    }
}
