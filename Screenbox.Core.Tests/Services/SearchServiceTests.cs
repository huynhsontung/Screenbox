using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.Services;

[NotInParallel("DefaultMessenger")]
public sealed class SearchServiceTests
{
    private static MediaViewModel CreateMedia(string name) =>
        new(new UriMediaSource(new Uri($"https://example.com/{Uri.EscapeDataString(name)}.mp3"))) { Name = name };

    private static PlaylistViewModel CreatePlaylist(string name, IMessenger messenger)
    {
        var libraryContext = new LibraryContext();
        var mediaFactory = new MediaViewModelFactory(
            new MediaSourceFactory(new RecordingFilesService()),
            libraryContext);
        var playlist = new PlaylistViewModel(
            new StubPlaylistService(),
            null!,
            mediaFactory,
            NullLogger<PlaylistViewModel>.Instance,
            messenger);
        playlist.Name = name;
        return playlist;
    }

    [Test]
    public async Task SearchLocalLibrary_MatchesAcrossAllCategories_CaseInsensitively()
    {
        var messenger = new StrongReferenceMessenger();
        var song = CreateMedia("Midnight Rock");
        var video = CreateMedia("Rock Concert 2025");
        var album = new AlbumViewModel("Classic ROCK Hits", "Artist 1", messenger);
        var artist = new ArtistViewModel("The Rockers", messenger);
        var playlist = CreatePlaylist("Workout rock Mix", messenger);

        var libraryContext = new LibraryContext
        {
            Music = new MusicLibrary(
                (MediaViewModel[])[song],
                new Dictionary<string, AlbumViewModel> { ["a1"] = album },
                new Dictionary<string, ArtistViewModel> { ["ar1"] = artist },
                [],
                new AlbumViewModel(string.Empty, string.Empty, messenger),
                new ArtistViewModel(string.Empty, messenger)),
            Videos = new VideosLibrary((MediaViewModel[])[video])
        };
        var playlistsContext = new PlaylistsContext();
        playlistsContext.Playlists.Add(playlist);

        var service = new SearchService(libraryContext, playlistsContext);

        SearchResult result = service.SearchLocalLibrary("ROCK");

        await Assert.That(result.Query).IsEqualTo("ROCK");
        await Assert.That(result.HasItems).IsTrue();
        await Assert.That(result.Songs).HasSingleItem();
        await Assert.That(result.Songs[0]).IsSameReferenceAs(song);
        await Assert.That(result.Videos).HasSingleItem();
        await Assert.That(result.Videos[0]).IsSameReferenceAs(video);
        await Assert.That(result.Albums).HasSingleItem();
        await Assert.That(result.Albums[0]).IsSameReferenceAs(album);
        await Assert.That(result.Artists).HasSingleItem();
        await Assert.That(result.Artists[0]).IsSameReferenceAs(artist);
        await Assert.That(result.Playlists).HasSingleItem();
        await Assert.That(result.Playlists[0]).IsSameReferenceAs(playlist);
    }

    [Test]
    public async Task SearchLocalLibrary_OrdersMatchesByEarlierIndexFirst()
    {
        var messenger = new StrongReferenceMessenger();
        var songLate = CreateMedia("Dark Star");
        var songEarly = CreateMedia("Starlight");
        var songMid = CreateMedia("A Star Is Born");

        var libraryContext = new LibraryContext
        {
            Music = new MusicLibrary(
                (MediaViewModel[])[songLate, songEarly, songMid],
                new Dictionary<string, AlbumViewModel>(),
                new Dictionary<string, ArtistViewModel>(),
                [],
                new AlbumViewModel(string.Empty, string.Empty, messenger),
                new ArtistViewModel(string.Empty, messenger))
        };
        var service = new SearchService(libraryContext, new PlaylistsContext());

        SearchResult result = service.SearchLocalLibrary("star");

        await Assert.That(result.Songs.Count).IsEqualTo(3);
        await Assert.That(result.Songs[0]).IsSameReferenceAs(songEarly);
        await Assert.That(result.Songs[1]).IsSameReferenceAs(songMid);
        await Assert.That(result.Songs[2]).IsSameReferenceAs(songLate);
    }

    [Test]
    public async Task SearchLocalLibrary_HandlesSpecialCharactersAndDuplicateNames()
    {
        var messenger = new StrongReferenceMessenger();
        var song1 = CreateMedia("C++ & Rock [2024] (Live)");
        var song2 = CreateMedia("C++ & Rock [2024] (Live)");

        var libraryContext = new LibraryContext
        {
            Music = new MusicLibrary(
                (MediaViewModel[])[song1, song2],
                new Dictionary<string, AlbumViewModel>(),
                new Dictionary<string, ArtistViewModel>(),
                [],
                new AlbumViewModel(string.Empty, string.Empty, messenger),
                new ArtistViewModel(string.Empty, messenger))
        };
        var service = new SearchService(libraryContext, new PlaylistsContext());

        SearchResult result = service.SearchLocalLibrary("C++ & Rock [2024]");
        SearchResult noMatch = service.SearchLocalLibrary("Nonexistent_Track");

        await Assert.That(result.Songs.Count).IsEqualTo(2);
        await Assert.That(noMatch.HasItems).IsFalse();
    }

    [Test]
    public async Task GetSuggestions_EmptyOrWhitespaceQuery_ReturnsEmpty()
    {
        var messenger = new StrongReferenceMessenger();
        var libraryContext = new LibraryContext
        {
            Music = new MusicLibrary(
                (MediaViewModel[])[CreateMedia("Sample Song")],
                new Dictionary<string, AlbumViewModel>(),
                new Dictionary<string, ArtistViewModel>(),
                [],
                new AlbumViewModel(string.Empty, string.Empty, messenger),
                new ArtistViewModel(string.Empty, messenger))
        };
        var service = new SearchService(libraryContext, new PlaylistsContext());

        await Assert.That(service.GetSuggestions(string.Empty)).IsEmpty();
        await Assert.That(service.GetSuggestions("   \t  ")).IsEmpty();
    }

    [Test]
    public async Task GetSuggestions_RespectsCategoryAndTotalCaps()
    {
        var messenger = new StrongReferenceMessenger();
        var songs = Enumerable.Range(1, 10).Select(i => CreateMedia($"Alpha Song {i}")).ToList();
        var videos = Enumerable.Range(1, 10).Select(i => CreateMedia($"Alpha Video {i}")).ToList();
        var albums = Enumerable.Range(1, 10).ToDictionary(
            i => $"al{i}",
            i => new AlbumViewModel($"Alpha Album {i}", "Artist", messenger));
        var libraryContext = new LibraryContext
        {
            Music = new MusicLibrary(
                songs,
                albums,
                new Dictionary<string, ArtistViewModel>(),
                [],
                new AlbumViewModel(string.Empty, string.Empty, messenger),
                new ArtistViewModel(string.Empty, messenger)),
            Videos = new VideosLibrary(videos)
        };
        var service = new SearchService(libraryContext, new PlaylistsContext());

        IReadOnlyList<SearchSuggestion> suggestions = service.GetSuggestions("  Alpha  ");

        await Assert.That(suggestions.Count).IsEqualTo(10);
        await Assert.That(suggestions.Count(s => s.Type == SearchSuggestionType.Song)).IsLessThanOrEqualTo(6);
        await Assert.That(suggestions.Count(s => s.Type == SearchSuggestionType.Video)).IsLessThanOrEqualTo(6);
        await Assert.That(suggestions.Count(s => s.Type == SearchSuggestionType.Album)).IsLessThanOrEqualTo(6);
    }

    [Test]
    public async Task GetSuggestions_SingleWordAndMultiWordRanking_AndNoMatchFallback()
    {
        var messenger = new StrongReferenceMessenger();
        var songWordStart = CreateMedia("My Star Song");
        var songWordMid = CreateMedia("Superstar Song");
        var songMulti = CreateMedia("Dark Star Rising");
        var libraryContext = new LibraryContext
        {
            Music = new MusicLibrary(
                (MediaViewModel[])[songWordMid, songWordStart, songMulti],
                new Dictionary<string, AlbumViewModel>(),
                new Dictionary<string, ArtistViewModel>(),
                [],
                new AlbumViewModel(string.Empty, string.Empty, messenger),
                new ArtistViewModel(string.Empty, messenger))
        };
        var service = new SearchService(libraryContext, new PlaylistsContext());

        IReadOnlyList<SearchSuggestion> singleWord = service.GetSuggestions("star");
        IReadOnlyList<SearchSuggestion> multiWord = service.GetSuggestions("dark star");
        IReadOnlyList<SearchSuggestion> none = service.GetSuggestions("  zzzz_no_match  ");

        await Assert.That(singleWord[0].Text).IsEqualTo("My Star Song");
        await Assert.That(multiWord).HasSingleItem();
        await Assert.That(multiWord[0].Text).IsEqualTo("Dark Star Rising");
        await Assert.That(none).HasSingleItem();
        await Assert.That(none[0].Type).IsEqualTo(SearchSuggestionType.None);
        await Assert.That(none[0].Text).IsEqualTo("zzzz_no_match");
        await Assert.That(none[0].Data).IsNull();
    }
}
