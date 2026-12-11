using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.Factories;

public class MediaViewModelFactoryTests
{
    private static MediaViewModelFactory CreateFactory(LibraryContext libraryContext) =>
        new(new MediaSourceFactory(new FilesService(NullLogger<FilesService>.Instance)), libraryContext);

    private static MediaViewModel CreateMedia(string location) =>
        new(new UriMediaSource(new Uri(location)));

    [Test]
    public async Task GetOrCreate_MatchesMusicLibrarySongCaseInsensitively()
    {
        var song = CreateMedia("https://example.com/Music/Track01.mp3");
        var libraryContext = new LibraryContext
        {
            Music = new MusicLibrary(
                new[] { song },
                new Dictionary<string, AlbumViewModel>(),
                new Dictionary<string, ArtistViewModel>(),
                Array.Empty<string>(),
                new AlbumViewModel(),
                new ArtistViewModel())
        };
        var factory = CreateFactory(libraryContext);

        MediaViewModel resolved = factory.GetOrCreate("HTTPS://EXAMPLE.COM/MUSIC/TRACK01.MP3");

        await Assert.That(resolved).IsSameReferenceAs(song);
    }

    [Test]
    public async Task GetOrCreate_MatchesVideosLibraryVideoCaseInsensitively()
    {
        var video = CreateMedia("https://example.com/Videos/Clip01.mp4");
        var libraryContext = new LibraryContext
        {
            Videos = new VideosLibrary(new[] { video })
        };
        var factory = CreateFactory(libraryContext);

        MediaViewModel resolved = factory.GetOrCreate("https://example.com/videos/clip01.mp4");

        await Assert.That(resolved).IsSameReferenceAs(video);
    }

    [Test]
    public async Task GetOrCreate_WhenDuplicateLocationsExist_ReturnsFirstMatch()
    {
        var first = CreateMedia("https://example.com/Videos/Dup.mp4");
        var second = CreateMedia("https://example.com/videos/dup.mp4");
        var libraryContext = new LibraryContext
        {
            Videos = new VideosLibrary(new[] { first, second })
        };
        var factory = CreateFactory(libraryContext);

        MediaViewModel resolved = factory.GetOrCreate("https://example.com/VIDEOS/DUP.MP4");

        await Assert.That(resolved).IsSameReferenceAs(first);
    }

    [Test]
    public async Task GetOrCreate_WhenLibrarySnapshotReplaced_UsesUpdatedSnapshot()
    {
        var original = CreateMedia("https://example.com/Videos/Episode1.mp4");
        var replacement = CreateMedia("https://example.com/Videos/Episode1.mp4");
        var libraryContext = new LibraryContext
        {
            Videos = new VideosLibrary(new[] { original })
        };
        var factory = CreateFactory(libraryContext);

        await Assert.That(factory.GetOrCreate(original.Location)).IsSameReferenceAs(original);

        libraryContext.Videos = new VideosLibrary(new[] { replacement });

        await Assert.That(factory.GetOrCreate(original.Location)).IsSameReferenceAs(replacement);
    }
}
