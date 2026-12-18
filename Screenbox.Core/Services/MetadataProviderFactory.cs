using System;
using System.Collections.Generic;
using System.Net.Http;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;

namespace Screenbox.Core.Services;

/// <inheritdoc cref="IMetadataProviderFactory"/>
public sealed partial class MetadataProviderFactory : IMetadataProviderFactory
{
    /// <summary>
    /// Identifies this app to metadata providers. Jikan asks callers to identify themselves;
    /// AniList and TMDB do not require it, but sending one is good API etiquette. The URL is
    /// where an API operator can reach whoever maintains this build, so it must point at this
    /// fork - not at the original Screenbox project, which does not send these requests.
    /// </summary>
    internal const string UserAgent = "ScreenboxEnhanced/1.0 (+https://github.com/KayTwoOne/ScreenboxEnhanced)";

    private static readonly TimeSpan ClientTimeout = TimeSpan.FromSeconds(30);

    private readonly LibrarySettingsContext _librarySettings;
    private readonly ILoggerFactory _loggerFactory;

    private readonly Lazy<HttpClient> _client = new(() =>
    {
        HttpClient client = new() { Timeout = ClientTimeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return client;
    });

    public MetadataProviderFactory(LibrarySettingsContext librarySettings, ILoggerFactory loggerFactory)
    {
        _librarySettings = librarySettings;
        _loggerFactory = loggerFactory;
    }

    /// <inheritdoc/>
    public IReadOnlyList<IMetadataProvider> GetEnabledProviders()
    {
        bool useAniList = _librarySettings.MetadataUseAniList;
        bool useJikan = _librarySettings.MetadataUseJikan;
        bool useTmdb = _librarySettings.MetadataUseTmdb;

        if (!useAniList && !useJikan && !useTmdb)
        {
            // Nothing enabled - not even the shared HttpClient gets created.
            return Array.Empty<IMetadataProvider>();
        }

        HttpClient client = _client.Value;
        List<IMetadataProvider> providers = new(3);

        if (useAniList)
        {
            providers.Add(new AniListMetadataProvider(client, _loggerFactory.CreateLogger<AniListMetadataProvider>()));
        }

        if (useJikan)
        {
            providers.Add(new JikanMetadataProvider(client, _loggerFactory.CreateLogger<JikanMetadataProvider>()));
        }

        if (useTmdb)
        {
            providers.Add(new TmdbMetadataProvider(
                client, _librarySettings.TmdbApiKey, _loggerFactory.CreateLogger<TmdbMetadataProvider>()));
        }

        return providers;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_client.IsValueCreated) _client.Value.Dispose();
    }
}
