using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class VideosPageViewModelTests
{
    private static MediaViewModel CreateVideo(string name) =>
        new(new UriMediaSource(new Uri($"https://example.com/{Uri.EscapeDataString(name)}.mp4"))) { Name = name };

    [Test]
    public async Task InitialState_HasVideosTrueAndHasLibraryFalse()
    {
        var libraryContext = new LibraryContext();
        var vm = new VideosPageViewModel(libraryContext, NullLogger<VideosPageViewModel>.Instance);

        try
        {
            await Assert.That(vm.HasVideos).IsTrue();
            await Assert.That(vm.HasLibrary).IsFalse();
            await Assert.That(vm.AddFolderCommand.CanExecute(null)).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task UpdateVideos_WithPopulatedBreadcrumbs_UpdatesHasVideosSafely()
    {
        var libraryContext = new LibraryContext();
        var vm = new VideosPageViewModel(libraryContext, NullLogger<VideosPageViewModel>.Instance);
        vm.Breadcrumbs.Add("Videos");

        try
        {
            libraryContext.Videos = VideosLibrary.Empty;
            vm.UpdateVideos();
            await Assert.That(vm.HasVideos).IsFalse();
            await Assert.That(vm.HasLibrary).IsFalse();
            await Assert.That(vm.AddFolderCommand.CanExecute(null)).IsFalse();

            libraryContext.Videos = new VideosLibrary((MediaViewModel[])[CreateVideo("Movie 1")]);
            vm.UpdateVideos();
            await Assert.That(vm.HasVideos).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }
}
