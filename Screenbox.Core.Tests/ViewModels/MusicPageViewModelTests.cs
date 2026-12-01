using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class MusicPageViewModelTests
{
    private static MediaViewModel CreateSong(string name) =>
        new(new UriMediaSource(new Uri($"https://example.com/{Uri.EscapeDataString(name)}.mp3"))) { Name = name };

    [Test]
    public async Task InitialState_HasContentTrueAndLibraryNotLoaded()
    {
        var libraryContext = new LibraryContext();
        var vm = new MusicPageViewModel(libraryContext);

        try
        {
            await Assert.That(vm.HasContent).IsTrue();
            await Assert.That(vm.LibraryLoaded).IsFalse();
            await Assert.That(vm.AddFolderCommand.CanExecute(null)).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task UpdateSongs_ReflectsSongCountAndIsLoadingMusic()
    {
        var libraryContext = new LibraryContext();
        var vm = new MusicPageViewModel(libraryContext);

        try
        {
            libraryContext.IsLoadingMusic = false;
            libraryContext.Music = MusicLibrary.Empty;
            vm.UpdateSongs();
            await Assert.That(vm.HasContent).IsFalse();

            libraryContext.IsLoadingMusic = true;
            vm.UpdateSongs();
            await Assert.That(vm.HasContent).IsTrue();

            var isolatedMessenger = new StrongReferenceMessenger();
            libraryContext.IsLoadingMusic = false;
            libraryContext.Music = new MusicLibrary(
                (MediaViewModel[])[CreateSong("Track 1")],
                new Dictionary<string, AlbumViewModel>(),
                new Dictionary<string, ArtistViewModel>(),
                [],
                new AlbumViewModel(string.Empty, string.Empty, isolatedMessenger),
                new ArtistViewModel(string.Empty, isolatedMessenger));
            vm.UpdateSongs();
            await Assert.That(vm.HasContent).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }
}
