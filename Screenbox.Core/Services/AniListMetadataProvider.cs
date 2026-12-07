using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Models.Serialization;

namespace Screenbox.Core.Services;

/// <summary>
/// <see cref="IMetadataProvider"/> backed by AniList's public GraphQL endpoint. No API key is
/// required and rates are unauthenticated. AniList reports a failed query as HTTP 200 with a
/// populated "errors" array rather than a non-2xx status, so success is determined from the
/// response body, never from the status line alone.
/// </summary>
public sealed partial class AniListMetadataProvider : IMetadataProvider
{
    private const string Endpoint = "https://graphql.anilist.co";

    private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(15);

    private const string SearchQuery =
        """
        query ($q: String) {
          Page(perPage: 5) {
            media(search: $q, type: ANIME) {
              id
              title { romaji english }
              description
              startDate { year }
              coverImage { extraLarge large }
              format
              episodes
            }
          }
        }
        """;

    // [GeneratedRegex] rather than RegexOptions.Compiled: this project sets IsAotCompatible,
    // and Compiled silently falls back to the interpreter under NativeAOT.
    [GeneratedRegex("<[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex HtmlTagRegex();

    private readonly HttpClient _client;
    private readonly ILogger<AniListMetadataProvider> _logger;
    private readonly TimeSpan _requestTimeout;

    /// <inheritdoc />
    public string Name => "anilist";

    public AniListMetadataProvider(
        HttpClient client,
        ILogger<AniListMetadataProvider>? logger = null,
        TimeSpan? requestTimeout = null)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _logger = logger ?? NullLogger<AniListMetadataProvider>.Instance;
        _requestTimeout = requestTimeout ?? DefaultRequestTimeout;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct) => QueryAsync(SearchQuery, query, ct);

    /// <summary>
    /// Finds an entry's cover by its AniList id, for a show whose poster has no web address of its own: one scraped
    /// before addresses were kept, or one the user chose from a file. Null when the id is unknown or the request fails.
    /// </summary>
    public async Task<string?> GetPosterUrlAsync(string id, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int number)) return null;

        // The id is a number from the app's own cache, so it goes into the query text and the search's models are reused.
        string byId = $$"""query { Page(perPage: 1) { media(id: {{number}}, type: ANIME) { id title { romaji english } coverImage { extraLarge large } } } }""";
        IReadOnlyList<MetadataMatch> found = await QueryAsync(byId, "id " + id, ct).ConfigureAwait(false);
        return found.Count > 0 ? found[0].PosterUrl : null;
    }

    private async Task<IReadOnlyList<MetadataMatch>> QueryAsync(string graphQuery, string query, CancellationToken ct)
    {
        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(_requestTimeout);

        try
        {
            AniListRequest requestBody = new()
            {
                Query = graphQuery,
                Variables = new AniListVariables { Q = query }
            };

            string requestJson = JsonSerializer.Serialize(requestBody, MetadataJsonContext.Default.AniListRequest);
            using StringContent content = new(requestJson, Encoding.UTF8, "application/json");

            using HttpResponseMessage response = await _client
                .PostAsync(Endpoint, content, timeoutCts.Token)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "AniList search for '{Query}' failed with status code {StatusCode}.",
                    query, (int)response.StatusCode);
                return Array.Empty<MetadataMatch>();
            }

            string responseBody = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);

            AniListResponse? envelope;
            try
            {
                envelope = JsonSerializer.Deserialize(responseBody, MetadataJsonContext.Default.AniListResponse);
            }
            catch (JsonException e)
            {
                _logger.LogWarning(e, "AniList search for '{Query}' returned a malformed response body.", query);
                return Array.Empty<MetadataMatch>();
            }

            // The trap: AniList answers a failed GraphQL query with HTTP 200 and an "errors"
            // array, with "data" absent or null. Check for that independently of the status code.
            if (envelope?.Errors is { Count: > 0 } errors)
            {
                string messages = string.Join("; ", errors.Select(e => e.Message ?? "unknown error"));
                _logger.LogWarning("AniList search for '{Query}' returned errors: {Errors}", query, messages);
                return Array.Empty<MetadataMatch>();
            }

            List<AniListMedia>? media = envelope?.Data?.Page?.Media;
            if (media is null || media.Count == 0)
            {
                return Array.Empty<MetadataMatch>();
            }

            List<MetadataMatch> matches = new(media.Count);
            foreach (AniListMedia item in media)
            {
                string? title = !string.IsNullOrWhiteSpace(item.Title?.English)
                    ? item.Title!.English
                    : item.Title?.Romaji;

                if (string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                matches.Add(new MetadataMatch(
                    item.Id.ToString(CultureInfo.InvariantCulture),
                    title!,
                    StripHtml(item.Description),
                    item.StartDate?.Year,
                    PickCoverUrl(item.CoverImage),
                    Format: MediaFormats.Parse(item.Format),
                    Episodes: item.Episodes));
            }

            return matches;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The caller cancelled - propagate rather than swallowing it.
            throw;
        }
        catch (OperationCanceledException e)
        {
            // Our own request timeout tripped, not the caller's token - treat as a failed search.
            _logger.LogWarning(e, "AniList search for '{Query}' timed out.", query);
            return Array.Empty<MetadataMatch>();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "AniList search for '{Query}' failed unexpectedly.", query);
            return Array.Empty<MetadataMatch>();
        }
    }

    /// <summary>
    /// The best cover AniList offers: <c>extraLarge</c>, falling back to <c>large</c> (a 230x325
    /// image, soft once shown whole on a card) when an entry has none or it is blank.
    /// </summary>
    private static string? PickCoverUrl(AniListCoverImage? cover) =>
        !string.IsNullOrWhiteSpace(cover?.ExtraLarge) ? cover!.ExtraLarge : cover?.Large;

    private static string? StripHtml(string? html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return html;
        }

        string withoutTags = HtmlTagRegex().Replace(html, string.Empty);
        return WebUtility.HtmlDecode(withoutTags).Trim();
    }
}
