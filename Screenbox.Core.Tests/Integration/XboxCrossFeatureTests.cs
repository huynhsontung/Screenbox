using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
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
using Windows.System;
using Windows.UI.Xaml.Controls;
using MediaPlaybackType = Screenbox.Core.Enums.MediaPlaybackType;

namespace Screenbox.Core.Tests.Integration;

[NotInParallel("DefaultMessenger")]
public sealed partial class XboxCrossFeatureTests
{
    private sealed class RecordingDisplayRequestService : IDisplayRequestService
    {
        public int ActiveCount { get; private set; }
        public bool IsActive => ActiveCount > 0;
        public int ReleaseAllCalls { get; private set; }

        public void RequestActive() => ActiveCount++;

        public void RequestRelease()
        {
            if (ActiveCount > 0)
            {
                ActiveCount--;
            }
        }

        public void ReleaseAll()
        {
            ReleaseAllCalls++;
            ActiveCount = 0;
        }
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

    private sealed class NoOpPlaylistThumbnailService : IPlaylistThumbnailService
    {
        public Task<byte[]?> ReadThumbnailAsync(string playlistId, CancellationToken cancellationToken = default) =>
            Task.FromResult<byte[]?>(null);

        public Task<byte[]?> BuildAndCacheThumbnailAsync(string playlistId, IReadOnlyList<PlaylistThumbnailItem> items, CancellationToken cancellationToken = default) =>
            Task.FromResult<byte[]?>(null);

        public Task DeleteThumbnailAsync(string playlistId) => Task.CompletedTask;
    }

    private static async Task InitializeMediaPlayerAsync(
        PlayerElementViewModel vm,
        PlayerContext playerContext,
        TestMediaPlayer expectedPlayer)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(PlayerContext.MediaPlayer) &&
                ReferenceEquals(playerContext.MediaPlayer, expectedPlayer))
            {
                tcs.TrySetResult();
            }
        }

        playerContext.PropertyChanged += OnPropertyChanged;
        try
        {
            vm.Initialize([]);
            if (ReferenceEquals(playerContext.MediaPlayer, expectedPlayer))
            {
                tcs.TrySetResult();
            }

            await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            playerContext.PropertyChanged -= OnPropertyChanged;
        }
    }

    [Test]
    public async Task T3_01_UseTenFootUiToggle_SyncsMainCommonAndHintsWhilePreservingSearchQueryAndGamepadView()
    {
        var platformInfo = new StubPlatformInfoService(isXbox: false);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var playQueueContext = new PlayQueueContext();
        var playlistsContext = new PlaylistsContext();
        var libraryContext = new LibraryContext();
        var filesService = new RecordingFilesService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), libraryContext);
        var navigationService = new RecordingNavigationService();
        var pickerService = new InAppPickerService(filesService, platformInfo, generalSettings);

        object recipient = new();
        int togglePlayerCount = 0;
        MainPageViewModel? mainVm = null;
        CommonViewModel? commonVm = null;
        GamepadHintsViewModel? hintsVm = null;

        try
        {
            WeakReferenceMessenger.Default.Register<QueueRequestMessage>(
                recipient,
                (_, msg) => msg.Reply(new QueueSession(new MediaViewModel(new UriMediaSource(new Uri("https://example.com/song.mp3"))))));
            WeakReferenceMessenger.Default.Register<TogglePlayerVisibilityMessage>(
                recipient,
                (_, _) => togglePlayerCount++);

            mainVm = new MainPageViewModel(
                playerSettings,
                generalSettings,
                new StubSearchService(),
                navigationService,
                libraryContext,
                new StubLibraryCoordinator(),
                playlistsContext,
                new StubPlaylistService(),
                new StubRecentMediaCoordinator(),
                NullLogger<MainPageViewModel>.Instance);
            mainVm.NavigationViewDisplayMode = NavigationViewDisplayMode.Compact;
            commonVm = new CommonViewModel(
                navigationService,
                pickerService,
                mediaFactory,
                playerSettings,
                generalSettings,
                new StubQueueService(),
                playlistsContext);
            hintsVm = new GamepadHintsViewModel(generalSettings, playQueueContext);

            mainVm.SearchQuery = "concert";
            await Assert.That(mainVm.IsTenFootEnabled).IsFalse();
            await Assert.That(commonVm.IsTenFootEnabled).IsFalse();
            await Assert.That(hintsVm.IsTenFootEnabled).IsFalse();
            await Assert.That(hintsVm.ShouldShowBrowseHints).IsFalse();

            generalSettings.UseTenFootUi = true;
            mainVm.NavigationViewDisplayMode = NavigationViewDisplayMode.Minimal;

            await Assert.That(mainVm.IsTenFootEnabled).IsTrue();
            await Assert.That(commonVm.IsTenFootEnabled).IsTrue();
            await Assert.That(hintsVm.IsTenFootEnabled).IsTrue();
            await Assert.That(hintsVm.ShouldShowBrowseHints).IsTrue();
            await Assert.That(mainVm.SearchQuery).IsEqualTo("concert");

            mainVm.HandleGamepadKey(VirtualKey.GamepadView);
            await Assert.That(togglePlayerCount).IsEqualTo(1);

            generalSettings.UseTenFootUi = false;
            await Assert.That(mainVm.IsTenFootEnabled).IsFalse();
            await Assert.That(commonVm.IsTenFootEnabled).IsFalse();
            await Assert.That(hintsVm.ShouldShowBrowseHints).IsFalse();
            await Assert.That(mainVm.SearchQuery).IsEqualTo("concert");
        }
        finally
        {
            if (mainVm is not null) WeakReferenceMessenger.Default.UnregisterAll(mainVm);
            if (commonVm is not null) WeakReferenceMessenger.Default.UnregisterAll(commonVm);
            if (hintsVm is not null) WeakReferenceMessenger.Default.UnregisterAll(hintsVm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task T3_02_IsXboxTrue_RoutesAllCorePickerAndGatedFlowsWithoutSystemPickers()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        var platformInfo = new StubPlatformInfoService(isXbox: true);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var librarySettings = new LibrarySettingsContext(new MemorySettingsStorage());
        var playbackSettings = new PlaybackSettingsContext(new MemorySettingsStorage());
        var filesService = new RecordingFilesService();
        var navigationService = new RecordingNavigationService();
        var libraryContext = new LibraryContext();
        var playlistsContext = new PlaylistsContext();
        var playQueueContext = new PlayQueueContext();
        var recentContext = new RecentContext();
        var mediaPlayer = new TestMediaPlayer
        {
            PlaybackItem = new TestPlaybackItem(new UriMediaSource(new Uri("https://example.com/movie.mkv")))
        };
        var playerContext = new PlayerContext { MediaPlayer = mediaPlayer };
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), libraryContext);
        var pickerService = new InAppPickerService(filesService, platformInfo, generalSettings);
        var queueService = new StubQueueService();
        var playlistService = new StubPlaylistService();
        var usbService = new StubRemovableStorageService();
        var networkService = new StubNetworkSourceService();
        var progressTracker = new StubPlaybackProgressTracker();

        int inAppPickerRequestCount = 0;
        int inAppSaveRequestCount = 0;
        object recipient = new();
        WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(recipient, (_, msg) =>
        {
            inAppPickerRequestCount++;
            msg.Reply((InAppPickerResult?)null);
        });
        WeakReferenceMessenger.Default.Register<InAppSavePlaylistRequestMessage>(recipient, (_, msg) =>
        {
            inAppSaveRequestCount++;
            msg.Reply((InAppPickerResult?)null);
        });

        CommonViewModel commonVm = await dispatcher.RunAsync(() => new CommonViewModel(
            navigationService, pickerService, mediaFactory, playerSettings, generalSettings, queueService, playlistsContext));
        HomePageViewModel homeVm = await dispatcher.RunAsync(() => new HomePageViewModel(
            recentContext, new StubRecentMediaCoordinator(), new SelectionViewModel(), mediaFactory, pickerService,
            generalSettings, queueService, playlistsContext, navigationService, usbService, networkService, progressTracker, platformInfo));
        var queuePanelVm = new PlayQueuePanelViewModel(
            playQueueContext, new StubPlayQueueCoordinator(), new SelectionViewModel(), pickerService, queueService, mediaFactory);
        var queuePageVm = new PlayQueuePageViewModel(
            filesService, pickerService, new StubPlayQueueCoordinator(), mediaFactory, queueService);
        var playlistsVm = new PlaylistsPageViewModel(
            pickerService, playlistService, playlistsContext, new SelectionViewModel());
        PlaylistDetailsPageViewModel playlistDetailsVm = await dispatcher.RunAsync(() => new PlaylistDetailsPageViewModel(
            pickerService, new TestMetadataService(), playlistService, queueService, mediaFactory));
        var playlist = new PlaylistViewModel(playlistService, new NoOpPlaylistThumbnailService(), mediaFactory, NullLogger<PlaylistViewModel>.Instance)
        {
            Name = "Xbox Playlist"
        };
        await dispatcher.RunAsync(() => playlistDetailsVm.OnNavigatedTo(playlist));
        var trackPickerVm = new CompositeTrackPickerViewModel(
            playerContext, filesService, pickerService, new StubSubtitleService(), playbackSettings);
        SettingsPageViewModel settingsVm = await dispatcher.RunAsync(() => new SettingsPageViewModel(
            playerSettings, librarySettings, playbackSettings, generalSettings, filesService, platformInfo,
            libraryContext, new StubLibraryCoordinator(), new StubRecentMediaCoordinator(), progressTracker,
            NullLogger<SettingsPageViewModel>.Instance));

        try
        {
            await commonVm.OpenFilesCommand.ExecuteAsync(null);
            await homeVm.OpenFolderCommand.ExecuteAsync(null);
            await queuePanelVm.AddFilesCommand.ExecuteAsync(null);
            await queuePageVm.AddFolderCommand.ExecuteAsync(null);
            await playlistDetailsVm.AddFilesCommand.ExecuteAsync(null);
            await playlistDetailsVm.ExportPlaylistAsync();
            await playlistsVm.ImportPlaylistCommand.ExecuteAsync(null);
            await playlistsVm.ExportPlaylistAsync(playlist);
            await trackPickerVm.AddSubtitleCommand.ExecuteAsync(null);
            await settingsVm.ChangeFrameCaptureLocationCommand.ExecuteAsync(null);
            await settingsVm.OpenFrameCaptureFolderCommand.ExecuteAsync(null);

            await Assert.That(inAppPickerRequestCount).IsEqualTo(7);
            await Assert.That(inAppSaveRequestCount).IsEqualTo(2);
            await Assert.That(filesService.PickFileCalls).IsEmpty();
            await Assert.That(filesService.PickMultipleFilesCalls).IsEmpty();
            await Assert.That(filesService.PickFolderCount).IsEqualTo(0);
            await Assert.That(filesService.PickSaveFileCalls).IsEmpty();
            await Assert.That(filesService.OpenFolderCalls).IsEmpty();
        }
        finally
        {
            await dispatcher.RunAsync(() => homeVm.OnUnloaded());
            WeakReferenceMessenger.Default.UnregisterAll(commonVm);
            WeakReferenceMessenger.Default.UnregisterAll(homeVm);
            WeakReferenceMessenger.Default.UnregisterAll(queuePanelVm);
            WeakReferenceMessenger.Default.UnregisterAll(queuePageVm);
            WeakReferenceMessenger.Default.UnregisterAll(playlistsVm);
            WeakReferenceMessenger.Default.UnregisterAll(playlistDetailsVm);
            WeakReferenceMessenger.Default.UnregisterAll(playlist);
            WeakReferenceMessenger.Default.UnregisterAll(trackPickerVm);
            WeakReferenceMessenger.Default.UnregisterAll(settingsVm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task T3_04_DisplayRequestAndPlayerPageOsdTransitions_HoldAcrossHideAndReleaseOnPauseAndSuspend()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        var displayRequestService = new RecordingDisplayRequestService();
        using var smtc = new StubSmtcService();
        var mediaPlayer = new TestMediaPlayer();
        var playerContext = new PlayerContext();
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var platformInfo = new StubPlatformInfoService(isXbox: true);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var filesService = new RecordingFilesService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());
        var focusService = new StubPlayerFocusService();

        object recipient = new();
        WeakReferenceMessenger.Default.Register<NavigationViewDisplayModeRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(NavigationViewDisplayMode.Compact));

        PlayerElementViewModel? elementVm = null;
        PlayerPageViewModel? playerPageVm = null;

        try
        {
            await dispatcher.RunAsync(() =>
            {
                elementVm = new PlayerElementViewModel(
                    playerContext,
                    new TestPlayerService(mediaPlayer),
                    playerSettings,
                    smtc,
                    displayRequestService,
                    NullLogger<PlayerElementViewModel>.Instance);
                playerPageVm = new PlayerPageViewModel(
                    new StubWindowService(),
                    playerSettings,
                    generalSettings,
                    new StubQueueService(),
                    new TestMetadataService(),
                    new TestMetadataService(),
                    new MediaThumbnailService(filesService, NullLogger<MediaThumbnailService>.Instance),
                    playerContext,
                    new RecordingNavigationService(),
                    mediaFactory,
                    focusService,
                    platformInfo);
            });

            await InitializeMediaPlayerAsync(elementVm!, playerContext, mediaPlayer);

            var videoItem = new TestPlaybackItem(new UriMediaSource(new Uri("https://example.com/movie.mkv")));
            videoItem.VideoTrackList.AddTrack(new VideoTrack("1", "HEVC"));
            mediaPlayer.NaturalVideoWidth = 1920;
            mediaPlayer.NaturalVideoHeight = 1080;
            mediaPlayer.RaisePlaybackItemChanged(videoItem);
            mediaPlayer.RaiseNaturalVideoSizeChanged();
            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Playing);
            await dispatcher.FlushAsync();

            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            await dispatcher.RunAsync(() =>
            {
                playerPageVm!.PlayerVisibility = PlayerVisibilityState.Visible;
                playerPageVm.AudioOnly = false;
                playerPageVm.IsPlaying = true;
                playerPageVm.TryHideControls(skipFocusCheck: true, userInitiated: true);
            });
            await dispatcher.FlushAsync();
            await Assert.That(playerPageVm!.ControlsHidden).IsTrue();
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            await dispatcher.RunAsync(() => playerPageVm.PlayerVisibility = PlayerVisibilityState.Minimal);
            await dispatcher.FlushAsync();
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Paused, MediaPlaybackState.Playing);
            await dispatcher.FlushAsync();
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(0);

            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Playing, MediaPlaybackState.Paused);
            await dispatcher.FlushAsync();
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            WeakReferenceMessenger.Default.Send(new SuspendingMessage());
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(0);
        }
        finally
        {
            if (elementVm is not null)
            {
                WeakReferenceMessenger.Default.UnregisterAll(elementVm);
            }

            if (playerPageVm is not null)
            {
                WeakReferenceMessenger.Default.UnregisterAll(playerPageVm);
            }

            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task T3_08_QuickOptionsDrawer_SwitchesGamepadHintsModeAndRestoresPlayerOsdOnClose()
    {
        var platformInfo = new StubPlatformInfoService(isXbox: true);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var playerContext = new PlayerContext { MediaPlayer = new TestMediaPlayer() };
        var playQueueContext = new PlayQueueContext();
        var playbackSession = new PlaybackSessionViewModel(playerContext);
        var playlistsContext = new PlaylistsContext();
        var filesService = new RecordingFilesService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());

        object recipient = new();
        WeakReferenceMessenger.Default.Register<NavigationViewDisplayModeRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(NavigationViewDisplayMode.Compact));

        var hintsVm = new GamepadHintsViewModel(generalSettings, playQueueContext);
        var quickOptionsVm = new PlayerQuickOptionsViewModel(
            playerContext,
            playQueueContext,
            playbackSession,
            playerSettings,
            generalSettings,
            playlistsContext,
            platformInfo);
        var playerPageVm = new PlayerPageViewModel(
            new StubWindowService(),
            playerSettings,
            generalSettings,
            new StubQueueService(),
            new TestMetadataService(),
            new TestMetadataService(),
            new MediaThumbnailService(filesService, NullLogger<MediaThumbnailService>.Instance),
            playerContext,
            new RecordingNavigationService(),
            mediaFactory,
            new StubPlayerFocusService(),
            platformInfo);

        try
        {
            playerPageVm.PlayerVisibility = PlayerVisibilityState.Visible;
            await Assert.That(hintsVm.ActiveMode).IsEqualTo(GamepadHintMode.PlayerOsd);
            await Assert.That(hintsVm.ShouldShowPlayerOsdHints).IsTrue();

            quickOptionsVm.Open(QuickOptionsSection.PlaybackSpeed);
            await Assert.That(quickOptionsVm.IsOpen).IsTrue();
            await Assert.That(playerPageVm.IsQuickOptionsOpen).IsTrue();
            await Assert.That(hintsVm.ActiveMode).IsEqualTo(GamepadHintMode.QuickOptions);

            quickOptionsVm.Close();
            await Assert.That(quickOptionsVm.IsOpen).IsFalse();
            await Assert.That(playerPageVm.IsQuickOptionsOpen).IsFalse();
            await Assert.That(hintsVm.ActiveMode).IsEqualTo(GamepadHintMode.PlayerOsd);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(hintsVm);
            WeakReferenceMessenger.Default.UnregisterAll(quickOptionsVm);
            WeakReferenceMessenger.Default.UnregisterAll(playbackSession);
            WeakReferenceMessenger.Default.UnregisterAll(playerPageVm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task T3_09_And_T3_10_RealDatabaseAndNetworkSourceService_SyncHomePinnedAndInAppPickerRoots()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        using var fixture = new TestDirectoryFixture();

        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath
        };
        await dbService.InitializeAsync();

        var backend = new StubNetworkBrowserBackend
        {
            BrowseHandler = (uri, protocol, _, _, sourceId) => NetworkBrowseResult.Success(
            (BrowseEntry[])[
                new BrowseEntry(
                    "Episode01.mkv",
                    ".mkv",
                    BrowseEntryKind.MediaFile,
                    protocol,
                    new Uri(uri, "Episode01.mkv"),
                    null,
                    null,
                    sourceId,
                    MediaPlaybackType.Video,
                    IsPlayable: true,
                    IsBrowsable: false)
            ])
        };
        var vault = new MemoryCredentialVaultService();
        var networkService = new NetworkSourceService(
            dbService,
            vault,
            backend,
            NullLogger<NetworkSourceService>.Instance,
            WeakReferenceMessenger.Default);

        var platformInfo = new StubPlatformInfoService(isXbox: true);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var filesService = new RecordingFilesService();
        var libraryContext = new LibraryContext();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), libraryContext);
        var playerContext = new PlayerContext();
        var usbService = new StubRemovableStorageService();
        var navigationService = new RecordingNavigationService();
        var pickerService = new InAppPickerService(filesService, platformInfo, generalSettings);

        (HomePageViewModel homeVm, NetworkPageViewModel networkVm, InAppMediaPickerViewModel pickerVm) =
            await dispatcher.RunAsync(() => (
                new HomePageViewModel(
                    new RecentContext(),
                    new StubRecentMediaCoordinator(),
                    new SelectionViewModel(),
                    mediaFactory,
                    pickerService,
                    generalSettings,
                    new StubQueueService(),
                    new PlaylistsContext(),
                    navigationService,
                    usbService,
                    networkService,
                    new StubPlaybackProgressTracker(),
                    platformInfo),
                new NetworkPageViewModel(
                    networkService,
                    playerContext,
                    mediaFactory,
                    NullLogger<NetworkPageViewModel>.Instance),
                new InAppMediaPickerViewModel(
                    usbService,
                    networkService,
                    libraryContext,
                    playerContext,
                    mediaFactory,
                    NullLogger<InAppMediaPickerViewModel>.Instance)));

        try
        {
            NetworkSource added = await networkService.AddOrUpdateSourceAsync(new NetworkSourceInput(
                null,
                "Media NAS",
                NetworkProtocol.Smb,
                "192.168.1.50",
                "movies",
                445,
                "xboxuser",
                "secretpass",
                IsPinned: true));

            await Task.Delay(30);
            await dispatcher.FlushAsync();

            await Assert.That(homeVm.PinnedNetworkSources).HasSingleItem();
            await Assert.That(homeVm.PinnedNetworkSources[0].Id).IsEqualTo(added.Id);
            await Assert.That(networkVm.SavedSources).HasSingleItem();

            await pickerVm.InitializeAsync(new InAppPickerRequest(
                InAppPickerMode.OpenFiles,
                FilesHelpers.SupportedFormats,
                AllowMultiple: false,
                InitialTab: InAppPickerSourceTab.Network));
            await Assert.That(pickerVm.Entries).HasSingleItem();
            await Assert.That(pickerVm.Entries[0].Name).IsEqualTo("Media NAS");

            await pickerVm.ActivateEntryCommand.ExecuteAsync(pickerVm.Entries[0]);
            await Assert.That(pickerVm.Entries).HasSingleItem();
            await Assert.That(pickerVm.Entries[0].Name).IsEqualTo("Episode01.mkv");

            await networkService.SetPinnedAsync(added.Id, false);
            await Task.Delay(30);
            await dispatcher.FlushAsync();
            await Assert.That(homeVm.PinnedNetworkSources).IsEmpty();
        }
        finally
        {
            await dispatcher.RunAsync(() => homeVm.OnUnloaded());
            WeakReferenceMessenger.Default.UnregisterAll(homeVm);
            WeakReferenceMessenger.Default.UnregisterAll(networkVm);
            WeakReferenceMessenger.Default.UnregisterAll(pickerVm);
        }
    }

    [Test]
    public async Task T3_11_InAppSubtitlePicker_AddsNetworkSrtAndUpdatesCompositeTrackPickerAndQuickOptions()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        var platformInfo = new StubPlatformInfoService(isXbox: true);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var playbackSettings = new PlaybackSettingsContext(new MemorySettingsStorage());
        var filesService = new RecordingFilesService();
        var libraryContext = new LibraryContext();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), libraryContext);
        var mediaPlayer = new TestMediaPlayer();
        var playbackItem = new TestPlaybackItem(new UriMediaSource(new Uri("smb://192.168.1.50/movies/Feature.mkv")));
        mediaPlayer.PlaybackItem = playbackItem;
        var playerContext = new PlayerContext { MediaPlayer = mediaPlayer };
        var usbService = new StubRemovableStorageService();
        var networkService = new StubNetworkSourceService();
        await networkService.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "nas-1", "Living Room NAS", NetworkProtocol.Smb, "192.168.1.50", "movies", null, null, null, IsPinned: true));
        networkService.BrowseHandler = _ => NetworkBrowseResult.Success(
        (BrowseEntry[])[
            new BrowseEntry("Feature.srt", ".srt", BrowseEntryKind.MediaFile, NetworkProtocol.Smb, new Uri("smb://192.168.1.50/movies/Feature.srt"), null, null, "nas-1", MediaPlaybackType.Unknown, false, false),
            new BrowseEntry("Feature.mkv", ".mkv", BrowseEntryKind.MediaFile, NetworkProtocol.Smb, new Uri("smb://192.168.1.50/movies/Feature.mkv"), null, null, "nas-1", MediaPlaybackType.Video, true, false)
        ]);

        var pickerService = new InAppPickerService(filesService, platformInfo, generalSettings);
        InAppMediaPickerViewModel pickerVm = await dispatcher.RunAsync(() => new InAppMediaPickerViewModel(
            usbService, networkService, libraryContext, playerContext, mediaFactory, NullLogger<InAppMediaPickerViewModel>.Instance));

        object recipient = new();
        WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(recipient, (_, msg) =>
        {
            msg.Reply(Task.Run(async () =>
            {
                await pickerVm.InitializeAsync(msg.Request, msg.CancellationToken);
                await pickerVm.SelectTabCommand.ExecuteAsync(InAppPickerSourceTab.Network);
                await pickerVm.ActivateEntryCommand.ExecuteAsync(pickerVm.Entries[0]);
                await pickerVm.ActivateEntryCommand.ExecuteAsync(pickerVm.Entries[0]);
                return await pickerVm.BuildResultAsync(cancellationToken: msg.CancellationToken);
            }));
        });

        var trackPickerVm = new CompositeTrackPickerViewModel(
            playerContext, filesService, pickerService, new StubSubtitleService(), playbackSettings);
        var playbackSession = new PlaybackSessionViewModel(playerContext);
        var quickOptionsVm = new PlayerQuickOptionsViewModel(
            playerContext, new PlayQueueContext(), playbackSession, playerSettings, generalSettings, new PlaylistsContext(), platformInfo);

        try
        {
            trackPickerVm.OnFlyoutOpening();
            quickOptionsVm.Open(QuickOptionsSection.AudioAndSubtitles);

            await trackPickerVm.AddSubtitleCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickFileCalls).IsEmpty();
            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleUriCalls).HasSingleItem();
            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleUriCalls[0].Uri).IsEqualTo(new Uri("smb://192.168.1.50/movies/Feature.srt"));
            await Assert.That(trackPickerVm.SubtitleTracks).HasSingleItem();
            await Assert.That(trackPickerVm.SubtitleTracks[0]).IsEqualTo("Feature.srt");
            await Assert.That(trackPickerVm.SubtitleTrackIndex).IsEqualTo(1);
            await Assert.That(quickOptionsVm.IsOpen).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(pickerVm);
            WeakReferenceMessenger.Default.UnregisterAll(trackPickerVm);
            WeakReferenceMessenger.Default.UnregisterAll(playbackSession);
            WeakReferenceMessenger.Default.UnregisterAll(quickOptionsVm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task T3_12_SeekBarAndPlaybackProgressTracker_PersistToSqliteAndHydrateHomeContinueWatching()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        using var fixture = new TestDirectoryFixture();
        var dbService = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = fixture.DirectoryPath
        };
        await dbService.InitializeAsync();

        var mediaUri = new Uri("https://example.com/feature.mp4");
        var mediaSource = new UriMediaSource(mediaUri);
        var mediaPlayer = new TestMediaPlayer
        {
            NaturalDuration = TimeSpan.FromMinutes(100),
            Position = TimeSpan.Zero,
            PlaybackItem = new TestPlaybackItem(mediaSource)
        };
        var playerContext = new PlayerContext { MediaPlayer = mediaPlayer };
        var playbackSettings = new PlaybackSettingsContext(new MemorySettingsStorage());
        var writerTracker = new PlaybackProgressTracker(dbService, NullLogger<PlaybackProgressTracker>.Instance);
        SeekBarViewModel seekBarVm = await dispatcher.RunAsync(() =>
            new SeekBarViewModel(playbackSettings, writerTracker, playerContext)
            {
                Length = mediaPlayer.NaturalDuration.TotalMilliseconds,
                IsSeekable = true
            });

        var result = await dispatcher.RunAsync(() => seekBarVm.Scrub(TimeSpan.FromMinutes(25)));
        await Task.Delay(80);
        await dispatcher.FlushAsync();
        await Assert.That(result.NewPosition).IsEqualTo(TimeSpan.FromMinutes(25));
        await Assert.That(mediaPlayer.Position).IsEqualTo(TimeSpan.FromMinutes(25));

        writerTracker.UpdateProgress(mediaUri.AbsoluteUri, mediaPlayer.Position);
        await writerTracker.SaveToDiskAsync();

        var readerTracker = new PlaybackProgressTracker(dbService, NullLogger<PlaybackProgressTracker>.Instance);
        var platformInfo = new StubPlatformInfoService(isXbox: true);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var filesService = new RecordingFilesService();
        var recentContext = new RecentContext();
        var mediaInfo = new MediaInfo(MediaPlaybackType.Video);
        mediaInfo.VideoProperties.Duration = TimeSpan.FromMinutes(100);
        var media = new MediaViewModel(mediaSource, mediaInfo)
        {
            Name = "Feature Film"
        };
        recentContext.Recent = (IRecentItem[])[new RecentMediaItemViewModel(media)];

        HomePageViewModel homeVm = await dispatcher.RunAsync(() => new HomePageViewModel(
            recentContext,
            new StubRecentMediaCoordinator(),
            new SelectionViewModel(),
            new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext()),
            new InAppPickerService(filesService, platformInfo, generalSettings),
            generalSettings,
            new StubQueueService(),
            new PlaylistsContext(),
            new RecordingNavigationService(),
            new StubRemovableStorageService(),
            new StubNetworkSourceService(),
            readerTracker,
            platformInfo));

        try
        {
            await dispatcher.RunAsync(() => homeVm.OnLoaded());
            await Task.Delay(50);
            await dispatcher.FlushAsync();

            await Assert.That(homeVm.ShowContinueWatching).IsTrue();
            await Assert.That(homeVm.Recent).HasSingleItem();
            var recentCard = (RecentMediaItemViewModel)homeVm.Recent[0];
            await Assert.That(recentCard.HasResumePosition).IsTrue();
            await Assert.That(recentCard.ResumePosition).IsEqualTo(TimeSpan.FromMinutes(25));
            await Assert.That(recentCard.ResumeProgressPercent).IsEqualTo(25d);
        }
        finally
        {
            await dispatcher.RunAsync(() => homeVm.OnUnloaded());
            WeakReferenceMessenger.Default.UnregisterAll(seekBarVm);
            WeakReferenceMessenger.Default.UnregisterAll(writerTracker);
            WeakReferenceMessenger.Default.UnregisterAll(readerTracker);
            WeakReferenceMessenger.Default.UnregisterAll(homeVm);
        }
    }
}
