using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.ViewModels;

// Every file and folder name here is invented.
public sealed class MediaViewModelNamingTests
{
    private const string Episode = @"D:\Library\Videos\Kestrel Road\Season 1\Kestrel Road - S01E03 - Atlas Relay.mkv";

    private static MediaViewModelFactory CreateFactory(LibraryContext? context = null) =>
        new(new MediaSourceFactory(new FilesService(NullLogger<FilesService>.Instance)), context ?? new LibraryContext());

    [Test]
    public async Task LocalVideo_IsNamedByShowAndEpisode_WithItsTitleAsTheSubtitle()
    {
        MediaViewModel media = CreateFactory().Create(Episode);

        await Assert.That(media.Name).IsEqualTo("Kestrel Road, S1 E3");
        await Assert.That(media.AltCaption).IsEqualTo("Atlas Relay");
    }

    [Test]
    public async Task TitleTag_DoesNotReplaceTheName()
    {
        MediaViewModel media = CreateFactory().Create(Episode);

        media.MediaInfo = new MediaInfo(MediaPlaybackType.Video, new MusicInfo(), new VideoInfo { Title = "[Grp] Kestrel.Road.S01E03.1080p" });

        await Assert.That(media.Name).IsEqualTo("Kestrel Road, S1 E3");
    }

    [Test]
    public async Task PlaylistTitle_DoesNotReplaceTheName()
    {
        MediaViewModelFactory factory = CreateFactory();
        MediaViewModel source = factory.Create(Episode);

        MediaViewModel media = factory.Create(new ExpandedMediaItem(source.Source, "Track 4", null));

        await Assert.That(media.Name).IsEqualTo("Kestrel Road, S1 E3");
    }

    [Test]
    public async Task Song_KeepsItsOwnName()
    {
        MediaViewModel media = CreateFactory().Create(@"D:\Library\Music\Arcade Road\03 Tide.flac");

        await Assert.That(media.Described).IsNull();
        await Assert.That(media.Name).IsEqualTo("03 Tide.flac");
    }

    [Test]
    public async Task Search_FindsAVideoByItsEpisodeTitle()
    {
        LibraryContext context = new();
        MediaViewModel media = CreateFactory(context).Create(Episode);
        context.Videos = new VideosLibrary([media]);

        SearchResult result = new SearchService(context, new PlaylistsContext()).SearchLocalLibrary("atlas relay");

        await Assert.That(result.Videos.Count).IsEqualTo(1);
    }
}
