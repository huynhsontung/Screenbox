using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Search;
using Windows.System;

namespace Screenbox.Core.Tests.Coordinators;

public sealed partial class PlayQueueCoordinatorTests
{
    private sealed class StubFilesService : IFilesService
    {
        public Task<StorageFileQueryResult?> GetNeighboringFilesQueryAsync(StorageFile file, QueryOptions? options = null) => Task.FromResult<StorageFileQueryResult?>(null);
        public Task<StorageFile?> GetNextFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFile?> GetPreviousFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) => Task.FromResult<StorageFile?>(null);
        public StorageItemQueryResult GetSupportedItems(StorageFolder folder) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<uint> GetSupportedItemCountAsync(StorageFolder folder) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<StorageFile> PickFileAsync(params string[] formats) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<IReadOnlyList<StorageFile>> PickMultipleFilesAsync(params string[] formats) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<StorageFile> PickSaveFileAsync(string suggestedFileName, IDictionary<string, IList<string>> fileTypes, PickerLocationId startLocation = PickerLocationId.ComputerFolder) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<StorageFolder> PickFolderAsync() => throw new NotSupportedException();
        public Task OpenFileLocationAsync(string path) => Task.CompletedTask;
        public Task OpenFileLocationAsync(StorageFile file) => Task.CompletedTask;
        public Task OpenFolderAsync(StorageFolder folder) => Task.CompletedTask;
        public string? AddToRecent(IStorageItem item) => null;
        public Windows.Foundation.IAsyncOperation<StorageFolder> GetFrameCaptureFolderAsync(string token) => throw new NotSupportedException();
        public string SetFrameCaptureFolder(StorageFolder folder, string? previousToken = null) => throw new NotSupportedException();
        public Task<StorageFile> SaveSnapshotAsync(IMediaPlayer mediaPlayer, string frameCaptureFolderToken) => throw new NotSupportedException();
        public Task<StorageFile?> TryGetFileFromPathAsync(string path) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFolder?> TryGetFolderFromPathAsync(string path) => Task.FromResult<StorageFolder?>(null);
        public Task<StorageFile?> TryGetFileFromTokenAsync(string? token) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFolder?> TryGetFolderFromTokenAsync(string? token) => Task.FromResult<StorageFolder?>(null);
        public Task<StorageFile?> ResolveFileAsync(IFileMediaSource fileSource) => Task.FromResult(fileSource.TryGetStorageFile(out StorageFile? file) ? file : null);
    }

    private sealed partial class StubSmtcService : ISystemMediaTransportControlsService, IDisposable
    {
        private readonly MediaPlayer _winRtPlayer = new();
        public SystemMediaTransportControls TransportControls => _winRtPlayer.SystemMediaTransportControls;
        public Task UpdateTransportControlsDisplayAsync(MediaViewModel? item) => Task.CompletedTask;
        public void UpdatePlaybackPosition(TimeSpan position, TimeSpan startTime, TimeSpan endTime) { }
        public void UpdatePlaybackStatus(MediaPlaybackState state) { }
        public void ClosePlayback() { }
        public void Dispose() => _winRtPlayer.Dispose();
    }

    private sealed partial class StubBufferManager : IPlayQueueBufferManager
    {
        public IReadOnlyList<QueueItemViewModel> BufferedItems => Array.Empty<QueueItemViewModel>();
        public bool TryGetPlaybackItem(QueueItemViewModel item, [NotNullWhen(true)] out IPlaybackItem? playbackItem)
        {
            playbackItem = null;
            return false;
        }
        public bool TryGetPlaybackItem(MediaViewModel vm, [NotNullWhen(true)] out IPlaybackItem? item)
        {
            item = null;
            return false;
        }
        public IPlaybackItem? GetOrCreatePlaybackItem(IMediaPlayer? player, QueueItemViewModel item) => null;
        public void CleanPlaybackItem(QueueItemViewModel item) { }
        public void CleanPlaybackItems(MediaViewModel media, QueueItemViewModel? exclude = null) { }
        public void Clear() { }
        public void UpdateBuffer(IMediaPlayer? player, QueueSession session, MediaPlaybackAutoRepeatMode repeatMode) { }
        public void Dispose() { }
    }

    private static MediaViewModel CreateDummyMedia(string name) =>
        new(new UriMediaSource(new Uri($"https://example.com/{name}.mp3"))) { Name = name };

    private static (
        PlayQueueCoordinator Coordinator,
        PlayQueueContext Context,
        TestMediaPlayer Player,
        StubSmtcService Smtc,
        StrongReferenceMessenger Messenger) CreatePlayQueueCoordinator()
    {
        var messenger = new StrongReferenceMessenger();
        var context = new PlayQueueContext();
        var libraryContext = new LibraryContext();
        var filesService = new StubFilesService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), libraryContext);
        var settingsStorage = new MemorySettingsStorage();
        var generalSettings = new GeneralSettingsContext(settingsStorage) { ShowRecent = true };
        var playbackSettings = new PlaybackSettingsContext(settingsStorage);
        var queueService = new QueueService(mediaFactory, filesService, generalSettings);
        var playbackControl = new PlaybackControlService(filesService, queueService);
        var smtc = new StubSmtcService();
        var testPlayer = new TestMediaPlayer();
        var playerContext = new PlayerContext { MediaPlayer = testPlayer };
        var bufferManager = new StubBufferManager();

        var coordinator = new PlayQueueCoordinator(
            context,
            queueService,
            playbackControl,
            playbackSettings,
            smtc,
            mediaFactory,
            playerContext,
            bufferManager,
            NullLogger<PlayQueueCoordinator>.Instance,
            messenger);

        return (coordinator, context, testPlayer, smtc, messenger);
    }

    [Test]
    public async Task QueueMutations_PreservePerItemOrigins_AndTrackMixedOriginTransitions()
    {
        var (coordinator, context, player, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var received = new List<QueueSessionStartedMessage>();
        messenger.Register<QueueSessionStartedMessage>(this, (_, msg) => received.Add(msg));

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");
        var extra = CreateDummyMedia("extra");
        var playlistTrack = CreateDummyMedia("playlistTrack");
        var album = new AlbumViewModel("AlbumA", "ArtistA", messenger);
        var albumOrigin = QueueOrigin.ForAlbum(album);
        var playlist = new PlaylistViewModel(null!, null!, null!, NullLogger<PlaylistViewModel>.Instance, messenger) { Name = "Roadtrip" };
        var playlistOrigin = QueueOrigin.ForPlaylist(playlist);

        var session = new QueueSession(0, new[] { track1, track2 }, origin: albumOrigin);
        messenger.Send(new SetQueueMessage(session, shouldPlay: true));

        await Assert.That(context.ActiveOrigin).IsEqualTo(albumOrigin);
        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0].Origin).IsEqualTo(albumOrigin);

        // Shuffle preserves per-item origin
        context.ShuffleMode = true;
        await Assert.That(context.ActiveOrigin).IsEqualTo(albumOrigin);

        context.ShuffleMode = false;
        await Assert.That(context.ActiveOrigin).IsEqualTo(albumOrigin);

        // InsertNext single item and Enqueue playlist item without unlinking active album item
        coordinator.InsertNext(extra);
        coordinator.Enqueue(new[] { new QueueItemViewModel(playlistTrack, playlistOrigin) });
        await Assert.That(context.ActiveOrigin).IsEqualTo(albumOrigin);
        await Assert.That(received.Count).IsEqualTo(1);

        // Advance to inserted single item -> ActiveOrigin becomes null, records SingleMedia
        await coordinator.NextAsync();
        await Assert.That(context.CurrentItem?.Media).IsSameReferenceAs(extra);
        await Assert.That(context.ActiveOrigin).IsNull();
        await Assert.That(received.Count).IsEqualTo(2);
        await Assert.That(received[1].Origin).IsEqualTo(QueueOrigin.ForSingleMedia(extra));
        await Assert.That(received[1].Media).IsSameReferenceAs(extra);

        // Advance to track2 (still from AlbumA) -> ActiveOrigin returns to AlbumA, promotes AlbumA
        await coordinator.NextAsync();
        await Assert.That(context.CurrentItem?.Media).IsSameReferenceAs(track2);
        await Assert.That(context.ActiveOrigin).IsEqualTo(albumOrigin);
        await Assert.That(received.Count).IsEqualTo(3);
        await Assert.That(received[2].Origin).IsEqualTo(albumOrigin);

        // Advance to enqueued playlistTrack -> ActiveOrigin switches to Playlist, records Playlist
        await coordinator.NextAsync();
        await Assert.That(context.CurrentItem?.Media).IsSameReferenceAs(playlistTrack);
        await Assert.That(context.ActiveOrigin).IsEqualTo(playlistOrigin);
        await Assert.That(received.Count).IsEqualTo(4);
        await Assert.That(received[3].Origin).IsEqualTo(playlistOrigin);

        // Removing another item keeps active item's origin intact
        coordinator.Remove(context.Items[0]);
        await Assert.That(context.ActiveOrigin).IsEqualTo(playlistOrigin);
    }

    [Test]
    public async Task RecentMediaItemViewModel_IsPlaying_FalseForContainerItem_TrueForIndividualItem()
    {
        var (coordinator, context, player, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");
        var recentTrack1 = new RecentMediaItemViewModel(track1, messenger);
        var recentTrack2 = new RecentMediaItemViewModel(track2, messenger);
        var album = new AlbumViewModel("AlbumA", "ArtistA", messenger);

        player.PlaybackState = MediaPlaybackState.Playing;

        // Container item -> Media.IsPlaying is true, RecentMediaItemViewModel.IsPlaying is false
        var albumSession = new QueueSession(0, new[] { track1, track2 }, origin: QueueOrigin.ForAlbum(album));
        messenger.Send(new SetQueueMessage(albumSession, shouldPlay: true));

        await Assert.That(track1.IsPlaying).IsTrue();
        await Assert.That(recentTrack1.IsMediaActive).IsFalse();
        await Assert.That(recentTrack1.IsPlaying).IsFalse();

        // Individual item -> both Media.IsPlaying and RecentMediaItemViewModel.IsPlaying are true
        var singleSession = new QueueSession(track2);
        messenger.Send(new SetQueueMessage(singleSession, shouldPlay: true));

        await Assert.That(recentTrack1.IsPlaying).IsFalse();
        await Assert.That(track2.IsPlaying).IsTrue();
        await Assert.That(recentTrack2.IsMediaActive).IsTrue();
        await Assert.That(recentTrack2.IsPlaying).IsTrue();
    }

    [Test]
    public async Task SetQueue_WhenNeighboringFilesAddedToSingleSession_TracksItemsIndividually()
    {
        var (coordinator, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var received = new List<QueueSessionStartedMessage>();
        messenger.Register<QueueSessionStartedMessage>(this, (_, msg) => received.Add(msg));

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");

        var singleSession = new QueueSession(track1);
        messenger.Send(new SetQueueMessage(singleSession, shouldPlay: false));

        var existingSlot = singleSession.CurrentItem!;
        var neighboringSession = new QueueSession(
            existingSlot,
            new[] { existingSlot, new QueueItemViewModel(track2) },
            singleSession);
        messenger.Send(new SetQueueMessage(neighboringSession, shouldPlay: false));

        await Assert.That(context.ActiveOrigin).IsNull();
        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0].Origin).IsEqualTo(QueueOrigin.ForSingleMedia(track1));

        // Advancing to the neighboring file records it individually as SingleMedia
        await coordinator.NextAsync();
        await Assert.That(context.ActiveOrigin).IsNull();
        await Assert.That(received.Count).IsEqualTo(2);
        await Assert.That(received[1].Origin).IsEqualTo(QueueOrigin.ForSingleMedia(track2));
    }

    private sealed class StubExpandableMediaSource : IExpandableMediaSource
    {
        private readonly IReadOnlyList<ExpandedMediaItem> _children;

        public StubExpandableMediaSource(string name, string location, IReadOnlyList<ExpandedMediaItem> children)
        {
            Name = name;
            Location = location;
            _children = children;
        }

        public string Location { get; }
        public string Name { get; }
        public Enums.MediaPlaybackType MediaType => Enums.MediaPlaybackType.Playlist;

        public Task<IReadOnlyList<ExpandedMediaItem>> ExpandAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(_children);
    }

    [Test]
    public async Task ExpandAndPlayAsync_PreservesContainerOrigin_AndUpgradesStandaloneItem()
    {
        var (coordinator, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var received = new List<QueueSessionStartedMessage>();
        messenger.Register<QueueSessionStartedMessage>(this, (_, msg) => received.Add(msg));

        var children = new[]
        {
            new ExpandedMediaItem(new UriMediaSource(new Uri("https://example.com/ch1.mp3")), "Channel 1"),
            new ExpandedMediaItem(new UriMediaSource(new Uri("https://example.com/ch2.mp3")), "Channel 2")
        };

        // 1. Expandable track inside a saved Playlist preserves the Playlist origin
        var playlist = new PlaylistViewModel(null!, null!, null!, NullLogger<PlaylistViewModel>.Instance, messenger)
        {
            Name = "Radio Mix"
        };
        var playlistOrigin = QueueOrigin.ForPlaylist(playlist);
        var streamMedia = new MediaViewModel(new StubExpandableMediaSource("Radio", "https://example.com/radio.m3u8", children));
        var regularTrack = CreateDummyMedia("regular");

        var playlistSession = new QueueSession(0, new[] { regularTrack, streamMedia }, origin: playlistOrigin);
        messenger.Send(new SetQueueMessage(playlistSession, shouldPlay: false));
        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0].Origin).IsEqualTo(playlistOrigin);

        await coordinator.PlayAsync(context.Items[1]);

        await Assert.That(context.Items.Count).IsEqualTo(3);
        await Assert.That(context.CurrentItem?.Origin).IsEqualTo(playlistOrigin);
        await Assert.That(context.Items[2].Origin).IsEqualTo(playlistOrigin);
        await Assert.That(context.ActiveOrigin).IsEqualTo(playlistOrigin);
        await Assert.That(received.Count).IsEqualTo(1);

        // 2. Standalone expandable item (Origin == null) upgrades its expanded slots to MediaCollection
        var standaloneStream = new MediaViewModel(new StubExpandableMediaSource("Standalone", "https://example.com/standalone.m3u8", children));
        var standaloneSession = new QueueSession(new[] { standaloneStream });
        messenger.Send(new SetQueueMessage(standaloneSession, shouldPlay: false));

        await coordinator.PlayAsync(context.Items[0]);

        var expectedCollectionOrigin = QueueOrigin.ForMediaCollection("Standalone", "https://example.com/standalone.m3u8");
        await Assert.That(context.Items.Count).IsEqualTo(2);
        await Assert.That(context.CurrentItem?.Origin).IsEqualTo(expectedCollectionOrigin);
        await Assert.That(context.Items[1].Origin).IsEqualTo(expectedCollectionOrigin);
        await Assert.That(context.ActiveOrigin).IsEqualTo(expectedCollectionOrigin);
        await Assert.That(received.Count).IsEqualTo(2);
        await Assert.That(received[1].Origin).IsEqualTo(expectedCollectionOrigin);
    }

    [Test]
    public async Task CanNavigateChanged_RaisedWhenAddingViaMessenger_AndRemovingToSingleItem()
    {
        var (coordinator, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        int canNavigateChangedCount = 0;
        messenger.Register<QueueCanNavigateChangedMessage>(this, (_, _) => canNavigateChangedCount++);

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");

        messenger.Send(new SetQueueMessage(new QueueSession(track1), shouldPlay: false));
        await Assert.That(coordinator.CanNext()).IsFalse();
        await Assert.That(coordinator.CanPrevious()).IsTrue();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsFalse();
        await Assert.That(smtc.TransportControls.IsPreviousEnabled).IsTrue();

        canNavigateChangedCount = 0;
        messenger.SendAddToQueue(track2);
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsTrue();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsTrue();

        canNavigateChangedCount = 0;
        coordinator.Remove(context.Items[1]);
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsFalse();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsFalse();

        canNavigateChangedCount = 0;
        messenger.SendPlayNext(track2);
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsTrue();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsTrue();

        canNavigateChangedCount = 0;
        coordinator.Remove(context.Items[0]);
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsFalse();
        await Assert.That(coordinator.CanPrevious()).IsFalse();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsFalse();
        await Assert.That(smtc.TransportControls.IsPreviousEnabled).IsFalse();
    }

    [Test]
    public async Task Remove_FromTwoItemsToOne_ClearsNeighboringFilesQuery_AndDisablesCanNext()
    {
        var (coordinator, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");
        var session = new QueueSession(0, new[] { track1, track2 })
        {
            NeighboringFilesQuery = Unsafe.As<StorageFileQueryResult>(
                RuntimeHelpers.GetUninitializedObject(typeof(StorageFileQueryResult)))
        };

        messenger.Send(new SetQueueMessage(session, shouldPlay: false));
        await Assert.That(coordinator.CanNext()).IsTrue();

        int canNavigateChangedCount = 0;
        messenger.Register<QueueCanNavigateChangedMessage>(this, (_, _) => canNavigateChangedCount++);

        coordinator.Remove(context.Items[1]);

        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(context.Items.Count).IsEqualTo(1);
        await Assert.That(coordinator.CanNext()).IsFalse();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsFalse();
    }

    [Test]
    public async Task ShuffleModeChanged_RaisesCanNavigateChanged()
    {
        var (coordinator, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");

        messenger.Send(new SetQueueMessage(new QueueSession(1, new[] { track1, track2 }), shouldPlay: false));
        await Assert.That(coordinator.CanNext()).IsFalse();

        int canNavigateChangedCount = 0;
        messenger.Register<QueueCanNavigateChangedMessage>(this, (_, _) => canNavigateChangedCount++);

        context.ShuffleMode = true;
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsTrue();

        canNavigateChangedCount = 0;
        context.ShuffleMode = false;
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsFalse();
    }

    [Test]
    public async Task SetQueue_WithLargeQueue_EmitsSingleResetNotification()
    {
        var (_, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var items = new List<MediaViewModel>(250);
        for (int i = 0; i < 250; i++)
        {
            items.Add(CreateDummyMedia($"track{i}"));
        }

        var collectionEvents = new List<NotifyCollectionChangedEventArgs>();
        context.Items.CollectionChanged += (_, e) => collectionEvents.Add(e);

        messenger.Send(new SetQueueMessage(new QueueSession(0, items), shouldPlay: false));

        await Assert.That(context.Items.Count).IsEqualTo(250);
        await Assert.That(collectionEvents.Count).IsEqualTo(1);
        await Assert.That(collectionEvents[0].Action).IsEqualTo(NotifyCollectionChangedAction.Reset);
    }

    private sealed partial class StubPlaybackItem : IPlaybackItem
    {
        public StubPlaybackItem(IMediaSource source)
        {
            Source = source;
        }

        public IMediaSource Source { get; }
        public TimeSpan? Duration => null;
        public ISingleSelectMediaTrackList<AudioTrack> AudioTracks => throw new NotSupportedException();
        public ISingleSelectMediaTrackList<VideoTrack> VideoTracks => throw new NotSupportedException();
        public ISubtitleTrackList SubtitleTracks => throw new NotSupportedException();
        public IReadOnlyList<Windows.Media.Core.ChapterCue> Chapters => Array.Empty<Windows.Media.Core.ChapterCue>();
        public Task WaitForParsedAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<ExpandedMediaItem>> ExpandSubItemsAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ExpandedMediaItem>>(Array.Empty<ExpandedMediaItem>());
        public void Dispose() { }
    }

    private sealed partial class CachingStubBufferManager : IPlayQueueBufferManager
    {
        private readonly Dictionary<QueueItemViewModel, IPlaybackItem> _items = new();

        public IReadOnlyList<QueueItemViewModel> BufferedItems => Array.Empty<QueueItemViewModel>();
        public bool TryGetPlaybackItem(QueueItemViewModel item, [NotNullWhen(true)] out IPlaybackItem? playbackItem) =>
            _items.TryGetValue(item, out playbackItem);
        public bool TryGetPlaybackItem(MediaViewModel vm, [NotNullWhen(true)] out IPlaybackItem? item)
        {
            item = null;
            return false;
        }
        public IPlaybackItem? GetOrCreatePlaybackItem(IMediaPlayer? player, QueueItemViewModel item)
        {
            if (player is null) return null;
            if (!_items.TryGetValue(item, out var playbackItem))
            {
                playbackItem = new StubPlaybackItem(item.Media.Source);
                _items[item] = playbackItem;
            }
            return playbackItem;
        }
        public void CleanPlaybackItem(QueueItemViewModel item) => _items.Remove(item);
        public void CleanPlaybackItems(MediaViewModel media, QueueItemViewModel? exclude = null) { }
        public void Clear() => _items.Clear();
        public void UpdateBuffer(IMediaPlayer? player, QueueSession session, MediaPlaybackAutoRepeatMode repeatMode) { }
        public void Dispose() => _items.Clear();
    }

    private sealed partial class StrictPlaybackTestMediaPlayer : TestMediaPlayer
    {
        public int PlayCallCount { get; private set; }
        public int PlayCalledWithNullItemCount { get; private set; }
        public TaskCompletionSource<bool> PlayInvoked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override void Play()
        {
            PlayCallCount++;
            if (PlaybackItem is null)
            {
                PlayCalledWithNullItemCount++;
                PlayInvoked.TrySetResult(false);
                return;
            }

            base.Play();
            PlayInvoked.TrySetResult(true);
        }
    }

    private static Task RunOnDispatcherAsync(DispatcherQueue queue, Action action)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool enqueued = queue.TryEnqueue(() =>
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
        });

        if (!enqueued)
        {
            tcs.SetException(new InvalidOperationException("Failed to enqueue onto DispatcherQueue."));
        }

        return tcs.Task;
    }

    private static (
        PlayQueueCoordinator Coordinator,
        PlayQueueContext Context,
        PlayerContext PlayerContext,
        StubSmtcService Smtc,
        StrongReferenceMessenger Messenger) CreateDeferredPlayerCoordinator()
    {
        var messenger = new StrongReferenceMessenger();
        var context = new PlayQueueContext();
        var libraryContext = new LibraryContext();
        var filesService = new StubFilesService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), libraryContext);
        var settingsStorage = new MemorySettingsStorage();
        var generalSettings = new GeneralSettingsContext(settingsStorage) { ShowRecent = true };
        var playbackSettings = new PlaybackSettingsContext(settingsStorage);
        var queueService = new QueueService(mediaFactory, filesService, generalSettings);
        var playbackControl = new PlaybackControlService(filesService, queueService);
        var smtc = new StubSmtcService();
        var playerContext = new PlayerContext();
        var bufferManager = new CachingStubBufferManager();

        var coordinator = new PlayQueueCoordinator(
            context,
            queueService,
            playbackControl,
            playbackSettings,
            smtc,
            mediaFactory,
            playerContext,
            bufferManager,
            NullLogger<PlayQueueCoordinator>.Instance,
            messenger);

        return (coordinator, context, playerContext, smtc, messenger);
    }

    [Test]
    public async Task SetQueueMessage_WhenPlayerInitializesLaterFromBackgroundThread_AssignsPlaybackItemBeforePlay()
    {
        DispatcherQueueController controller = DispatcherQueueController.CreateOnDedicatedThread();
        try
        {
            PlayQueueCoordinator coordinator = null!;
            PlayerContext playerContext = null!;
            StubSmtcService smtc = null!;
            StrongReferenceMessenger messenger = null!;

            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                (coordinator, _, playerContext, smtc, messenger) = CreateDeferredPlayerCoordinator();
                var track = CreateDummyMedia("coldstart");
                messenger.Send(new SetQueueMessage(new QueueSession(track), shouldPlay: true));
            });

            using var smtcScope = smtc;
            var player = new StrictPlaybackTestMediaPlayer();

            await Task.Run(() =>
            {
                playerContext.MediaPlayer = player;
                messenger.Send(new PropertyChangedMessage<IMediaPlayer?>(
                    playerContext,
                    nameof(PlayerContext.MediaPlayer),
                    null,
                    player));
            });

            bool playedWithItem = await player.PlayInvoked.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.That(playedWithItem).IsTrue();
            await Assert.That(player.PlayCallCount).IsEqualTo(1);
            await Assert.That(player.PlayCalledWithNullItemCount).IsEqualTo(0);
            await Assert.That(player.PlaybackItem).IsNotNull();
            await Assert.That(player.PlaybackState).IsEqualTo(MediaPlaybackState.Playing);
            GC.KeepAlive(coordinator);
        }
        finally
        {
            await controller.ShutdownQueueAsync();
        }
    }

    [Test]
    public async Task SetQueueMessage_WhenPlayerInitializesLaterOnUiThread_WiresOtherSubscribersBeforePlay()
    {
        DispatcherQueueController controller = DispatcherQueueController.CreateOnDedicatedThread();
        try
        {
            PlayQueueCoordinator coordinator = null!;
            PlayerContext playerContext = null!;
            StubSmtcService smtc = null!;
            StrongReferenceMessenger messenger = null!;
            bool downstreamSubscriberWiredBeforePlay = false;
            var player = new StrictPlaybackTestMediaPlayer();

            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                (coordinator, _, playerContext, smtc, messenger) = CreateDeferredPlayerCoordinator();

                // Register a second subscriber after PlayQueueCoordinator to verify it receives
                // PropertyChangedMessage<IMediaPlayer?> before delayed Play() is invoked.
                messenger.Register<PropertyChangedMessage<IMediaPlayer?>>(this, (_, msg) =>
                {
                    if (msg.NewValue is not null)
                    {
                        downstreamSubscriberWiredBeforePlay = player.PlayCallCount == 0;
                    }
                });

                var track = CreateDummyMedia("coldstart-ui");
                messenger.Send(new SetQueueMessage(new QueueSession(track), shouldPlay: true));

                playerContext.MediaPlayer = player;
                messenger.Send(new PropertyChangedMessage<IMediaPlayer?>(
                    playerContext,
                    nameof(PlayerContext.MediaPlayer),
                    null,
                    player));
            });

            using var smtcScope = smtc;

            bool playedWithItem = await player.PlayInvoked.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.That(downstreamSubscriberWiredBeforePlay).IsTrue();
            await Assert.That(playedWithItem).IsTrue();
            await Assert.That(player.PlayCallCount).IsEqualTo(1);
            await Assert.That(player.PlayCalledWithNullItemCount).IsEqualTo(0);
            await Assert.That(player.PlaybackItem).IsNotNull();
            await Assert.That(player.PlaybackState).IsEqualTo(MediaPlaybackState.Playing);
            GC.KeepAlive(coordinator);
        }
        finally
        {
            await controller.ShutdownQueueAsync();
        }
    }

    [Test]
    public async Task SetQueueMessage_ShouldPlayFalse_WhenPlayerInitializesLater_LoadsItemWithoutPlaying()
    {
        DispatcherQueueController controller = DispatcherQueueController.CreateOnDedicatedThread();
        try
        {
            PlayQueueCoordinator coordinator = null!;
            PlayerContext playerContext = null!;
            StubSmtcService smtc = null!;
            StrongReferenceMessenger messenger = null!;
            var player = new StrictPlaybackTestMediaPlayer();

            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                (coordinator, _, playerContext, smtc, messenger) = CreateDeferredPlayerCoordinator();
                var track = CreateDummyMedia("no-autoplay");
                messenger.Send(new SetQueueMessage(new QueueSession(track), shouldPlay: false));

                playerContext.MediaPlayer = player;
                messenger.Send(new PropertyChangedMessage<IMediaPlayer?>(
                    playerContext,
                    nameof(PlayerContext.MediaPlayer),
                    null,
                    player));
            });

            using var smtcScope = smtc;

            // Flush any queued dispatcher work scheduled by Receive(PropertyChangedMessage<IMediaPlayer?>).
            await RunOnDispatcherAsync(controller.DispatcherQueue, () => { });

            await Assert.That(player.PlaybackItem).IsNotNull();
            await Assert.That(player.PlayCallCount).IsEqualTo(0);
            await Assert.That(player.PlaybackState).IsEqualTo(MediaPlaybackState.None);
            GC.KeepAlive(coordinator);
        }
        finally
        {
            await controller.ShutdownQueueAsync();
        }
    }

    [Test]
    public async Task Clear_WhilePlayerIsNull_CancelsDelayedPlay()
    {
        DispatcherQueueController controller = DispatcherQueueController.CreateOnDedicatedThread();
        try
        {
            PlayQueueCoordinator coordinator = null!;
            PlayerContext playerContext = null!;
            StubSmtcService smtc = null!;
            StrongReferenceMessenger messenger = null!;
            var player = new StrictPlaybackTestMediaPlayer();

            await RunOnDispatcherAsync(controller.DispatcherQueue, () =>
            {
                (coordinator, _, playerContext, smtc, messenger) = CreateDeferredPlayerCoordinator();
                var track = CreateDummyMedia("cleared-before-init");
                messenger.Send(new SetQueueMessage(new QueueSession(track), shouldPlay: true));
                coordinator.Clear();

                playerContext.MediaPlayer = player;
                messenger.Send(new PropertyChangedMessage<IMediaPlayer?>(
                    playerContext,
                    nameof(PlayerContext.MediaPlayer),
                    null,
                    player));
            });

            using var smtcScope = smtc;

            await RunOnDispatcherAsync(controller.DispatcherQueue, () => { });

            await Assert.That(player.PlaybackItem).IsNull();
            await Assert.That(player.PlayCallCount).IsEqualTo(0);
            await Assert.That(player.PlaybackState).IsEqualTo(MediaPlaybackState.None);
            GC.KeepAlive(coordinator);
        }
        finally
        {
            await controller.ShutdownQueueAsync();
        }
    }

    [Test]
    public async Task PlayMediaMessage_WithQueueItem_SelectsExactSlotWhenMediaSharedAcrossOrigins()
    {
        var (coordinator, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var album = new AlbumViewModel("Album A", "Artist A", messenger);
        var albumOrigin = QueueOrigin.ForAlbum(album);
        var sharedSong = CreateDummyMedia("shared");
        var otherSong = CreateDummyMedia("other");

        var albumSlot = new QueueItemViewModel(sharedSong, albumOrigin);
        var otherSlot = new QueueItemViewModel(otherSong, albumOrigin);
        var standaloneSlot = new QueueItemViewModel(sharedSong);

        var session = new QueueSession(1, new[] { albumSlot, otherSlot, standaloneSlot });
        messenger.Send(new SetQueueMessage(session, shouldPlay: false));
        await Assert.That(context.CurrentItem).IsSameReferenceAs(otherSlot);
        await Assert.That(context.ActiveOrigin).IsEqualTo(albumOrigin);

        messenger.Send(new PlayMediaMessage(standaloneSlot));

        await Assert.That(context.CurrentItem).IsSameReferenceAs(standaloneSlot);
        await Assert.That(context.CurrentIndex).IsEqualTo(2);
        await Assert.That(context.ActiveOrigin).IsNull();
        GC.KeepAlive(coordinator);
    }
}
