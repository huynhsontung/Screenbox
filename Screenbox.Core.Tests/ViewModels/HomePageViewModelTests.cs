using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;
using Windows.UI.Xaml.Data;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class HomePageViewModelTests
{
    private static MediaViewModel CreateDummyMedia(string name) =>
        new(new UriMediaSource(new Uri($"https://example.com/{name}.mp3"))) { Name = name };

    private sealed class DummyCoordinator : IRecentMediaCoordinator
    {
        public Task LoadAsync(bool forceReload = false) => Task.CompletedTask;
        public Task LoadDetailsAsync() => Task.CompletedTask;
        public Task RemoveAsync(IRecentItem item) => Task.CompletedTask;
        public Task ClearAsync() => Task.CompletedTask;
    }

    private static (
        HomePageViewModel ViewModel,
        RecentContext RecentContext,
        PlaylistsContext PlaylistsContext,
        RecordingNavigationService NavigationService,
        StubRemovableStorageService RemovableStorage,
        StubNetworkSourceService NetworkSourceService,
        StubPlaybackProgressTracker ProgressTracker,
        GeneralSettingsContext GeneralSettings,
        StrongReferenceMessenger Messenger) CreateViewModel(
        IRecentMediaCoordinator? coordinator = null,
        IFilesService? filesService = null,
        IQueueService? queueService = null,
        GeneralSettingsContext? generalSettings = null,
        IPlaybackProgressTracker? progressTracker = null,
        IPlatformInfoService? platformInfo = null,
        RecentContext? recentContext = null,
        StrongReferenceMessenger? messenger = null,
        bool isXbox = false,
        bool useTenFoot = false)
    {
        messenger ??= new StrongReferenceMessenger();
        recentContext ??= new RecentContext(messenger);
        coordinator ??= new DummyCoordinator();
        var selection = new SelectionViewModel();
        var libraryContext = new LibraryContext();
        filesService ??= new RecordingFilesService();
        queueService ??= new StubQueueService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), libraryContext);
        platformInfo ??= new StubPlatformInfoService(isXbox);
        generalSettings ??= new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo, messenger)
        {
            UseTenFootUi = useTenFoot
        };
        var playlistsContext = new PlaylistsContext();
        var navigationService = new RecordingNavigationService();
        var removableStorage = new StubRemovableStorageService();
        var networkSourceService = new StubNetworkSourceService(messenger);
        progressTracker ??= new StubPlaybackProgressTracker();
        var inAppPickerService = new InAppPickerService(filesService, platformInfo, generalSettings, messenger);

        var vm = new HomePageViewModel(
            recentContext,
            coordinator,
            selection,
            mediaFactory,
            inAppPickerService,
            generalSettings,
            queueService,
            playlistsContext,
            navigationService,
            removableStorage,
            networkSourceService,
            progressTracker,
            platformInfo,
            messenger);

        return (vm, recentContext, playlistsContext, navigationService, removableStorage, networkSourceService,
            progressTracker as StubPlaybackProgressTracker ?? new StubPlaybackProgressTracker(), generalSettings, messenger);
    }

    [Test]
    public async Task PlaySelectedNext_QueuesSelectedItemsInNaturalForwardOrder()
    {
        (HomePageViewModel vm, RecentContext recentContext, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel();

        var track1 = CreateDummyMedia("Track 1");
        var track2 = CreateDummyMedia("Track 2");
        var track3 = CreateDummyMedia("Track 3");

        var album = new AlbumViewModel("Album 1", "Artist 1", messenger);
        album.RelatedSongs.Add(track1);
        album.RelatedSongs.Add(track2);

        recentContext.Recent = new IRecentItem[] { album, new RecentMediaItemViewModel(track3, messenger) };

        vm.Selection.IsSelectionModeActive = true;
        vm.Selection.SelectRange(new ItemIndexRange(0, 2));

        IReadOnlyList<QueueItemViewModel>? queuedItems = null;

        messenger.Register<QueueRequestMessage>(this, (_, msg) =>
        {
            msg.Reply(new QueueSession());
        });

        messenger.Register<SetQueueMessage>(this, (_, msg) =>
        {
            queuedItems = msg.Value.Items;
        });

        await vm.PlaySelectedNextCommand.ExecuteAsync(null);

        await Assert.That(queuedItems).IsNotNull();
        await Assert.That(queuedItems!.Count).IsEqualTo(3);
        await Assert.That(queuedItems[0].Media.Name).IsEqualTo("Track 1");
        await Assert.That(queuedItems[1].Media.Name).IsEqualTo("Track 2");
        await Assert.That(queuedItems[2].Media.Name).IsEqualTo("Track 3");
    }

    [Test]
    public async Task PlaySelected_MultipleItems_ClearsContainerOriginSoTracksRecordIndividually()
    {
        (HomePageViewModel vm, RecentContext recentContext, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel();

        var track1 = new RecentMediaItemViewModel(CreateDummyMedia("Track 1"), messenger);
        var track2 = new RecentMediaItemViewModel(CreateDummyMedia("Track 2"), messenger);
        recentContext.Recent = new IRecentItem[] { track1, track2 };

        vm.Selection.IsSelectionModeActive = true;
        vm.Selection.SelectRange(new ItemIndexRange(0, 2));

        QueueSession? sentQueue = null;
        messenger.Register<SetQueueMessage>(this, (_, msg) => sentQueue = msg.Value);

        await vm.PlaySelectedCommand.ExecuteAsync(null);

        await Assert.That(sentQueue).IsNotNull();
        await Assert.That(sentQueue!.Items.Count).IsEqualTo(2);
        await Assert.That(sentQueue.Items[0].Origin).IsNull();
        await Assert.That(sentQueue.Items[1].Origin).IsNull();
    }

    [Test]
    public async Task ContextMedia_ResolvesAlbumArtistAndPlaylistViaPatternMatching()
    {
        (HomePageViewModel vm, _, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel();

        var artist = new ArtistViewModel("Artist A", messenger);
        var album = new AlbumViewModel("Album A", "Artist A", messenger);
        var track = CreateDummyMedia("Track 1");
        track.Album = album;
        track.Artists = [artist];
        album.RelatedSongs.Add(track);
        artist.RelatedSongs.Add(track);

        var emptyPlaylist = new PlaylistViewModel(null!, null!, null!, NullLogger<PlaylistViewModel>.Instance, messenger);
        emptyPlaylist.LoadPlaceholder(Guid.NewGuid().ToString(), "Empty Playlist");

        vm.ContextMedia = new RecentMediaItemViewModel(track, messenger);
        await Assert.That(vm.ContextAlbum).IsSameReferenceAs(album);
        await Assert.That(vm.ContextArtist).IsSameReferenceAs(artist);
        await Assert.That(vm.ContextPlaylist).IsNull();

        vm.ContextMedia = album;
        await Assert.That(vm.ContextAlbum).IsSameReferenceAs(album);
        await Assert.That(vm.ContextArtist).IsSameReferenceAs(artist);

        vm.ContextMedia = artist;
        await Assert.That(vm.ContextAlbum).IsNull();
        await Assert.That(vm.ContextArtist).IsSameReferenceAs(artist);

        vm.ContextMedia = new AlbumViewModel("Empty Album", "Artist", messenger);
        await Assert.That(vm.ContextAlbum).IsNull();
        vm.ContextMedia = new ArtistViewModel("Empty Artist", messenger);
        await Assert.That(vm.ContextArtist).IsNull();
        vm.ContextMedia = emptyPlaylist;
        await Assert.That(vm.ContextPlaylist).IsNull();
    }

    [Test]
    public async Task Play_MediaViewModel_TogglesOnlyWhenPlayingIndividually()
    {
        (HomePageViewModel vm, _, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel();

        var track = CreateDummyMedia("Track 1");
        var recentTrack = new RecentMediaItemViewModel(track, messenger);
        var album = new AlbumViewModel("Album A", "Artist A", messenger);

        int playMessages = 0;
        int toggleMessages = 0;
        messenger.Register<PlayMediaMessage>(this, (_, _) => playMessages++);
        messenger.Register<TogglePlayPauseMessage>(this, (_, _) => toggleMessages++);

        messenger.Send(new QueuePlaybackStateChangedMessage(
            new QueuePlaybackState(Guid.NewGuid(), QueueOrigin.ForAlbum(album), track, IsPlaying: true)));
        await Assert.That(recentTrack.IsMediaActive).IsFalse();
        await vm.PlayCommand.ExecuteAsync(recentTrack);
        await Assert.That(playMessages).IsEqualTo(1);
        await Assert.That(toggleMessages).IsEqualTo(0);

        messenger.Send(new QueuePlaybackStateChangedMessage(
            new QueuePlaybackState(Guid.NewGuid(), null, track, IsPlaying: true)));
        await Assert.That(recentTrack.IsMediaActive).IsTrue();
        await Assert.That(recentTrack.IsPlaying).IsTrue();
        await vm.PlayCommand.ExecuteAsync(recentTrack);
        await Assert.That(toggleMessages).IsEqualTo(1);
    }

    [Test]
    public async Task Recent_SyncsOrderingAndRemovalsFromRecentContextSnapshots()
    {
        var messenger = new StrongReferenceMessenger();
        var recentContext = new RecentContext(messenger);
        var track1 = new RecentMediaItemViewModel(CreateDummyMedia("Track 1"), messenger);
        var track2 = new RecentMediaItemViewModel(CreateDummyMedia("Track 2"), messenger);
        var track3 = new RecentMediaItemViewModel(CreateDummyMedia("Track 3"), messenger);

        recentContext.Recent = new IRecentItem[] { track1, track2 };

        (HomePageViewModel vm, _, _, _, _, _, _, _, _) = CreateViewModel(recentContext: recentContext, messenger: messenger);

        await Assert.That(vm.Recent.Count).IsEqualTo(2);
        await Assert.That(vm.Recent[0]).IsSameReferenceAs(track1);
        await Assert.That(vm.Recent[1]).IsSameReferenceAs(track2);

        recentContext.Recent = new IRecentItem[] { track3, track2, track1 };
        await Assert.That(vm.Recent.Count).IsEqualTo(3);
        await Assert.That(vm.Recent[0]).IsSameReferenceAs(track3);
        await Assert.That(vm.Recent[1]).IsSameReferenceAs(track2);
        await Assert.That(vm.Recent[2]).IsSameReferenceAs(track1);

        recentContext.Recent = Array.Empty<IRecentItem>();
        await Assert.That(vm.Recent).IsEmpty();
    }

    [Test]
    public async Task PlaceholderContainers_DisablePlayAndQueueCommands_ButAllowRemove()
    {
        (HomePageViewModel vm, _, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel();

        var emptyAlbum = new AlbumViewModel("Album A", "Artist A", messenger);
        var emptyArtist = new ArtistViewModel("Artist A", messenger);
        var emptyPlaylist = new PlaylistViewModel(null!, null!, null!, NullLogger<PlaylistViewModel>.Instance, messenger);
        emptyPlaylist.LoadPlaceholder(Guid.NewGuid().ToString(), "Playlist A");

        foreach (IRecentItem placeholder in new IRecentItem[] { emptyAlbum, emptyArtist, emptyPlaylist })
        {
            await Assert.That(vm.PlayCommand.CanExecute(placeholder)).IsFalse();
            await Assert.That(vm.PlayNextCommand.CanExecute(placeholder)).IsFalse();
            await Assert.That(vm.AddToQueueCommand.CanExecute(placeholder)).IsFalse();
            await Assert.That(vm.RemoveCommand.CanExecute(placeholder)).IsTrue();
        }
    }

    [Test]
    public async Task PlayCommand_PausedSingleMediaInIndividualQueue_ResumesInsteadOfReplacingQueue()
    {
        (HomePageViewModel vm, _, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel();

        var track = CreateDummyMedia("Track 1");
        var album = new AlbumViewModel("Album A", "Artist A", messenger);
        QueuePlaybackState currentState = new(Guid.NewGuid(), null, track, IsPlaying: false);

        int toggleCount = 0;
        int playMediaCount = 0;
        messenger.Register<QueuePlaybackStateRequestMessage>(this, (_, msg) => msg.Reply(currentState));
        messenger.Register<TogglePlayPauseMessage>(this, (_, _) => toggleCount++);
        messenger.Register<PlayMediaMessage>(this, (_, _) => playMediaCount++);

        var recentTrack = new RecentMediaItemViewModel(track, messenger);

        await Assert.That(recentTrack.IsMediaActive).IsTrue();
        await Assert.That(recentTrack.IsPlaying).IsFalse();
        await vm.PlayCommand.ExecuteAsync(recentTrack);
        await Assert.That(toggleCount).IsEqualTo(1);
        await Assert.That(playMediaCount).IsEqualTo(0);

        messenger.Send(new QueuePlaybackStateChangedMessage(
            new QueuePlaybackState(Guid.NewGuid(), QueueOrigin.ForAlbum(album), track, IsPlaying: false)));
        await Assert.That(recentTrack.IsMediaActive).IsFalse();
        await vm.PlayCommand.ExecuteAsync(recentTrack);
        await Assert.That(toggleCount).IsEqualTo(1);
        await Assert.That(playMediaCount).IsEqualTo(1);
    }

    [Test]
    public async Task ShowRecent_WhenDisabled_HidesRecentItems()
    {
        var messenger = new StrongReferenceMessenger();
        var recentContext = new RecentContext(messenger);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), new StubPlatformInfoService(), messenger)
        {
            ShowRecent = false
        };

        var track1 = new RecentMediaItemViewModel(CreateDummyMedia("Track 1"), messenger);
        recentContext.Recent = (IRecentItem[])[track1];

        (HomePageViewModel vm, _, _, _, _, _, _, _, _) = CreateViewModel(
            generalSettings: generalSettings,
            recentContext: recentContext,
            messenger: messenger);

        await Assert.That(vm.Recent).IsEmpty();

        recentContext.Recent = (IRecentItem[])[track1, new RecentMediaItemViewModel(CreateDummyMedia("Track 2"), messenger)];
        await Assert.That(vm.Recent).IsEmpty();

        generalSettings.ShowRecent = true;
        vm.OnLoaded();
        await Assert.That(vm.Recent.Count).IsEqualTo(2);
    }

    [Test]
    public async Task PlaySelected_MixedRecentOrigins_PreservesPerItemOrigins()
    {
        (HomePageViewModel vm, RecentContext recentContext, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel();

        var album = new AlbumViewModel("Album A", "Artist A", messenger);
        var albumTrack = CreateDummyMedia("Album Track");
        album.RelatedSongs.Add(albumTrack);
        var singleTrack = CreateDummyMedia("Single Track");

        recentContext.Recent = (IRecentItem[])[album, new RecentMediaItemViewModel(singleTrack, messenger)];
        vm.Selection.IsSelectionModeActive = true;
        vm.Selection.SelectRange(new ItemIndexRange(0, 2));

        QueueSession? sentQueue = null;
        messenger.Register<SetQueueMessage>(this, (_, msg) => sentQueue = msg.Value);

        await vm.PlaySelectedCommand.ExecuteAsync(null);

        await Assert.That(sentQueue).IsNotNull();
        await Assert.That(sentQueue!.Items.Count).IsEqualTo(2);
        await Assert.That(sentQueue.Items[0].Media).IsSameReferenceAs(albumTrack);
        await Assert.That(sentQueue.Items[0].Origin).IsEqualTo(QueueOrigin.ForAlbum(album));
        await Assert.That(sentQueue.Items[1].Media).IsSameReferenceAs(singleTrack);
        await Assert.That(sentQueue.Items[1].Origin).IsNull();
    }

    [Test]
    public async Task OpenFolderCommand_WhenCancelled_ProducesNoSideEffects()
    {
        var filesService = new RecordingFilesService { PickFolderResult = null };
        var queueService = new StubQueueService();
        (HomePageViewModel vm, _, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel(
            coordinator: new StubRecentMediaCoordinator(),
            filesService: filesService,
            queueService: queueService);

        int setQueueCount = 0;
        messenger.Register<SetQueueMessage>(this, (_, _) => setQueueCount++);

        await vm.OpenFolderCommand.ExecuteAsync(null);

        await Assert.That(filesService.PickFolderCount).IsEqualTo(1);
        await Assert.That(queueService.TryCreateQueueCalls).IsEmpty();
        await Assert.That(setQueueCount).IsEqualTo(0);
    }

    [Test]
    [NotInParallel(["DefaultMessenger", "PlayFiles"])]
    public async Task OpenFolderCommand_WhenFolderPicked_QueuesAndPlaysFolder()
    {
        var filesService = new RecordingFilesService();
        var expectedQueue = new QueueSession(CreateDummyMedia("Folder Track"));
        var queueService = new StubQueueService { CreateQueueResult = expectedQueue };
        (HomePageViewModel vm, _, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel(
            coordinator: new StubRecentMediaCoordinator(),
            filesService: filesService,
            queueService: queueService);

        using var fixture = new TestDirectoryFixture();
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
        filesService.PickFolderResult = folder;

        SetQueueMessage? received = null;
        messenger.Register<SetQueueMessage>(this, (_, msg) => received = msg);

        await vm.OpenFolderCommand.ExecuteAsync(null);

        await Assert.That(filesService.PickFolderCount).IsEqualTo(1);
        await Assert.That(queueService.TryCreateQueueCalls).HasSingleItem();
        await Assert.That(received).IsNotNull();
        await Assert.That(received!.Value).IsSameReferenceAs(expectedQueue);
        await Assert.That(received.ShouldPlay).IsTrue();
    }

    [Test]
    public async Task OpenUrlCommand_NullIsNoOp_ValidUriSendsPlayMediaMessage()
    {
        (HomePageViewModel vm, _, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel(
            coordinator: new StubRecentMediaCoordinator());

        List<MediaViewModel> played = [];
        messenger.Register<PlayMediaMessage>(this, (_, msg) => played.Add(msg.Value));

        vm.OpenUrlCommand.Execute(null);
        await Assert.That(played).IsEmpty();

        var uri = new Uri("https://example.com/stream.m3u8");
        vm.OpenUrlCommand.Execute(uri);

        await Assert.That(played).HasSingleItem();
        await Assert.That(played[0].Location).IsEqualTo(uri.OriginalString);
    }

    [Test]
    public async Task RemoveCommand_DelegatesValidItemToCoordinatorAndIgnoresNull()
    {
        var coordinator = new StubRecentMediaCoordinator();
        (HomePageViewModel vm, _, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel(coordinator: coordinator);

        var item = new RecentMediaItemViewModel(CreateDummyMedia("To Remove"), messenger);

        await vm.RemoveCommand.ExecuteAsync(null);
        await Assert.That(coordinator.RemovedItems).IsEmpty();

        await vm.RemoveCommand.ExecuteAsync(item);
        await Assert.That(coordinator.RemovedItems).HasSingleItem();
        await Assert.That(coordinator.RemovedItems[0]).IsSameReferenceAs(item);
    }

    [Test]
    public async Task TenFootHub_ExposesMultiRowSourcesOnboardingAndShortcuts()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (HomePageViewModel vm, RecentContext recentContext, PlaylistsContext playlists, RecordingNavigationService nav, StubRemovableStorageService usb, StubNetworkSourceService network, _, _, StrongReferenceMessenger messenger) =
            await dispatcher.RunAsync(() => CreateViewModel(isXbox: true, useTenFoot: true));

        await Assert.That(vm.IsTenFootEnabled).IsTrue();
        await Assert.That(vm.ShowOnboardingHero).IsTrue();
        await Assert.That(vm.ShowContinueWatching).IsFalse();
        await Assert.That(vm.ShowDesktopWelcome).IsFalse();
        await Assert.That(vm.OnboardingActions.Count).IsEqualTo(3);
        await Assert.That(vm.LibraryShortcuts.Count).IsEqualTo(4);

        using var fixture = new TestDirectoryFixture();
        StorageFolder usbFolder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
        usb.Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("Movie USB", usbFolder.Path, usbFolder, 4)];
        await network.AddOrUpdateSourceAsync(new NetworkSourceInput("nas1", "Home NAS", NetworkProtocol.Smb, "192.168.1.50", "movies", null, null, null, IsPinned: true));

        await dispatcher.RunAsync(() =>
        {
            var playlist = new PlaylistViewModel(null!, null!, null!, NullLogger<PlaylistViewModel>.Instance, messenger);
            playlist.LoadPlaceholder("p1", "Weekend");
            playlists.Playlists.Add(playlist);
            vm.OnLoaded();
        });
        await Task.Delay(50);
        await dispatcher.FlushAsync();

        await Assert.That(usb.StartWatchingCallCount).IsEqualTo(1);
        await Assert.That(vm.RemovableDrives).HasSingleItem();
        await Assert.That(vm.PinnedNetworkSources).HasSingleItem();
        await Assert.That(vm.Playlists).HasSingleItem();
        await Assert.That(vm.HasPlaylists).IsTrue();

        recentContext.Recent = (IRecentItem[])[new RecentMediaItemViewModel(CreateDummyMedia("Movie"), messenger)];
        await dispatcher.FlushAsync();
        await Assert.That(vm.ShowContinueWatching).IsTrue();
        await Assert.That(vm.ShowOnboardingHero).IsFalse();

        vm.ExecuteOnboardingActionCommand.Execute(HomeOnboardingActionKind.BrowseUsbMedia);
        await Assert.That(nav.NavigateCalls[^1].ViewModelType).IsEqualTo(typeof(FolderViewPageViewModel));

        vm.ExecuteOnboardingActionCommand.Execute(HomeOnboardingActionKind.NetworkSources);
        await Assert.That(nav.NavigateCalls[^1].ViewModelType).IsEqualTo(typeof(NetworkPageViewModel));

        vm.OpenShortcutCommand.Execute(HomeShortcutTarget.Videos);
        vm.OpenShortcutCommand.Execute(HomeShortcutTarget.Music);
        vm.OpenShortcutCommand.Execute(HomeShortcutTarget.Network);
        vm.OpenShortcutCommand.Execute(HomeShortcutTarget.Playlists);

        await Assert.That(nav.NavigateCalls[^4].ViewModelType).IsEqualTo(typeof(VideosPageViewModel));
        await Assert.That(nav.NavigateCalls[^3].ViewModelType).IsEqualTo(typeof(MusicPageViewModel));
        await Assert.That(nav.NavigateCalls[^2].ViewModelType).IsEqualTo(typeof(NetworkPageViewModel));
        await Assert.That(nav.NavigateCalls[^1].ViewModelType).IsEqualTo(typeof(PlaylistsPageViewModel));
    }

    [Test]
    public async Task UsbEmptyAndPermissionGuidance_AndShowRecentToggle_AndLargeLists_BehaveCleanly()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (HomePageViewModel vm, RecentContext recentContext, _, _, StubRemovableStorageService usb, StubNetworkSourceService network, _, GeneralSettingsContext settings, StrongReferenceMessenger messenger) =
            await dispatcher.RunAsync(() => CreateViewModel(isXbox: true, useTenFoot: true));

        await Assert.That(vm.ShowUsbEmptyCard).IsTrue();
        await Assert.That(vm.ShowUsbPermissionGuidance).IsFalse();

        usb.Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("Empty Drive", "D:\\", null, 0, IsAccessible: true)];
        await await dispatcher.RunAsync(() => vm.RefreshDrivesCommand.ExecuteAsync(null));
        await dispatcher.FlushAsync();
        await Assert.That(vm.RemovableDrives[0].IsEmpty).IsTrue();
        await Assert.That(vm.ShowUsbEmptyCard).IsFalse();
        await Assert.That(vm.ShowUsbPermissionGuidance).IsTrue();

        usb.Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("Movies USB", "E:\\", null, 5, IsAccessible: true)];
        await await dispatcher.RunAsync(() => vm.RefreshDrivesCommand.ExecuteAsync(null));
        await dispatcher.FlushAsync();
        await Assert.That(vm.ShowUsbEmptyCard).IsFalse();
        await Assert.That(vm.ShowUsbPermissionGuidance).IsFalse();

        var recentList = new List<IRecentItem>(60);
        for (int i = 0; i < 60; i++)
        {
            recentList.Add(new RecentMediaItemViewModel(CreateDummyMedia($"Item_{i}"), messenger));
        }
        recentContext.Recent = recentList;
        await dispatcher.FlushAsync();

        for (int i = 0; i < 12; i++)
        {
            await network.AddOrUpdateSourceAsync(new NetworkSourceInput($"s{i}", $"Share {i}", NetworkProtocol.Smb, $"192.168.1.{10 + i}", "media", null, null, null, IsPinned: true));
        }
        await await dispatcher.RunAsync(() => vm.RefreshNetworkSourcesAsync());
        await dispatcher.FlushAsync();

        await Assert.That(vm.Recent.Count).IsEqualTo(60);
        await Assert.That(vm.PinnedNetworkSources.Count).IsEqualTo(12);
        await Assert.That(vm.ShowContinueWatching).IsTrue();

        settings.ShowRecent = false;
        await dispatcher.FlushAsync();
        await Assert.That(vm.Recent).IsEmpty();
        await Assert.That(vm.ShowContinueWatching).IsFalse();
        await Assert.That(vm.ShowOnboardingHero).IsFalse();
        await Assert.That(vm.PinnedNetworkSources.Count).IsEqualTo(12);
        await Assert.That(vm.LibraryShortcuts.Count).IsEqualTo(4);
    }

    [Test]
    public async Task PinnedNetworkSources_ReactivelySyncsWhenNetworkSourcesChangedMessageSent()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (HomePageViewModel vm, _, _, _, _, StubNetworkSourceService network, _, _, _) =
            await dispatcher.RunAsync(() => CreateViewModel(isXbox: true, useTenFoot: true));

        await await dispatcher.RunAsync(() => vm.RefreshNetworkSourcesAsync());
        await Assert.That(vm.PinnedNetworkSources).IsEmpty();

        NetworkSource created = await network.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "nas_pin",
            "Bedroom NAS",
            NetworkProtocol.Smb,
            "192.168.1.77",
            "series",
            null,
            null,
            null,
            IsPinned: true));
        await Task.Delay(30);
        await dispatcher.FlushAsync();

        await Assert.That(vm.PinnedNetworkSources).HasSingleItem();
        await Assert.That(vm.PinnedNetworkSources[0].Id).IsEqualTo(created.Id);

        await network.SetPinnedAsync(created.Id, false);
        await Task.Delay(30);
        await dispatcher.FlushAsync();
        await Assert.That(vm.PinnedNetworkSources).IsEmpty();
    }

    [Test]
    public async Task ContinueWatching_HydratesResumePositionFromSqlitePlaybackProgress()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath
        };
        await dbService.InitializeAsync();

        var writerTracker = new PlaybackProgressTracker(dbService, NullLogger<PlaybackProgressTracker>.Instance);
        string mediaLocation = "https://example.com/movie.mp4";
        writerTracker.UpdateProgress(mediaLocation, TimeSpan.FromMinutes(15));
        await writerTracker.SaveToDiskAsync();

        var readerTracker = new PlaybackProgressTracker(dbService, NullLogger<PlaybackProgressTracker>.Instance);
        var messenger = new StrongReferenceMessenger();
        var recentContext = new RecentContext(messenger);
        var media = new MediaViewModel(new UriMediaSource(new Uri(mediaLocation)))
        {
            Name = "Feature Film"
        };
        media.MediaInfo.VideoProperties.Duration = TimeSpan.FromMinutes(60);
        var recentItem = new RecentMediaItemViewModel(media, messenger);
        recentContext.Recent = (IRecentItem[])[recentItem];

        (HomePageViewModel vm, _, _, _, _, _, _, _, _) = await dispatcher.RunAsync(() => CreateViewModel(
            progressTracker: readerTracker,
            recentContext: recentContext,
            messenger: messenger,
            isXbox: true,
            useTenFoot: true));

        await dispatcher.RunAsync(() => vm.OnLoaded());
        await Task.Delay(60);
        await dispatcher.FlushAsync();

        await Assert.That(readerTracker.IsLoaded).IsTrue();
        await Assert.That(recentItem.HasResumePosition).IsTrue();
        await Assert.That(recentItem.ResumePosition).IsEqualTo(TimeSpan.FromMinutes(15));
        await Assert.That(recentItem.ResumeProgressPercent).IsEqualTo(25.0);
    }

    [Test]
    public async Task RefreshNetworkSourcesAndDrives_ConcurrentBursts_SerializeWithoutRaceOrUnobservedExceptions()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (HomePageViewModel vm, _, _, _, StubRemovableStorageService usb, StubNetworkSourceService network, _, _, _) =
            await dispatcher.RunAsync(() => CreateViewModel(isXbox: true, useTenFoot: true));

        network.BeforeGetPinnedSourcesAsync = () => Task.Delay(1);
        usb.Drives = (RemovableDriveInfo[])
        [
            new RemovableDriveInfo("USB 1", "D:\\", null, 3, IsAccessible: true),
            new RemovableDriveInfo("USB 2", "E:\\", null, 7, IsAccessible: true)
        ];

        var tasks = new List<Task>(75);
        for (int i = 0; i < 25; i++)
        {
            int index = i;
            tasks.Add(Task.Run(async () =>
            {
                await network.AddOrUpdateSourceAsync(new NetworkSourceInput(
                    $"burst_{index}",
                    $"Share {index}",
                    NetworkProtocol.Smb,
                    $"192.168.2.{10 + index}",
                    "media",
                    null,
                    null,
                    null,
                    IsPinned: true));
                await vm.RefreshNetworkSourcesAsync();
                usb.RaiseDrivesChanged();
            }));
        }

        await Task.WhenAll(tasks);
        await await dispatcher.RunAsync(() => vm.RefreshNetworkSourcesAsync());
        await await dispatcher.RunAsync(() => vm.RefreshDrivesCommand.ExecuteAsync(null));
        await dispatcher.FlushAsync();

        await Assert.That(vm.PinnedNetworkSources.Count).IsEqualTo(25);
        await Assert.That(vm.RemovableDrives.Count).IsEqualTo(2);
    }

    [Test]
    public async Task HomePageViewModel_DoesNotLeakOnSingletons_WhenDroppedOrUnloaded()
    {
        var messenger = new WeakReferenceMessenger();
        var recentContext = new RecentContext(messenger);
        var playlistsContext = new PlaylistsContext();
        var platformInfo = new StubPlatformInfoService(isXbox: true);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo, messenger);
        var removableStorage = new StubRemovableStorageService();
        var networkService = new StubNetworkSourceService(messenger);

        WeakReference<HomePageViewModel> droppedRef = CreateTransientHomeViewModel(
            recentContext,
            playlistsContext,
            platformInfo,
            generalSettings,
            removableStorage,
            networkService,
            messenger);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        await Assert.That(droppedRef.TryGetTarget(out _)).IsFalse();

        var lifecycleMessenger = new StrongReferenceMessenger();
        var lifecycleRecentContext = new RecentContext(lifecycleMessenger);
        var lifecycleSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo, lifecycleMessenger);
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        (HomePageViewModel vm, _, PlaylistsContext vmPlaylists, _, StubRemovableStorageService vmUsb, _, _, _, _) =
            await dispatcher.RunAsync(() => CreateViewModel(generalSettings: lifecycleSettings, recentContext: lifecycleRecentContext, messenger: lifecycleMessenger));

        await dispatcher.RunAsync(() => vm.OnLoaded());
        await Task.Delay(30);
        await dispatcher.FlushAsync();
        await Assert.That(vmUsb.StartWatchingCallCount).IsEqualTo(1);
        int drivesBeforeUnload = vmUsb.GetDrivesCallCount;

        await dispatcher.RunAsync(() => vm.OnUnloaded());
        await Assert.That(vmUsb.StopWatchingCallCount).IsEqualTo(1);

        vmUsb.RaiseDrivesChanged();
        await Task.Delay(30);
        await dispatcher.FlushAsync();
        await Assert.That(vmUsb.GetDrivesCallCount).IsEqualTo(drivesBeforeUnload);

        int playlistNotifications = 0;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HomePageViewModel.HasPlaylists))
            {
                playlistNotifications++;
            }
        };

        await dispatcher.RunAsync(() =>
        {
            var p = new PlaylistViewModel(null!, null!, null!, NullLogger<PlaylistViewModel>.Instance, lifecycleMessenger);
            p.LoadPlaceholder("p1", "Unloaded Playlist");
            vmPlaylists.Playlists.Add(p);
        });
        await Assert.That(playlistNotifications).IsEqualTo(0);

        await dispatcher.RunAsync(() => vm.OnLoaded());
        await Task.Delay(30);
        await dispatcher.FlushAsync();
        await Assert.That(vmUsb.StartWatchingCallCount).IsEqualTo(2);
        await Assert.That(vmUsb.GetDrivesCallCount).IsGreaterThan(drivesBeforeUnload);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<HomePageViewModel> CreateTransientHomeViewModel(
        RecentContext recentContext,
        PlaylistsContext playlistsContext,
        IPlatformInfoService platformInfo,
        GeneralSettingsContext generalSettings,
        IRemovableStorageService removableStorage,
        INetworkSourceService networkService,
        IMessenger messenger)
    {
        var filesService = new RecordingFilesService();
        var inAppPickerService = new InAppPickerService(filesService, platformInfo, generalSettings, messenger);
        var vm = new HomePageViewModel(
            recentContext,
            new DummyCoordinator(),
            new SelectionViewModel(),
            new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext()),
            inAppPickerService,
            generalSettings,
            new StubQueueService(),
            playlistsContext,
            new RecordingNavigationService(),
            removableStorage,
            networkService,
            new StubPlaybackProgressTracker(),
            platformInfo,
            messenger);
        return new WeakReference<HomePageViewModel>(vm);
    }

    [Test]
    public async Task RecentMediaItemViewModel_WhenMediaInfoUpdatesOrRehydrated_RaisesResumeProgressPercentChanged()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath
        };
        await dbService.InitializeAsync();

        const string mediaLocation = "https://example.com/episode.mp4";
        var writerTracker = new PlaybackProgressTracker(dbService, NullLogger<PlaybackProgressTracker>.Instance);
        writerTracker.UpdateProgress(mediaLocation, TimeSpan.FromMinutes(15));
        await writerTracker.SaveToDiskAsync();

        var readerTracker = new PlaybackProgressTracker(dbService, NullLogger<PlaybackProgressTracker>.Instance);
        await readerTracker.LoadFromDiskAsync();

        var messenger = new StrongReferenceMessenger();
        var recentContext = new RecentContext(messenger);
        var media = new MediaViewModel(new UriMediaSource(new Uri(mediaLocation))) { Name = "Episode 1" };
        var recentItem = new RecentMediaItemViewModel(media, messenger);
        recentContext.Recent = (IRecentItem[])[recentItem];

        var changedProperties = new List<string?>();
        recentItem.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);

        (HomePageViewModel vm, _, _, _, _, _, _, _, _) = await dispatcher.RunAsync(() => CreateViewModel(
            progressTracker: readerTracker,
            recentContext: recentContext,
            messenger: messenger,
            isXbox: true,
            useTenFoot: true));

        await Assert.That(recentItem.ResumePosition).IsEqualTo(TimeSpan.FromMinutes(15));
        await Assert.That(recentItem.ResumeProgressPercent).IsEqualTo(0.0);

        changedProperties.Clear();
        var updatedInfo = new MediaInfo(MediaPlaybackType.Video);
        updatedInfo.VideoProperties.Duration = TimeSpan.FromMinutes(60);
        media.MediaInfo = updatedInfo;

        await Assert.That(changedProperties).Contains(nameof(RecentMediaItemViewModel.ResumeProgressPercent));
        await Assert.That(recentItem.ResumeProgressPercent).IsEqualTo(25.0);

        changedProperties.Clear();
        await dispatcher.RunAsync(() => vm.OnLoaded());
        await Task.Delay(40);
        await dispatcher.FlushAsync();

        await Assert.That(changedProperties).Contains(nameof(RecentMediaItemViewModel.ResumeProgressPercent));

        var weakMessenger = new WeakReferenceMessenger();
        WeakReference<RecentMediaItemViewModel> weakItem = CreateWeakRecentItem(media, weakMessenger);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var laterInfo = new MediaInfo(MediaPlaybackType.Video);
        laterInfo.VideoProperties.Duration = TimeSpan.FromMinutes(90);
        media.MediaInfo = laterInfo;
        await Assert.That(weakItem.TryGetTarget(out _)).IsFalse();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<RecentMediaItemViewModel> CreateWeakRecentItem(
        MediaViewModel media,
        IMessenger messenger)
    {
        var item = new RecentMediaItemViewModel(media, messenger);
        return new WeakReference<RecentMediaItemViewModel>(item);
    }

    [Test]
    public async Task OpenFolderCommand_OnXbox_UsesInAppPickerWithZeroSystemPickersAndPlaysNetworkFolder()
    {
        var filesService = new RecordingFilesService();
        (HomePageViewModel vm, _, _, _, _, _, _, _, StrongReferenceMessenger messenger) = CreateViewModel(
            coordinator: new StubRecentMediaCoordinator(),
            filesService: filesService,
            isXbox: true,
            useTenFoot: true);

        var networkTarget = BrowseTarget.FromUri(new Uri("smb://nas/movies/"), NetworkProtocol.Smb, "Movies", "src1");
        var networkEntry = new BrowseEntry(
            "Film.mkv",
            ".mkv",
            BrowseEntryKind.MediaFile,
            NetworkProtocol.Smb,
            new Uri("smb://nas/movies/Film.mkv"),
            null,
            null,
            "src1",
            MediaPlaybackType.Video,
            IsPlayable: true,
            IsBrowsable: false);

        SetQueueMessage? sentQueue = null;
        messenger.Register<InAppPickerRequestMessage>(
            this,
            (_, msg) => msg.Reply(InAppPickerResult.FromNetworkFolder(networkTarget, (BrowseEntry[])[networkEntry])));
        messenger.Register<SetQueueMessage>(this, (_, msg) => sentQueue = msg);

        await vm.OpenFolderCommand.ExecuteAsync(null);

        await Assert.That(filesService.PickFolderCount).IsEqualTo(0);
        await Assert.That(sentQueue).IsNotNull();
        await Assert.That(sentQueue!.ShouldPlay).IsTrue();
        await Assert.That(sentQueue.Value.Items).HasSingleItem();
        await Assert.That(sentQueue.Value.Items[0].Media.Name).IsEqualTo("Film.mkv");
    }
}
