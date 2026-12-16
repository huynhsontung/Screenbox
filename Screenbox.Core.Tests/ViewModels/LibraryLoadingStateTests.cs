using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.ViewModels;

/// <summary>Covers what the Videos and Artists pages say while their library is still being read.</summary>
public sealed class LibraryLoadingStateTests
{
    [Test]
    public async Task HasVideos_IsTrueWhileLoading_AndFalseOnceAnEmptyLoadEnds()
    {
        DispatcherQueueTestHelper.EnsureDispatcherQueue();
        var context = new LibraryContext { IsLoadingVideos = true };
        var vm = new VideosPageViewModel(context);

        vm.UpdateVideos();
        await Assert.That(vm.HasVideos).IsTrue();

        context.IsLoadingVideos = false;
        vm.UpdateVideos();
        await Assert.That(vm.HasVideos).IsFalse();
    }

    [Test]
    public async Task IsLoadingVideos_IsAnnounced_SoAFailedLoadIsNoticed()
    {
        var context = new LibraryContext { IsLoadingVideos = true };
        bool? announced = null;
        var recipient = new object();
        WeakReferenceMessenger.Default.Register<PropertyChangedMessage<bool>>(recipient, (_, m) =>
        {
            if (ReferenceEquals(m.Sender, context) && m.PropertyName == nameof(LibraryContext.IsLoadingVideos)) announced = m.NewValue;
        });

        context.IsLoadingVideos = false;
        WeakReferenceMessenger.Default.UnregisterAll(recipient);

        await Assert.That(announced).IsEqualTo(false);
    }

    [Test]
    public async Task Artists_IsLoading_FollowsTheMusicLibrary()
    {
        DispatcherQueueTestHelper.EnsureDispatcherQueue();
        var context = new LibraryContext { IsLoadingMusic = true };
        var vm = new ArtistsPageViewModel(context);

        vm.FetchArtists();
        bool whileLoading = vm.IsLoading;
        context.IsLoadingMusic = false;
        vm.FetchArtists();

        await Assert.That(whileLoading).IsTrue();
        await Assert.That(vm.IsLoading).IsFalse();
    }
}
