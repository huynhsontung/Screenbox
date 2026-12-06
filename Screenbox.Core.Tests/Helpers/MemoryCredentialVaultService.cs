using System;
using System.Collections.Generic;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Helpers;

public sealed class MemoryCredentialVaultService : ICredentialVaultService
{
    private readonly Dictionary<(string Key, string Username), string> _secrets = new();

    public IReadOnlyDictionary<(string Key, string Username), string> StoredSecrets => _secrets;

    public void SaveSecret(string key, string username, string secret)
    {
        RemoveSecret(key);
        string effectiveUser = string.IsNullOrWhiteSpace(username) ? "default" : username.Trim();
        _secrets[(key, effectiveUser)] = secret;
    }

    public string? TryGetSecret(string key, string username)
    {
        string effectiveUser = string.IsNullOrWhiteSpace(username) ? "default" : username.Trim();
        return _secrets.TryGetValue((key, effectiveUser), out string? secret) ? secret : null;
    }

    public void RemoveSecret(string key)
    {
        var keysToRemove = new List<(string Key, string Username)>();
        foreach (var pair in _secrets)
        {
            if (string.Equals(pair.Key.Key, key, StringComparison.Ordinal))
            {
                keysToRemove.Add(pair.Key);
            }
        }

        foreach (var k in keysToRemove)
        {
            _secrets.Remove(k);
        }
    }
}
