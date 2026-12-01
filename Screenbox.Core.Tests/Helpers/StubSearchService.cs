using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubSearchService : ISearchService
{
    public SearchResult? SearchResultToReturn { get; set; }
    public Func<string, IReadOnlyList<SearchSuggestion>>? SuggestionsFactory { get; set; }
    public IReadOnlyList<SearchSuggestion> SuggestionsToReturn { get; set; } = Array.Empty<SearchSuggestion>();

    public List<string> SearchQueries { get; } = [];
    public List<string> SuggestionQueries { get; } = [];

    public SearchResult SearchLocalLibrary(string query)
    {
        SearchQueries.Add(query);
        return SearchResultToReturn ?? new SearchResult(
            query,
            ImmutableList<MediaViewModel>.Empty,
            ImmutableList<MediaViewModel>.Empty,
            ImmutableList<ArtistViewModel>.Empty,
            ImmutableList<AlbumViewModel>.Empty,
            ImmutableList<PlaylistViewModel>.Empty);
    }

    public IReadOnlyList<SearchSuggestion> GetSuggestions(string query)
    {
        SuggestionQueries.Add(query);
        return SuggestionsFactory is not null ? SuggestionsFactory(query) : SuggestionsToReturn;
    }
}
