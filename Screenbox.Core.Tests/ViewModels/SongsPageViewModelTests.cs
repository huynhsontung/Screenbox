using System;
using System.Collections.Generic;
using System.Linq;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.ViewModels;

public class SongsPageViewModelTests
{
    /// <summary>
    /// TUnit can resume a test on a different thread than the one <see cref="TestInitializer"/>
    /// ran on, so the dispatcher queue that <see cref="SongsPageViewModel"/>'s constructor
    /// requires is not guaranteed to exist on the current thread by the time a test runs.
    /// Re-ensuring it immediately before construction (idempotent, so cheap) is the reliable fix.
    /// </summary>
    private static SongsPageViewModel CreateViewModel(LibraryContext libraryContext, LibrarySettingsContext settings)
    {
        DispatcherQueueTestHelper.EnsureDispatcherQueue();
        return new SongsPageViewModel(libraryContext, settings);
    }

    [Test]
    public async Task Constructor_ShouldInitializeSortByFromSettings()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage()) { SongsSortOrder = SongSortOrder.Artist };
        var libraryContext = new LibraryContext();
        var vm = CreateViewModel(libraryContext, settings);

        await Assert.That(vm.SortBy).IsEqualTo(SongSortOrder.Artist);
        await Assert.That(vm.SelectedGenre).IsNull();
    }

    [Test]
    public async Task SortBy_WhenChanged_ShouldUpdatePersistentSettings()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage()) { SongsSortOrder = SongSortOrder.Title };
        var libraryContext = new LibraryContext();
        var vm = CreateViewModel(libraryContext, settings);

        vm.SortBy = SongSortOrder.Album;

        await Assert.That(settings.SongsSortOrder).IsEqualTo(SongSortOrder.Album);
    }

    [Test]
    public async Task SetSortByCommand_WhenExecuted_ShouldUpdateSortByAndSettings()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage()) { SongsSortOrder = SongSortOrder.Title };
        var libraryContext = new LibraryContext();
        var vm = CreateViewModel(libraryContext, settings);

        vm.SetSortByCommand.Execute(SongSortOrder.DateAdded);

        await Assert.That(vm.SortBy).IsEqualTo(SongSortOrder.DateAdded);
        await Assert.That(settings.SongsSortOrder).IsEqualTo(SongSortOrder.DateAdded);
    }

    [Test]
    public async Task SetGenreCommand_WhenExecuted_ShouldUpdateSelectedGenre()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage());
        var libraryContext = new LibraryContext();
        var vm = new SongsPageViewModel(libraryContext, settings);

        vm.SetGenreCommand.Execute("Rock");
        await Assert.That(vm.SelectedGenre).IsEqualTo("Rock");

        vm.SetGenreCommand.Execute(string.Empty);
        await Assert.That(vm.SelectedGenre).IsEqualTo(string.Empty);

        vm.SetGenreCommand.Execute(null);
        await Assert.That(vm.SelectedGenre).IsNull();
    }

    [Test]
    public async Task FetchSongs_WhenFilteredByGenre_ShouldFilterSongsAndGroupedSongs()
    {
        var song1 = CreateSong("Song A", "Rock");
        var song2 = CreateSong("Song B", "Pop; Rock");
        var song3 = CreateSong("Song C", "");

        var songs = new List<MediaViewModel> { song1, song2, song3 };
        var musicLibrary = new MusicLibrary(
            songs,
            new Dictionary<string, AlbumViewModel>(),
            new Dictionary<string, ArtistViewModel>(),
            new[] { "Pop", "Rock" },
            new AlbumViewModel(),
            new ArtistViewModel());

        var libraryContext = new LibraryContext { Music = musicLibrary };
        var settings = new LibrarySettingsContext(new MemorySettingsStorage());
        var vm = new SongsPageViewModel(libraryContext, settings);

        vm.FetchSongs();
        await Assert.That(vm.Songs.Count).IsEqualTo(3);
        await Assert.That(vm.Genres).Contains("Pop");
        await Assert.That(vm.Genres).Contains("Rock");

        vm.SelectedGenre = "Rock";
        await Assert.That(vm.Songs.Count).IsEqualTo(2);
        await Assert.That(vm.Songs.Select(s => s.Name)).Contains("Song A");
        await Assert.That(vm.Songs.Select(s => s.Name)).Contains("Song B");

        vm.SelectedGenre = "Pop";
        await Assert.That(vm.Songs.Count).IsEqualTo(1);
        await Assert.That(vm.Songs[0].Name).IsEqualTo("Song B");

        vm.SelectedGenre = string.Empty;
        await Assert.That(vm.Songs.Count).IsEqualTo(1);
        await Assert.That(vm.Songs[0].Name).IsEqualTo("Song C");

        vm.SelectedGenre = null;
        await Assert.That(vm.Songs.Count).IsEqualTo(3);
    }

    [Test]
    public async Task FetchSongs_ShouldUpdateSongsAndGroupedSongs()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage());
        var libraryContext = new LibraryContext();
        var vm = CreateViewModel(libraryContext, settings);

        await Assert.That(vm.Songs).IsEmpty();
        await Assert.That(vm.GroupedSongs).IsEmpty();

        var song = CreateSong("Song A", "Rock");
        var newLibrary = new MusicLibrary(
            new[] { song },
            new Dictionary<string, AlbumViewModel>(),
            new Dictionary<string, ArtistViewModel>(),
            new[] { "Rock" },
            new AlbumViewModel(),
            new ArtistViewModel());

        libraryContext.Music = newLibrary;
        vm.FetchSongs();

        await Assert.That(vm.Songs.Count).IsEqualTo(1);
        await Assert.That(vm.GroupedSongs).IsNotEmpty();
        await Assert.That(vm.GroupedSongs.SelectMany(g => g)).Contains(song);
    }

    [Test]
    public async Task FetchSongs_WhenLoadingMusicPartialSnapshot_ShouldNotResetMissingGenre()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage());
        var libraryContext = new LibraryContext
        {
            IsLoadingMusic = true,
            Music = new MusicLibrary(
                new[] { CreateSong("Song A", "Pop") },
                new Dictionary<string, AlbumViewModel>(),
                new Dictionary<string, ArtistViewModel>(),
                new[] { "Pop" },
                new AlbumViewModel(),
                new ArtistViewModel())
        };

        var vm = new SongsPageViewModel(libraryContext, settings)
        {
            SelectedGenre = "Jazz"
        };

        vm.FetchSongs();

        // During a partial rescan, SelectedGenre must not be cleared even if not in the partial snapshot
        await Assert.That(vm.SelectedGenre).IsEqualTo("Jazz");
    }

    [Test]
    public async Task FetchSongs_WhenLoadingComplete_ShouldResetMissingGenre()
    {
        var settings = new LibrarySettingsContext(new MemorySettingsStorage());
        var libraryContext = new LibraryContext
        {
            IsLoadingMusic = false,
            Music = new MusicLibrary(
                new[] { CreateSong("Song A", "Pop") },
                new Dictionary<string, AlbumViewModel>(),
                new Dictionary<string, ArtistViewModel>(),
                new[] { "Pop" },
                new AlbumViewModel(),
                new ArtistViewModel())
        };

        var vm = new SongsPageViewModel(libraryContext, settings)
        {
            SelectedGenre = "Jazz"
        };

        vm.FetchSongs();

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
