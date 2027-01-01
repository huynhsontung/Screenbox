using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Windows.Storage;
using Windows.Storage.Search;
using Windows.System;
using Windows.UI.Xaml.Media.Imaging;

namespace Screenbox.Core.Tests.ViewModels;

public class PlaylistViewModelTests
{
    private sealed class FakePlaylistThumbnailService : IPlaylistThumbnailService
    {
        public Func<string, CancellationToken, Task<byte[]?>>? OnRead { get; set; }
        public Func<string, IReadOnlyList<PlaylistThumbnailItem>, CancellationToken, Task<byte[]?>>? OnBuild { get; set; }
        public int ReadCallCount { get; private set; }
        public int BuildCallCount { get; private set; }
        public List<string> DeletedIds { get; } = new();

        public Task<byte[]?> ReadThumbnailAsync(string playlistId, CancellationToken cancellationToken = default)
        {
            ReadCallCount++;
            return OnRead is not null ? OnRead(playlistId, cancellationToken) : Task.FromResult<byte[]?>(null);
        }

        public Task<byte[]?> BuildAndCacheThumbnailAsync(
            string playlistId,
            IReadOnlyList<PlaylistThumbnailItem> items,
            CancellationToken cancellationToken = default)
        {
            BuildCallCount++;
            return OnBuild is not null ? OnBuild(playlistId, items, cancellationToken) : Task.FromResult<byte[]?>(null);
        }

        public Task DeleteThumbnailAsync(string playlistId)
        {
            DeletedIds.Add(playlistId);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeFilesService : IFilesService
    {
        public List<IFileMediaSource> EnsuredSources { get; } = new();

        public Task<string?> EnsureFileAccessTokenAsync(IFileMediaSource fileSource)
        {
            EnsuredSources.Add(fileSource);
            string token = string.IsNullOrEmpty(fileSource.Token)
                ? "token:" + fileSource.Path
                : fileSource.Token!;
            fileSource.Token = token;
            return Task.FromResult<string?>(token);
        }

        public void ReleaseFileAccessToken(string? token) { }
        public Task<StorageFile?> ResolveFileAsync(IFileMediaSource fileSource) =>
            Task.FromResult(fileSource.TryGetStorageFile(out StorageFile? file) ? file : null);
        public Task<StorageFileQueryResult?> GetNeighboringFilesQueryAsync(StorageFile file, QueryOptions? options = null) => throw new NotImplementedException();
        public Task<StorageFile?> GetNextFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) => throw new NotImplementedException();
        public Task<StorageFile?> GetPreviousFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) => throw new NotImplementedException();
        public StorageItemQueryResult GetSupportedItems(StorageFolder folder) => throw new NotImplementedException();
        public Windows.Foundation.IAsyncOperation<uint> GetSupportedItemCountAsync(StorageFolder folder) => throw new NotImplementedException();
        public Windows.Foundation.IAsyncOperation<StorageFile> PickFileAsync(params string[] formats) => throw new NotImplementedException();
        public Windows.Foundation.IAsyncOperation<IReadOnlyList<StorageFile>> PickMultipleFilesAsync(params string[] formats) => throw new NotImplementedException();
        public Windows.Foundation.IAsyncOperation<StorageFile> PickSaveFileAsync(string suggestedFileName, IDictionary<string, IList<string>> fileTypes, Windows.Storage.Pickers.PickerLocationId startLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder) => throw new NotImplementedException();
        public Windows.Foundation.IAsyncOperation<StorageFolder> PickFolderAsync() => throw new NotImplementedException();
        public Task OpenFileLocationAsync(string path) => Task.CompletedTask;
        public Task OpenFileLocationAsync(StorageFile file) => Task.CompletedTask;
        public Task OpenFolderAsync(StorageFolder folder) => Task.CompletedTask;
        public string? AddToRecent(IStorageItem item) => null;
        public Windows.Foundation.IAsyncOperation<StorageFolder> GetFrameCaptureFolderAsync(string token) => throw new NotImplementedException();
        public string SetFrameCaptureFolder(StorageFolder folder, string? previousToken = null) => throw new NotImplementedException();
        public Task<StorageFile> SaveSnapshotAsync(Screenbox.Core.Playback.IMediaPlayer mediaPlayer, string frameCaptureFolderToken) => throw new NotImplementedException();
        public Task<StorageFile?> TryGetFileFromPathAsync(string path) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFolder?> TryGetFolderFromPathAsync(string path) => Task.FromResult<StorageFolder?>(null);
        public Task<StorageFile?> TryGetFileFromTokenAsync(string? token) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFolder?> TryGetFolderFromTokenAsync(string? token) => Task.FromResult<StorageFolder?>(null);
    }

    private sealed class FakePlaylistService : IPlaylistService
    {
        public List<PlaylistRecordDto> SavedPlaylists { get; } = new();

        public Task SavePlaylistAsync(PlaylistRecordDto playlist)
        {
            SavedPlaylists.Add(playlist);
            return Task.CompletedTask;
        }

        public Task<PlaylistRecordDto?> LoadPlaylistAsync(string id) => throw new NotImplementedException();
        public Task<IReadOnlyList<PlaylistRecordDto>> ListPlaylistsAsync() => throw new NotImplementedException();
        public Task DeletePlaylistAsync(string id) => throw new NotImplementedException();
        public Task AddToPlaylistAsync(string playlistId, IReadOnlyList<MediaViewModel> items) => throw new NotImplementedException();
        public Task<IReadOnlyList<MediaViewModel>> ImportPlaylistItemsAsync(StorageFile file) => throw new NotImplementedException();
        public Task ExportPlaylistItemsAsync(IReadOnlyList<MediaViewModel> items, StorageFile file) => throw new NotImplementedException();
    }

    private static MediaViewModel CreateDummyMedia(string name) =>
        new(new UriMediaSource(new Uri($"https://example.com/{name}.mp3"))) { Name = name };

    private static PlaylistViewModel CreatePlaylist(IPlaylistThumbnailService? thumbnailService = null) =>
        new(null!, thumbnailService ?? new FakePlaylistThumbnailService(), null!, null!, NullLogger<PlaylistViewModel>.Instance, new WeakReferenceMessenger())
        {
            Name = "Favorites"
        };

    [Test]
    public async Task AddItemsAsync_DuplicateMedia_WrapsCanonicalMediaInDistinctEntries()
    {
        var playlist = CreatePlaylist();
        var media = CreateDummyMedia("song1");

        await playlist.AddItemsAsync(new[] { media, media });

        await Assert.That(playlist.Items.Count).IsEqualTo(2);
        await Assert.That(playlist.Items[0]).IsNotSameReferenceAs(playlist.Items[1]);
        await Assert.That(playlist.Items[0].Media).IsSameReferenceAs(media);
        await Assert.That(playlist.Items[1].Media).IsSameReferenceAs(media);
    }

    [Test]
    public async Task SaveAsync_FileBackedItems_PersistsAccessTokens()
    {
        var filesService = new FakeFilesService();
        var playlistService = new FakePlaylistService();
        var playlist = new PlaylistViewModel(
            playlistService,
            new FakePlaylistThumbnailService(),
            null!,
            filesService,
            NullLogger<PlaylistViewModel>.Instance,
            new WeakReferenceMessenger())
        {
            Name = "Videos"
        };
        var source = new FileMediaSource(@"D:\Videos\clip.mp4");
        var media = new MediaViewModel(source) { Name = "clip" };

        await playlist.AddItemsAsync(new[] { media });
        await playlist.SaveAsync();

        await Assert.That(playlistService.SavedPlaylists).IsNotEmpty();
        PlaylistRecordDto saved = playlistService.SavedPlaylists[^1];
        await Assert.That(saved.Items).HasSingleItem();
        await Assert.That(saved.Items[0].Token).IsEqualTo(@"token:D:\Videos\clip.mp4");
        await Assert.That(source.Token).IsEqualTo(@"token:D:\Videos\clip.mp4");
        await Assert.That(filesService.EnsuredSources).HasSingleItem();
    }

    [Test]
    public async Task SaveAsync_DuplicateFileBackedItems_EnsuresEachFileOnce()
    {
        var filesService = new FakeFilesService();
        var playlistService = new FakePlaylistService();
        var playlist = new PlaylistViewModel(
            playlistService,
            new FakePlaylistThumbnailService(),
            null!,
            filesService,
            NullLogger<PlaylistViewModel>.Instance,
            new WeakReferenceMessenger())
        {
            Name = "Videos"
        };
        var source = new FileMediaSource(@"D:\Videos\clip.mp4");
        var media = new MediaViewModel(source) { Name = "clip" };

        await playlist.AddItemsAsync(new[] { media, media });
        await playlist.SaveAsync();

        PlaylistRecordDto saved = playlistService.SavedPlaylists[^1];
        await Assert.That(saved.Items.Count).IsEqualTo(2);
        await Assert.That(saved.Items[0].Token).IsEqualTo(@"token:D:\Videos\clip.mp4");
        await Assert.That(saved.Items[1].Token).IsEqualTo(@"token:D:\Videos\clip.mp4");
        await Assert.That(filesService.EnsuredSources).HasSingleItem();
    }

    [Test]
    public async Task Load_FileBackedItems_AttachesPersistedAccessTokenWithoutEnsuringTokens()
    {
        var filesService = new FakeFilesService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());
        var playlist = new PlaylistViewModel(
            null!,
            new FakePlaylistThumbnailService(),
            mediaFactory,
            filesService,
            NullLogger<PlaylistViewModel>.Instance,
            new WeakReferenceMessenger());
        var dto = new PlaylistRecordDto
        {
            Id = Guid.NewGuid().ToString(),
            DisplayName = "Offline Videos",
            LastUpdated = DateTimeOffset.UtcNow,
            Items =
            [
                new RawMediaRecordDto { Path = @"D:\Videos\clip.mp4", Token = "saved_token" }
            ]
        };

        playlist.Load(dto);

        await Assert.That(playlist.Items).HasSingleItem();
        var source = playlist.Items[0].Media.Source as FileMediaSource;
        await Assert.That(source).IsNotNull();
        await Assert.That(source!.Token).IsEqualTo("saved_token");
        // Loading must only attach the persisted token; access is resolved lazily on playback.
        await Assert.That(filesService.EnsuredSources).IsEmpty();
    }

    [Test]
    public async Task AddItemsAtIndexAsync_InsertsDuplicateAtTargetIndexWithoutCloningMedia()
    {
        var playlist = CreatePlaylist();
        var media1 = CreateDummyMedia("song1");
        var media2 = CreateDummyMedia("song2");

        await playlist.AddItemsAsync(new[] { media1, media2 });
        await playlist.AddItemsAtIndexAsync(new[] { media1 }, insertIndex: 1);

        await Assert.That(playlist.Items.Count).IsEqualTo(3);
        await Assert.That(playlist.Items[0].Media).IsSameReferenceAs(media1);
        await Assert.That(playlist.Items[1].Media).IsSameReferenceAs(media1);
        await Assert.That(playlist.Items[2].Media).IsSameReferenceAs(media2);
        await Assert.That(playlist.Items[0]).IsNotSameReferenceAs(playlist.Items[1]);
    }

    [Test]
    public async Task Remove_DuplicateEntry_RemovesOnlyTargetedEntry()
    {
        var playlist = CreatePlaylist();
        var media = CreateDummyMedia("song1");

        await playlist.AddItemsAsync(new[] { media, media });
        var firstEntry = playlist.Items[0];
        var secondEntry = playlist.Items[1];

        playlist.Items.Remove(firstEntry);

        await Assert.That(playlist.Items.Count).IsEqualTo(1);
        await Assert.That(playlist.Items[0]).IsSameReferenceAs(secondEntry);
        await Assert.That(playlist.Items[0].Media).IsSameReferenceAs(media);
    }

    [Test]
    public async Task ToQueueSession_WrapsCanonicalMediaInQueueItemsWithPlaylistOrigin()
    {
        var playlist = CreatePlaylist();
        var media1 = CreateDummyMedia("song1");
        var media2 = CreateDummyMedia("song2");

        await playlist.AddItemsAsync(new[] { media1, media2, media1 });
        var session = playlist.ToQueueSession();

        await Assert.That(session.Items.Count).IsEqualTo(3);
        await Assert.That(session.CurrentIndex).IsEqualTo(0);
        await Assert.That(session.CurrentItem?.Origin?.Kind).IsEqualTo(RecentItemKind.Playlist);
        await Assert.That(session.CurrentItem?.Origin?.SourceId).IsEqualTo(playlist.Id);
        await Assert.That(session.Items[0].Media).IsSameReferenceAs(media1);
        await Assert.That(session.Items[1].Media).IsSameReferenceAs(media2);
        await Assert.That(session.Items[2].Media).IsSameReferenceAs(media1);
        await Assert.That(session.Items[0]).IsNotSameReferenceAs(session.Items[2]);
    }

    [Test]
    public async Task PlayCommand_DuplicateEntryClicked_StartsQueueAtClickedIndex()
    {
        var messenger = new WeakReferenceMessenger();
        var playlist = new PlaylistViewModel(null!, new FakePlaylistThumbnailService(), null!, null!, NullLogger<PlaylistViewModel>.Instance, messenger)
        {
            Name = "Favorites"
        };
        var mediaA = CreateDummyMedia("songA");
        var mediaB = CreateDummyMedia("songB");
        await playlist.AddItemsAsync(new[] { mediaA, mediaB, mediaA });

        var detailsVm = new PlaylistDetailsPageViewModel(null!, null!, null!, null!, null!, messenger);
        detailsVm.OnNavigatedTo(playlist);

        SetQueueMessage? sentMessage = null;
        var recipient = new object();
        messenger.Register<object, SetQueueMessage>(recipient, (_, msg) => sentMessage = msg);

        detailsVm.PlayCommand.Execute(playlist.Items[2]);

        await Assert.That(sentMessage).IsNotNull();
        await Assert.That(sentMessage!.ShouldPlay).IsTrue();
        await Assert.That(sentMessage.Value.CurrentIndex).IsEqualTo(2);
        await Assert.That(sentMessage.Value.CurrentItem?.Media).IsSameReferenceAs(mediaA);
        await Assert.That(sentMessage.Value.Items.Count).IsEqualTo(3);
        await Assert.That(sentMessage.Value.CurrentItem?.Origin?.Kind).IsEqualTo(RecentItemKind.Playlist);
        await Assert.That(sentMessage.Value.CurrentItem?.Origin?.SourceId).IsEqualTo(playlist.Id);
    }

    [Test]
    public async Task LoadThumbnailAsync_PlaceholderPlaylist_ReadsCacheWithoutGeneratingCollage()
    {
        var thumbnails = new FakePlaylistThumbnailService();
        var playlist = CreatePlaylist(thumbnails);
        string placeholderId = Guid.NewGuid().ToString();
        playlist.LoadPlaceholder(placeholderId, "Recent Playlist");

        await playlist.LoadThumbnailAsync();

        await Assert.That(thumbnails.ReadCallCount).IsEqualTo(1);
        await Assert.That(thumbnails.BuildCallCount).IsEqualTo(0);
    }

    [Test]
    public async Task LoadThumbnailAsync_ConcurrentCalls_DeduplicatesInFlightRead()
    {
        var readGate = new TaskCompletionSource<byte[]?>();
        var thumbnails = new FakePlaylistThumbnailService
        {
            OnRead = (_, _) => readGate.Task
        };
        var playlist = CreatePlaylist(thumbnails);
        playlist.LoadPlaceholder(Guid.NewGuid().ToString(), "Recent Playlist");

        Task first = playlist.LoadThumbnailAsync();
        Task second = playlist.LoadThumbnailAsync();
        readGate.SetResult(null);

        await Task.WhenAll(first, second);

        await Assert.That(thumbnails.ReadCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task RefreshThumbnailAsync_EmptyPlaylist_DeletesCachedThumbnail()
    {
        var thumbnails = new FakePlaylistThumbnailService();
        var playlist = CreatePlaylist(thumbnails);

        await playlist.RefreshThumbnailAsync();

        await Assert.That(playlist.Thumbnail).IsNull();
        await Assert.That(thumbnails.DeletedIds.Count).IsEqualTo(1);
        await Assert.That(thumbnails.DeletedIds[0]).IsEqualTo(playlist.Id);
    }

    [Test]
    public async Task RefreshThumbnailAsync_SupersededUpdate_CancelsPreviousOperation()
    {
        var firstStarted = new TaskCompletionSource();
        var firstCanceled = new TaskCompletionSource<bool>();
        int callIndex = 0;

        var thumbnails = new FakePlaylistThumbnailService
        {
            OnBuild = async (_, _, ct) =>
            {
                int current = Interlocked.Increment(ref callIndex);
                if (current == 1)
                {
                    firstStarted.TrySetResult();
                    try
                    {
                        await Task.Delay(Timeout.Infinite, ct);
                    }
                    catch (OperationCanceledException)
                    {
                        firstCanceled.TrySetResult(true);
                        throw;
                    }
                }

                return null;
            }
        };

        var playlist = CreatePlaylist(thumbnails);
        playlist.Items.Add(new PlaylistItemViewModel(CreateDummyMedia("song1")));

        Task firstUpdate = playlist.RefreshThumbnailAsync();
        await firstStarted.Task;

        Task secondUpdate = playlist.RefreshThumbnailAsync();
        await Task.WhenAll(firstUpdate, secondUpdate);

        await Assert.That(await firstCanceled.Task).IsTrue();
        await Assert.That(thumbnails.BuildCallCount).IsEqualTo(2);
    }

    [Test]
    public async Task ItemsCollectionChanged_RefreshesWithinScanWindowAndIgnoresEditsBeyondScanWindow()
    {
        TaskCompletionSource? nextBuild = null;
        var thumbnails = new FakePlaylistThumbnailService
        {
            OnBuild = (_, _, _) =>
            {
                nextBuild?.TrySetResult();
                return Task.FromResult<byte[]?>(null);
            }
        };

        var dto = new PlaylistRecordDto
        {
            Id = Guid.NewGuid().ToString(),
            DisplayName = "Large Playlist",
            LastUpdated = DateTimeOffset.UtcNow,
            Items = Enumerable.Range(0, 35)
                .Select(i => new RawMediaRecordDto
                {
                    Path = $"https://example.com/song{i}.mp3",
                    Title = $"Song {i}"
                })
                .ToList()
        };

        var mediaFactory = new MediaViewModelFactory(
            new MediaSourceFactory(new FilesService(NullLogger<FilesService>.Instance)),
            new LibraryContext());
        DispatcherQueueController controller = DispatcherQueueController.CreateOnDedicatedThread();
        try
        {
            PlaylistViewModel playlist = null!;
            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                playlist = new PlaylistViewModel(
                    null!,
                    thumbnails,
                    mediaFactory,
                    null!,
                    NullLogger<PlaylistViewModel>.Instance,
                    new WeakReferenceMessenger());
                playlist.Load(dto);
                playlist.Items.Move(32, 33);
                playlist.Items[32] = new PlaylistItemViewModel(CreateDummyMedia("replaced"));
                playlist.Items.RemoveAt(32);
            });

            await Task.Delay(150);
            await Assert.That(thumbnails.BuildCallCount).IsEqualTo(0);

            nextBuild = new TaskCompletionSource();
            await RunOnDispatcherAsync(controller.DispatcherQueue, () => playlist.Items.RemoveAt(4));
            await nextBuild.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.That(thumbnails.BuildCallCount).IsEqualTo(1);

            nextBuild = new TaskCompletionSource();
            await RunOnDispatcherAsync(controller.DispatcherQueue, () => playlist.Items.RemoveAt(31));
            await nextBuild.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.That(thumbnails.BuildCallCount).IsEqualTo(2);
        }
        finally
        {
            await controller.ShutdownQueueAsync();
        }
    }

    [Test]
    public async Task BulkAddAndInsert_BeyondScanWindowWithExistingThumbnail_DoesNotRebuildCover()
    {
        TaskCompletionSource? nextBuild = null;
        var thumbnails = new FakePlaylistThumbnailService
        {
            OnBuild = (_, _, _) =>
            {
                nextBuild?.TrySetResult();
                return Task.FromResult<byte[]?>(null);
            }
        };

        var dto = new PlaylistRecordDto
        {
            Id = Guid.NewGuid().ToString(),
            DisplayName = "Large Playlist",
            LastUpdated = DateTimeOffset.UtcNow,
            Items = Enumerable.Range(0, 35)
                .Select(i => new RawMediaRecordDto
                {
                    Path = $"https://example.com/song{i}.mp3",
                    Title = $"Song {i}"
                })
                .ToList()
        };

        var mediaFactory = new MediaViewModelFactory(
            new MediaSourceFactory(new FilesService(NullLogger<FilesService>.Instance)),
            new LibraryContext());
        DispatcherQueueController controller = DispatcherQueueController.CreateOnDedicatedThread();
        try
        {
            PlaylistViewModel playlist = null!;
            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                playlist = new PlaylistViewModel(
                    null!,
                    thumbnails,
                    mediaFactory,
                    null!,
                    NullLogger<PlaylistViewModel>.Instance,
                    new WeakReferenceMessenger());
                playlist.Load(dto);
                playlist.Thumbnail = Unsafe.As<BitmapImage>(RuntimeHelpers.GetUninitializedObject(typeof(BitmapImage)));
                _ = playlist.AddItemsAsync(new[] { CreateDummyMedia("extra1"), CreateDummyMedia("extra2") });
                _ = playlist.AddItemsAtIndexAsync(new[] { CreateDummyMedia("extra3"), CreateDummyMedia("extra4") }, insertIndex: 32);
            });

            await Task.Delay(150);
            await Assert.That(thumbnails.BuildCallCount).IsEqualTo(0);

            nextBuild = new TaskCompletionSource();
            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                _ = playlist.AddItemsAtIndexAsync(new[] { CreateDummyMedia("early1"), CreateDummyMedia("early2") }, insertIndex: 5);
            });
            await nextBuild.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.That(thumbnails.BuildCallCount).IsEqualTo(1);
        }
        finally
        {
            await controller.ShutdownQueueAsync();
        }
    }

    [Test]
    public async Task LoadThumbnailAsync_SupersededWhileReadingCache_DoesNotDeleteCachedThumbnail()
    {
        var readStarted = new TaskCompletionSource();
        var readGate = new TaskCompletionSource<byte[]?>();
        var thumbnails = new FakePlaylistThumbnailService
        {
            OnRead = (_, _) =>
            {
                readStarted.TrySetResult();
                return readGate.Task;
            }
        };

        var playlist = CreatePlaylist(thumbnails);
        playlist.Items.Add(new PlaylistItemViewModel(CreateDummyMedia("song1")));

        Task loadTask = playlist.LoadThumbnailAsync();
        await readStarted.Task;

        Task updateTask = playlist.RefreshThumbnailAsync();
        readGate.SetResult(new byte[] { 1, 2, 3 });

        await Task.WhenAll(loadTask, updateTask);

        await Assert.That(thumbnails.DeletedIds.Count).IsEqualTo(0);
    }

    [Test]
    public async Task LoadThumbnailAsync_WhileRefreshInFlight_AwaitsRefreshWithoutCanceling()
    {
        var refreshStarted = new TaskCompletionSource();
        var refreshGate = new TaskCompletionSource<byte[]?>();
        bool refreshCanceled = false;

        var thumbnails = new FakePlaylistThumbnailService
        {
            OnBuild = async (_, _, ct) =>
            {
                refreshStarted.TrySetResult();
                using var registration = ct.Register(() => refreshCanceled = true);
                return await refreshGate.Task;
            }
        };

        var playlist = CreatePlaylist(thumbnails);
        playlist.Items.Add(new PlaylistItemViewModel(CreateDummyMedia("song1")));

        Task refreshTask = playlist.RefreshThumbnailAsync();
        await refreshStarted.Task;

        Task loadTask = playlist.LoadThumbnailAsync();
        refreshGate.SetResult(null);

        await Task.WhenAll(refreshTask, loadTask);

        await Assert.That(refreshCanceled).IsFalse();
        await Assert.That(thumbnails.ReadCallCount).IsEqualTo(0);
        await Assert.That(thumbnails.BuildCallCount).IsEqualTo(1);
    }

    private static Task RunOnDispatcherAsync(DispatcherQueue queue, Action action)
    {
        var tcs = new TaskCompletionSource();
        if (!queue.TryEnqueue(() =>
            {
                try
                {
                    action();
                    tcs.SetResult();
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }))
        {
            tcs.SetException(new InvalidOperationException("Failed to enqueue onto DispatcherQueue."));
        }

        return tcs.Task;
    }
}
