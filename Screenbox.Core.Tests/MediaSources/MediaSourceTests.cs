using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Services;
using Windows.Storage;

namespace Screenbox.Core.Tests.MediaSources;

public class MediaSourceTests
{
    private readonly MediaSourceFactory _factory = new(new FilesService(NullLogger<FilesService>.Instance));

    [Test]
    public async Task FileMediaSource_FromPath_PopulatesProperties()
    {
        string path = @"C:\Music\TestArtist\AwesomeSong.mp3";
        var source = _factory.Create(path);

        await Assert.That(source).IsTypeOf<FileMediaSource>();
        var fileSource = (IFileMediaSource)source;
        await Assert.That(fileSource.Path).IsEqualTo(path);
        await Assert.That(fileSource.Location).IsEqualTo(path);
        await Assert.That(fileSource.Name).IsEqualTo("AwesomeSong.mp3");
        await Assert.That(fileSource.FileType).IsEqualTo(".mp3");
        await Assert.That(fileSource.MediaType).IsEqualTo(MediaPlaybackType.Music);
        await Assert.That(fileSource.TryGetStorageFile(out _)).IsFalse();
    }

    [Test]
    public async Task VideoFormats_IncludingTsAndM2ts_ClassifiedAsVideo()
    {
        var tsSource = _factory.Create(@"C:\Videos\recording.ts");
        await Assert.That(tsSource.MediaType).IsEqualTo(MediaPlaybackType.Video);

        var m2tsSource = _factory.Create(@"C:\Videos\bluray.m2ts");
        await Assert.That(m2tsSource.MediaType).IsEqualTo(MediaPlaybackType.Video);

        var mp4Source = _factory.Create(@"C:\Videos\clip.mp4");
        await Assert.That(mp4Source.MediaType).IsEqualTo(MediaPlaybackType.Video);
    }

    [Test]
    public async Task M3uFiles_CreatedAsExpandableMediaSource()
    {
        var m3uSource = _factory.Create(@"C:\Playlists\favorites.m3u");
        await Assert.That(m3uSource).IsAssignableTo<IExpandableMediaSource>();
        await Assert.That(m3uSource).IsAssignableTo<IFileMediaSource>();
        await Assert.That(m3uSource.MediaType).IsEqualTo(MediaPlaybackType.Playlist);

        var m3u8Source = _factory.Create(@"C:\Playlists\favorites.m3u8");
        await Assert.That(m3u8Source).IsAssignableTo<IExpandableMediaSource>();
    }

    [Test]
    public async Task UriMediaSource_FromNetworkUri_PopulatesProperties()
    {
        var uri = new Uri("https://stream.example.com/live/audio.aac");
        var source = _factory.Create(uri);

        await Assert.That(source).IsTypeOf<UriMediaSource>();
        var uriSource = (IUriMediaSource)source;
        await Assert.That(uriSource.Uri).IsEqualTo(uri);
        await Assert.That(uriSource.Location).IsEqualTo("https://stream.example.com/live/audio.aac");
        await Assert.That(uriSource.Name).IsEqualTo("audio.aac");
    }

    [Test]
    public async Task FileUri_NormalizedToFileMediaSource()
    {
        var fileUri = new Uri("file:///C:/Media/Track01.flac");
        var source = _factory.Create(fileUri);

        await Assert.That(source).IsAssignableTo<IFileMediaSource>();
        var fileSource = (IFileMediaSource)source;
        await Assert.That(fileSource.Path).IsEqualTo(@"C:\Media\Track01.flac");
        await Assert.That(fileSource.Location).IsEqualTo(@"C:\Media\Track01.flac");
        await Assert.That(fileSource.MediaType).IsEqualTo(MediaPlaybackType.Music);
    }

    [Test]
    public async Task FilesHelpers_ExtensionMethods_MatchCorrectly()
    {
        await Assert.That(FilesHelpers.IsSupportedAudio(".flac")).IsTrue();
        await Assert.That(FilesHelpers.IsSupportedAudio(".mp3")).IsTrue();
        await Assert.That(FilesHelpers.IsSupportedAudio(".mp4")).IsFalse();

        await Assert.That(FilesHelpers.IsSupportedVideo(".m2ts")).IsTrue();
        await Assert.That(FilesHelpers.IsSupportedVideo(".ts")).IsTrue();
        await Assert.That(FilesHelpers.IsSupportedVideo(".mkv")).IsTrue();
        await Assert.That(FilesHelpers.IsSupportedVideo(".mp3")).IsFalse();

        await Assert.That(FilesHelpers.IsSupportedPlaylist(".m3u")).IsTrue();
        await Assert.That(FilesHelpers.IsSupportedPlaylist(".m3u8")).IsTrue();
        await Assert.That(FilesHelpers.IsSupportedPlaylist(".ts")).IsFalse();
    }
    [Test]
    public async Task M3uPlaylistMediaSource_ExpandAsync_ParsesExtInfAndResolvesRelativePaths()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(tempDir);
        string playlistPath = Path.Combine(tempDir, "test.m3u");
        try
        {
            await File.WriteAllTextAsync(playlistPath, "#EXTM3U\n#EXTINF:180,Artist One - Song One\nsong1.mp3\n#EXTINF:240,Song Two\nhttps://example.com/song2.mp3");
            var source = (M3uPlaylistMediaSource)_factory.Create(playlistPath);
            var items = await source.ExpandAsync();

            await Assert.That(items.Count).IsEqualTo(2);
            await Assert.That(items[0].Title).IsEqualTo("Artist One - Song One");
            await Assert.That(items[0].Duration).IsEqualTo(TimeSpan.FromSeconds(180));
            await Assert.That(items[0].Source.Location).IsEqualTo(Path.Combine(tempDir, "song1.mp3"));

            await Assert.That(items[1].Title).IsEqualTo("Song Two");
            await Assert.That(items[1].Duration).IsEqualTo(TimeSpan.FromSeconds(240));
            await Assert.That(items[1].Source.Location).IsEqualTo("https://example.com/song2.mp3");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [Test]
    public async Task M3uPlaylistMediaSource_ExpandAsync_IgnoresCommasInQuotedExtInfAttributes()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.m3u8");
        try
        {
            await File.WriteAllTextAsync(tempFile, "#EXTM3U\n#EXTINF:-1 tvg-logo=\"https://example.com/w_100,h_100/logo.png\" group-title=\"News, World\",World News HD\nhttps://example.com/live/news.m3u8\n#EXTINF:120 tvg-name=\"Song\",Artist, The - Song\nhttps://example.com/song.mp3");
            var source = (M3uPlaylistMediaSource)_factory.Create(tempFile);
            var items = await source.ExpandAsync();

            await Assert.That(items.Count).IsEqualTo(2);
            await Assert.That(items[0].Title).IsEqualTo("World News HD");
            await Assert.That(items[0].Duration).IsNull();
            await Assert.That(items[1].Title).IsEqualTo("Artist, The - Song");
            await Assert.That(items[1].Duration).IsEqualTo(TimeSpan.FromSeconds(120));
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Test]
    public async Task M3uPlaylistMediaSource_ExpandAsync_HandlesQuotedExtInfEdgeCases()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.m3u8");
        try
        {
            await File.WriteAllTextAsync(tempFile, "#EXTM3U\n#EXTINF:-1 group-title=\"News, World\"\nhttps://example.com/no-title.m3u8\n#EXTINF:90 tvg-name=\"Unclosed,Fallback Title\nhttps://example.com/unbalanced.mp3");
            var source = (M3uPlaylistMediaSource)_factory.Create(tempFile);
            var items = await source.ExpandAsync();

            await Assert.That(items.Count).IsEqualTo(2);
            await Assert.That(items[0].Title).IsNull();
            await Assert.That(items[0].Duration).IsNull();
            await Assert.That(items[1].Title).IsEqualTo("Fallback Title");
            await Assert.That(items[1].Duration).IsEqualTo(TimeSpan.FromSeconds(90));
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Test]
    public async Task M3uPlaylistMediaSource_ExpandAsync_HlsStreamManifest_ReturnsEmptyForDirectPlayback()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.m3u8");
        try
        {
            await File.WriteAllTextAsync(tempFile, "#EXTM3U\n#EXT-X-TARGETDURATION:10\n#EXTINF:10,\nsegment1.ts");
            var source = (M3uPlaylistMediaSource)_factory.Create(tempFile);
            var items = await source.ExpandAsync();

            await Assert.That(items.Count).IsEqualTo(0);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Test]
    public async Task FileMediaSource_FromStorageFile_StaysPinnedAcrossGC()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.mp4");
        try
        {
            await File.WriteAllBytesAsync(tempFile, [0x00]);
            FileMediaSource source = CreateFromStorageFile(tempFile);

            ForceFullGC();

            await Assert.That(source.TryGetStorageFile(out _)).IsTrue();
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Test]
    public async Task FileMediaSource_ReleaseStorageFile_AllowsGarbageCollection()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.mp4");
        try
        {
            await File.WriteAllBytesAsync(tempFile, [0x00]);
            FileMediaSource source = CreateAndReleaseFromStorageFile(tempFile);

            WaitForWeakTargetCollection(source);

            await Assert.That(source.TryGetStorageFile(out _)).IsFalse();
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Test]
    public async Task FileMediaSource_FromPath_UpdateStorageFile_UsesWeakReference()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.mp4");
        try
        {
            await File.WriteAllBytesAsync(tempFile, [0x00]);
            var source = new FileMediaSource(tempFile);
            UpdateWithStorageFile(source, tempFile);

            WaitForWeakTargetCollection(source);

            await Assert.That(source.TryGetStorageFile(out _)).IsFalse();
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Test]
    public async Task FileMediaSource_WithToken_UpdateStorageFile_AndRelease_StaysPinned()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.mp4");
        try
        {
            await File.WriteAllBytesAsync(tempFile, [0x00]);
            var source = new FileMediaSource(tempFile, token: "mru-token");
            UpdateWithStorageFile(source, tempFile);
            source.ReleaseStorageFile();

            ForceFullGC();

            await Assert.That(source.TryGetStorageFile(out _)).IsTrue();
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Test]
    public async Task FileMediaSource_SettingTokenPromotesWeakStorageFileToPinned()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.mp4");
        try
        {
            await File.WriteAllBytesAsync(tempFile, [0x00]);
            var source = new FileMediaSource(tempFile);
            UpdateWithStorageFileAndAssignToken(source, tempFile, "mru-token");

            ForceFullGC();

            await Assert.That(source.TryGetStorageFile(out _)).IsTrue();
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static FileMediaSource CreateFromStorageFile(string path)
    {
        StorageFile file = StorageFile.GetFileFromPathAsync(path).AsTask().GetAwaiter().GetResult();
        return new FileMediaSource(file);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static FileMediaSource CreateAndReleaseFromStorageFile(string path)
    {
        StorageFile file = StorageFile.GetFileFromPathAsync(path).AsTask().GetAwaiter().GetResult();
        var source = new FileMediaSource(file);
        source.ReleaseStorageFile();
        return source;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void UpdateWithStorageFile(FileMediaSource source, string path)
    {
        StorageFile file = StorageFile.GetFileFromPathAsync(path).AsTask().GetAwaiter().GetResult();
        source.UpdateStorageFile(file);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void UpdateWithStorageFileAndAssignToken(FileMediaSource source, string path, string token)
    {
        StorageFile file = StorageFile.GetFileFromPathAsync(path).AsTask().GetAwaiter().GetResult();
        source.UpdateStorageFile(file);
        source.Token = token;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool HasCachedStorageFile(FileMediaSource source) => source.TryGetStorageFile(out _);

    private static void WaitForWeakTargetCollection(FileMediaSource source)
    {
        for (int i = 0; i < 5; i++)
        {
            ForceFullGC();
            if (!HasCachedStorageFile(source))
            {
                return;
            }
        }
    }

    private static void ForceFullGC()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }
}
