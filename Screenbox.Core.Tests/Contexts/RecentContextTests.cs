using Screenbox.Core.MediaSources;
using Screenbox.Core.Contexts;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.Contexts;

public class RecentContextTests
{
    [Test]
    public async Task RecentContext_InitialState_ShouldBeEmptyAndNotLoaded()
    {
        var context = new RecentContext();

        await Assert.That(context.Recent).IsEmpty();
        await Assert.That(context.PathToMruMappings).IsEmpty();
        await Assert.That(context.TokenToMediaMappings).IsEmpty();
        await Assert.That(context.IsLoaded).IsFalse();
    }

    [Test]
    public async Task RecentContext_IsLoaded_ShouldRaisePropertyChanged()
    {
        var context = new RecentContext();
        string? changedProperty = null;
        context.PropertyChanged += (s, e) => changedProperty = e.PropertyName;

        context.IsLoaded = true;

        await Assert.That(context.IsLoaded).IsTrue();
        await Assert.That(changedProperty).IsEqualTo(nameof(RecentContext.IsLoaded));
    }

    [Test]
    public async Task Clear_ShouldEmptyTheListItsMappingsAndTheStoredList()
    {
        int storedListClears = 0;
        RecentContext context = CreateFilledContext(() => storedListClears++);

        context.Clear();

        await Assert.That(context.Recent).IsEmpty();
        await Assert.That(context.PathToMruMappings).IsEmpty();
        await Assert.That(context.TokenToMediaMappings).IsEmpty();
        await Assert.That(context.IsLoaded).IsTrue();
        await Assert.That(storedListClears).IsEqualTo(1);
    }

    [Test]
    public async Task ClearLoaded_ShouldKeepTheStoredList()
    {
        int storedListClears = 0;
        RecentContext context = CreateFilledContext(() => storedListClears++);

        context.ClearLoaded();

        await Assert.That(context.Recent).IsEmpty();
        await Assert.That(context.PathToMruMappings).IsEmpty();
        await Assert.That(context.TokenToMediaMappings).IsEmpty();
        await Assert.That(context.IsLoaded).IsTrue();
        await Assert.That(storedListClears).IsEqualTo(0);
    }

    private static RecentContext CreateFilledContext(Action clearStoredList)
    {
        var context = new RecentContext(clearStoredList);
        var media = new MediaViewModel(new UriMediaSource(new Uri("file:///c:/videos/episode.mkv")));
        context.Recent.Add(media);
        context.PathToMruMappings[media.Location] = "token";
        context.TokenToMediaMappings["token"] = media;
        return context;
    }
}
