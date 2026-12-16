using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.ViewModels;

public class AlbumsPageViewModelTests
{
    /// <summary>
    /// TUnit can resume a test on a different thread than the one <see cref="TestInitializer"/>
    /// ran on, so the dispatcher queue that <see cref="AlbumsPageViewModel"/>'s constructor
    /// requires is not guaranteed to exist on the current thread by the time a test runs.
    /// Re-ensuring it immediately before construction (idempotent, so cheap) is the reliable fix.
    /// </summary>
    private static AlbumsPageViewModel CreateViewModel(LibraryContext libraryContext, LibrarySettingsContext settings)
    {
        DispatcherQueueTestHelper.EnsureDispatcherQueue();
        return new AlbumsPageViewModel(libraryContext, settings, new MediaThumbnailService(new FilesService(NullLogger<FilesService>.Instance), NullLogger<MediaThumbnailService>.Instance));
    }

    [Test]
    public async Task Constructor_ShouldInitializeSortByFromSettings()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage()) { AlbumsSortOrder = AlbumSortOrder.Year };
        var libraryContext = new LibraryContext();
        var vm = CreateViewModel(libraryContext, settings);

        await Assert.That(vm.SortBy).IsEqualTo(AlbumSortOrder.Year);
        await Assert.That(vm.SelectedGenre).IsNull();
    }

    [Test]
    public async Task SortBy_WhenChanged_ShouldUpdatePersistentSettings()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage()) { AlbumsSortOrder = AlbumSortOrder.Title };
        var libraryContext = new LibraryContext();
        var vm = CreateViewModel(libraryContext, settings);

        vm.SortBy = AlbumSortOrder.Artist;

        await Assert.That(settings.AlbumsSortOrder).IsEqualTo(AlbumSortOrder.Artist);
    }

    [Test]
    public async Task SetSortByCommand_WhenExecuted_ShouldUpdateSortByAndSettings()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage()) { AlbumsSortOrder = AlbumSortOrder.Title };
        var libraryContext = new LibraryContext();
        var vm = CreateViewModel(libraryContext, settings);

        vm.SetSortByCommand.Execute(AlbumSortOrder.DateAdded);

        await Assert.That(vm.SortBy).IsEqualTo(AlbumSortOrder.DateAdded);
        await Assert.That(settings.AlbumsSortOrder).IsEqualTo(AlbumSortOrder.DateAdded);
    }

    [Test]
    public async Task SetGenreCommand_WhenExecuted_ShouldUpdateSelectedGenre()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage());
        var libraryContext = new LibraryContext();
        var vm = new AlbumsPageViewModel(libraryContext, settings, new MediaThumbnailService(new FilesService(NullLogger<FilesService>.Instance), NullLogger<MediaThumbnailService>.Instance));

        vm.SetGenreCommand.Execute("Jazz");
        await Assert.That(vm.SelectedGenre).IsEqualTo("Jazz");

        vm.SetGenreCommand.Execute(string.Empty);
        await Assert.That(vm.SelectedGenre).IsEqualTo(string.Empty);

        vm.SetGenreCommand.Execute(null);
        await Assert.That(vm.SelectedGenre).IsNull();
    }

    [Test]
    public async Task FetchAlbums_WhenFilteredByGenre_ShouldFilterAlbumsAndSongs()
    {
        var song1 = CreateSong("Song 1", "Rock");
        var album1 = new AlbumViewModel("Album Rock", "Artist 1");
        album1.RelatedSongs.Add(song1);

        var song2 = CreateSong("Song 2", "Jazz, Blues");
        var album2 = new AlbumViewModel("Album Jazz", "Artist 2");
        album2.RelatedSongs.Add(song2);

        var song3 = CreateSong("Song 3", "");
        var album3 = new AlbumViewModel("Album Unknown", "Artist 3");
        album3.RelatedSongs.Add(song3);

        var songs = new List<MediaViewModel> { song1, song2, song3 };
        var albums = new Dictionary<string, AlbumViewModel>
        {
            ["Album Rock"] = album1,
            ["Album Jazz"] = album2,
            ["Album Unknown"] = album3
        };

        var musicLibrary = new MusicLibrary(
            songs,
            albums,
            new Dictionary<string, ArtistViewModel>(),
            new[] { "Blues", "Jazz", "Rock" },
            new AlbumViewModel(),
            new ArtistViewModel());

        var libraryContext = new LibraryContext { Music = musicLibrary };
        var settings = new LibrarySettingsContext(new MemorySettingsStorage());
        var vm = new AlbumsPageViewModel(libraryContext, settings, new MediaThumbnailService(new FilesService(NullLogger<FilesService>.Instance), NullLogger<MediaThumbnailService>.Instance));

        vm.FetchAlbums();
        await Assert.That(vm.Songs.Count).IsEqualTo(3);
        await Assert.That(vm.Genres).Contains("Jazz");
        await Assert.That(vm.Genres).Contains("Rock");
        await Assert.That(vm.GroupedAlbums.Sum(g => g.Count)).IsEqualTo(3);

        vm.SelectedGenre = "Rock";
        await Assert.That(vm.Songs.Count).IsEqualTo(1);
        await Assert.That(vm.GroupedAlbums.Sum(g => g.Count)).IsEqualTo(1);
        await Assert.That(vm.GroupedAlbums.SelectMany(g => g).First().Name).IsEqualTo("Album Rock");

        vm.SelectedGenre = "Blues";
        await Assert.That(vm.Songs.Count).IsEqualTo(1);
        await Assert.That(vm.GroupedAlbums.Sum(g => g.Count)).IsEqualTo(1);
        await Assert.That(vm.GroupedAlbums.SelectMany(g => g).First().Name).IsEqualTo("Album Jazz");

        vm.SelectedGenre = string.Empty;
        await Assert.That(vm.Songs.Count).IsEqualTo(1);
        await Assert.That(vm.GroupedAlbums.Sum(g => g.Count)).IsEqualTo(1);
        await Assert.That(vm.GroupedAlbums.SelectMany(g => g).First().Name).IsEqualTo("Album Unknown");

        vm.SelectedGenre = null;
        await Assert.That(vm.Songs.Count).IsEqualTo(3);
        await Assert.That(vm.GroupedAlbums.Sum(g => g.Count)).IsEqualTo(3);
    }

    [Test]
    public async Task FetchAlbums_ShouldUpdateGroupedAlbums()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage());
        var libraryContext = new LibraryContext();
        var vm = CreateViewModel(libraryContext, settings);

        await Assert.That(vm.GroupedAlbums).IsEmpty();

        var album = new AlbumViewModel("Album A", "Artist A");
        var albums = new Dictionary<string, AlbumViewModel> { ["Album A"] = album };
        var newLibrary = new MusicLibrary(
            Array.Empty<MediaViewModel>(),
            albums,
            new Dictionary<string, ArtistViewModel>(),
            Array.Empty<string>(),
            new AlbumViewModel(),
            new ArtistViewModel());

        libraryContext.Music = newLibrary;
        vm.FetchAlbums();

        await Assert.That(vm.GroupedAlbums).IsNotEmpty();
        await Assert.That(vm.GroupedAlbums.SelectMany(g => g)).Contains(album);
    }

    [Test]
    public async Task FetchAlbums_WhenLoadingMusicPartialSnapshot_ShouldNotResetMissingGenre()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage());
        var libraryContext = new LibraryContext
        {
            IsLoadingMusic = true,
            Music = new MusicLibrary(
                Array.Empty<MediaViewModel>(),
                new Dictionary<string, AlbumViewModel>(),
                new Dictionary<string, ArtistViewModel>(),
                new[] { "Pop" },
                new AlbumViewModel(),
                new ArtistViewModel())
        };

        var vm = new AlbumsPageViewModel(libraryContext, settings, new MediaThumbnailService(new FilesService(NullLogger<FilesService>.Instance), NullLogger<MediaThumbnailService>.Instance))
        {
            SelectedGenre = "Jazz"
        };

        vm.FetchAlbums();

        // During a partial rescan, SelectedGenre must not be cleared even if not in the partial snapshot
        await Assert.That(vm.SelectedGenre).IsEqualTo("Jazz");
    }

    [Test]
    public async Task FetchAlbums_WhenLoadingComplete_ShouldResetMissingGenre()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage());
        var libraryContext = new LibraryContext
        {
            IsLoadingMusic = false,
            Music = new MusicLibrary(
                Array.Empty<MediaViewModel>(),
                new Dictionary<string, AlbumViewModel>(),
                new Dictionary<string, ArtistViewModel>(),
                new[] { "Pop" },
                new AlbumViewModel(),
                new ArtistViewModel())
        };

        var vm = new AlbumsPageViewModel(libraryContext, settings, new MediaThumbnailService(new FilesService(NullLogger<FilesService>.Instance), NullLogger<MediaThumbnailService>.Instance))
        {
            SelectedGenre = "Jazz"
        };

        vm.FetchAlbums();

        // Once loading has finished, a genre not present in the library must be reset to null
        await Assert.That(vm.SelectedGenre).IsNull();
    }

    private static MediaViewModel CreateSong(string name, string genre)
    {
        var info = new MediaInfo(MediaPlaybackType.Music, name);
        info.MusicProperties.Genre = genre;
        return new MediaViewModel(new UriMediaSource(new Uri($"file:///c:/music/{name}.mp3")))
        {
            Name = name,
            MediaInfo = info
        };
    }
}
