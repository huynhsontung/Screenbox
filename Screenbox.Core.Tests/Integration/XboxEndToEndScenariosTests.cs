using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
using Windows.System;
using Windows.UI.Xaml.Controls;
using MediaPlaybackType = Screenbox.Core.Enums.MediaPlaybackType;

namespace Screenbox.Core.Tests.Integration;

[NotInParallel("DefaultMessenger")]
public sealed partial class XboxEndToEndScenariosTests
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

    private static ServiceProvider BuildCoreServiceProvider(
        string dbFolderPath,
        bool isXbox,
        RecordingFilesService filesService,
        RecordingNavigationService navigationService,
        StubRemovableStorageService usbService,
        MemoryCredentialVaultService vaultService,
        StubNetworkBrowserBackend networkBackend,
        RecordingDisplayRequestService displayRequestService,
        StubPlayerFocusService focusService,
        TestMediaPlayer? mediaPlayer = null,
        StubWindowService? windowService = null,
        MemorySettingsStorage? settingsStorage = null)
    {
        var services = new ServiceCollection();
        ServiceHelpers.PopulateCoreServices(services);
        services.AddLogging();
        services.AddSingleton<ISettingsStorage>(settingsStorage ?? new MemorySettingsStorage());
        services.AddSingleton<IPlatformInfoService>(new StubPlatformInfoService(isXbox));
        services.AddSingleton<IFilesService>(filesService);
        services.AddSingleton<INavigationService>(navigationService);
        services.AddSingleton<IWindowService>(windowService ?? new StubWindowService());
        services.AddSingleton<IPlayerService>(new TestPlayerService(mediaPlayer ?? new TestMediaPlayer()));
        services.AddSingleton<ISystemMediaTransportControlsService, StubSmtcService>();
        services.AddSingleton<IDisplayRequestService>(displayRequestService);
        services.AddSingleton<IRemovableStorageService>(usbService);
        services.AddSingleton<ICredentialVaultService>(vaultService);
        services.AddSingleton<INetworkBrowserBackend>(networkBackend);
        services.AddSingleton<IPlayerFocusService>(focusService);
        var metadataService = new TestMetadataService();
        services.AddSingleton<ISourceMetadataService>(metadataService);
        services.AddSingleton<IPlaybackMetadataService>(metadataService);
        services.AddSingleton<IPlaylistThumbnailService, NoOpPlaylistThumbnailService>();
        services.AddSingleton<ILibraryCoordinator, StubLibraryCoordinator>();

        ServiceProvider provider = services.BuildServiceProvider();
        var dbService = (DatabaseService)provider.GetRequiredService<IDatabaseService>();
        dbService.DbFolderPath = dbFolderPath;
        return provider;
    }

    private static void UnregisterCoreSingletons(ServiceProvider provider)
    {
        WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<CommonViewModel>());
        WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<GamepadHintsViewModel>());
        WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<PlaybackSessionViewModel>());
        WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<VolumeViewModel>());
        WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<IPlayQueueCoordinator>());
        WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<IPlaybackProgressTracker>());
        WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<IRecentMediaCoordinator>());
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
    public async Task T4_01_FreshXboxFirstRun_ZeroLocalLibrary_SurfacesOnboardingAndNonDeadEndActions()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        using var fixture = new TestDirectoryFixture();
        var filesService = new RecordingFilesService();
        var navigationService = new RecordingNavigationService();
        var usbService = new StubRemovableStorageService();
        var vaultService = new MemoryCredentialVaultService();
        var networkBackend = new StubNetworkBrowserBackend();
        var displayRequestService = new RecordingDisplayRequestService();
        var focusService = new StubPlayerFocusService();

        using ServiceProvider provider = BuildCoreServiceProvider(
            fixture.DirectoryPath,
            isXbox: true,
            filesService,
            navigationService,
            usbService,
            vaultService,
            networkBackend,
            displayRequestService,
            focusService);

        await provider.GetRequiredService<IDatabaseService>().InitializeAsync();

        object recipient = new();
        WeakReferenceMessenger.Default.Register<NavigationViewDisplayModeRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(NavigationViewDisplayMode.Compact));

        (HomePageViewModel homeVm, VideosPageViewModel videosVm, MusicPageViewModel musicVm, GamepadHintsViewModel hintsVm, CommonViewModel commonVm) =
            await dispatcher.RunAsync(() => (
                provider.GetRequiredService<HomePageViewModel>(),
                provider.GetRequiredService<VideosPageViewModel>(),
                provider.GetRequiredService<MusicPageViewModel>(),
                provider.GetRequiredService<GamepadHintsViewModel>(),
                provider.GetRequiredService<CommonViewModel>()));

        try
        {
            await dispatcher.RunAsync(() => homeVm.OnLoaded());
            await Task.Delay(50);
            await dispatcher.RunAsync(() =>
            {
                videosVm.UpdateVideos();
                musicVm.UpdateSongs();
            });
            await dispatcher.FlushAsync();

            await Assert.That(homeVm.IsXbox).IsTrue();
            await Assert.That(homeVm.IsTenFootEnabled).IsTrue();
            await Assert.That(homeVm.ShowOnboardingHero).IsTrue();
            await Assert.That(homeVm.OnboardingActions.Count).IsEqualTo(3);
            await Assert.That(homeVm.ShowUsbEmptyCard).IsTrue();

            await Assert.That(videosVm.HasVideos).IsFalse();
            await Assert.That(videosVm.HasLibrary).IsFalse();
            await Assert.That(videosVm.ShouldCollapseLibraryTabs).IsFalse();
            await Assert.That(videosVm.ShowXboxOrTenFootActions).IsTrue();

            await Assert.That(musicVm.HasContent).IsFalse();
            await Assert.That(musicVm.LibraryLoaded).IsFalse();
            await Assert.That(musicVm.ShowXboxOrTenFootActions).IsTrue();

            await Assert.That(hintsVm.ShouldShowBrowseHints).IsTrue();
            await Assert.That(hintsVm.ActiveMode).IsEqualTo(GamepadHintMode.Browse);
            await Assert.That(commonVm.EffectiveContentPagePadding.Left).IsGreaterThanOrEqualTo(32d);
            await Assert.That(commonVm.EffectiveContentPagePadding.Top).IsGreaterThanOrEqualTo(24d);

            await videosVm.BrowseUsbCommand.ExecuteAsync(null);
            musicVm.OpenNetworkCommand.Execute(null);

            await Assert.That(navigationService.NavigateCalls.Count).IsEqualTo(2);
            await Assert.That(navigationService.NavigateCalls[0].ViewModelType).IsEqualTo(typeof(FolderViewPageViewModel));
            await Assert.That(navigationService.NavigateCalls[1].ViewModelType).IsEqualTo(typeof(NetworkPageViewModel));
            await Assert.That(filesService.PickFileCalls).IsEmpty();
            await Assert.That(filesService.PickMultipleFilesCalls).IsEmpty();
            await Assert.That(filesService.PickFolderCount).IsEqualTo(0);
        }
        finally
        {
            await dispatcher.RunAsync(() => homeVm.OnUnloaded());
            WeakReferenceMessenger.Default.UnregisterAll(homeVm);
            WeakReferenceMessenger.Default.UnregisterAll(videosVm);
            WeakReferenceMessenger.Default.UnregisterAll(musicVm);
            UnregisterCoreSingletons(provider);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task T4_02_UsbMovieNight_PlaysUsbVideoScrubsSeekBarAddsInAppSrtAndAdjustsSpeed()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        using var fixture = new TestDirectoryFixture();
        string moviePath = Path.Combine(fixture.DirectoryPath, "Feature.mkv");
        string srtPath = Path.Combine(fixture.DirectoryPath, "Feature.srt");
        await File.WriteAllBytesAsync(moviePath, [0x01, 0x02]);
        await File.WriteAllTextAsync(srtPath, "1\n00:00:00,000 --> 00:00:01,000\nLine 1");
        StorageFolder usbRoot = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
        StorageFile movieFile = await StorageFile.GetFileFromPathAsync(moviePath);

        var filesService = new RecordingFilesService();
        var navigationService = new RecordingNavigationService();
        var usbService = new StubRemovableStorageService
        {
            Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("Movie USB", usbRoot.Path, usbRoot, 2, IsAccessible: true)]
        };
        var vaultService = new MemoryCredentialVaultService();
        var networkBackend = new StubNetworkBrowserBackend();
        var displayRequestService = new RecordingDisplayRequestService();
        var focusService = new StubPlayerFocusService();
        var mediaPlayer = new TestMediaPlayer
        {
            NaturalDuration = TimeSpan.FromMinutes(90),
            NaturalVideoWidth = 1920,
            NaturalVideoHeight = 1080
        };

        using ServiceProvider provider = BuildCoreServiceProvider(
            fixture.DirectoryPath,
            isXbox: true,
            filesService,
            navigationService,
            usbService,
            vaultService,
            networkBackend,
            displayRequestService,
            focusService,
            mediaPlayer);

        await provider.GetRequiredService<IDatabaseService>().InitializeAsync();

        object recipient = new();
        PlayerElementViewModel? elementVm = null;
        PlayerPageViewModel? playerPageVm = null;
        PlayerQuickOptionsViewModel? quickOptionsVm = null;
        SeekBarViewModel? seekBarVm = null;
        CompositeTrackPickerViewModel? trackPickerVm = null;
        InAppMediaPickerViewModel? pickerVm = null;
        MainPageViewModel? mainVm = null;
        HomePageViewModel? homeVm = null;

        try
        {
            mainVm = await dispatcher.RunAsync(() => provider.GetRequiredService<MainPageViewModel>());
            elementVm = await dispatcher.RunAsync(() => provider.GetRequiredService<PlayerElementViewModel>());
            playerPageVm = await dispatcher.RunAsync(() => provider.GetRequiredService<PlayerPageViewModel>());
            quickOptionsVm = await dispatcher.RunAsync(() => provider.GetRequiredService<PlayerQuickOptionsViewModel>());
            seekBarVm = await dispatcher.RunAsync(() => provider.GetRequiredService<SeekBarViewModel>());
            trackPickerVm = await dispatcher.RunAsync(() => provider.GetRequiredService<CompositeTrackPickerViewModel>());
            pickerVm = await dispatcher.RunAsync(() => provider.GetRequiredService<InAppMediaPickerViewModel>());
            homeVm = await dispatcher.RunAsync(() => provider.GetRequiredService<HomePageViewModel>());

            WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(recipient, (_, msg) =>
            {
                msg.Reply(Task.Run(async () =>
                {
                    await pickerVm.InitializeAsync(msg.Request, msg.CancellationToken);
                    await pickerVm.ActivateEntryCommand.ExecuteAsync(pickerVm.Entries[0]);
                    await pickerVm.ActivateEntryCommand.ExecuteAsync(pickerVm.Entries[0]);
                    return await pickerVm.BuildResultAsync(cancellationToken: msg.CancellationToken);
                }));
            });

            await InitializeMediaPlayerAsync(elementVm, provider.GetRequiredService<PlayerContext>(), mediaPlayer);
            await dispatcher.RunAsync(() => homeVm.OnLoaded());
            await Task.Delay(50);
            await dispatcher.FlushAsync();
            await Assert.That(homeVm.RemovableDrives).HasSingleItem();

            MediaViewModel movieMedia = new(
                new FileMediaSource(movieFile),
                new MediaInfo(MediaPlaybackType.Video))
            {
                Name = "Feature.mkv"
            };
            var playbackItem = new TestPlaybackItem(movieMedia.Source);
            playbackItem.VideoTrackList.AddTrack(new VideoTrack("1", "HEVC"));
            mediaPlayer.PlaybackItem = playbackItem;
            mediaPlayer.RaisePlaybackItemChanged(playbackItem);
            mediaPlayer.NaturalVideoWidth = 1920;
            mediaPlayer.NaturalVideoHeight = 1080;
            mediaPlayer.RaiseNaturalVideoSizeChanged();
            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Playing);

            await dispatcher.RunAsync(() =>
            {
                WeakReferenceMessenger.Default.Register<QueueRequestMessage>(
                    recipient,
                    (_, msg) => msg.Reply(new QueueSession(movieMedia)));
                WeakReferenceMessenger.Default.Send(new QueueCurrentItemChangedMessage(movieMedia));
                playerPageVm.PlayerVisibility = PlayerVisibilityState.Visible;
                seekBarVm.Length = mediaPlayer.NaturalDuration.TotalMilliseconds;
                seekBarVm.IsSeekable = true;
            });
            await dispatcher.FlushAsync();

            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            await dispatcher.RunAsync(() =>
            {
                seekBarVm.Scrub(TimeSpan.FromMinutes(12));
                mainVm.HandleGamepadKey(VirtualKey.GamepadRightShoulder);
            });
            await Task.Delay(80);
            await dispatcher.FlushAsync();
            await Assert.That(mediaPlayer.Position).IsGreaterThanOrEqualTo(TimeSpan.FromMinutes(12));

            await dispatcher.RunAsync(() => quickOptionsVm.Open(QuickOptionsSection.PlaybackSpeed));
            await Assert.That(playerPageVm.IsQuickOptionsOpen).IsTrue();
            await dispatcher.RunAsync(() => quickOptionsVm.SelectSpeedCommand.Execute(1.25));
            await Assert.That(mediaPlayer.PlaybackRate).IsEqualTo(1.25);

            trackPickerVm.OnFlyoutOpening();
            await trackPickerVm.AddSubtitleCommand.ExecuteAsync(null);
            await Assert.That(playbackItem.SubtitleTrackList.AddExternalSubtitleCalls).HasSingleItem();
            await Assert.That(trackPickerVm.SubtitleTracks).HasSingleItem();
            await Assert.That(trackPickerVm.SubtitleTracks[0]).IsEqualTo("Feature.srt");

            await dispatcher.RunAsync(() => quickOptionsVm.Close());
            bool hidOsd = await dispatcher.RunAsync(() => playerPageVm.TryHideControls(skipFocusCheck: true, userInitiated: true));
            await Assert.That(hidOsd).IsTrue();
            await Assert.That(playerPageVm.ControlsHidden).IsTrue();
            await Assert.That(playerPageVm.PlayerVisibility).IsEqualTo(PlayerVisibilityState.Visible);
            await Assert.That(filesService.PickFileCalls).IsEmpty();
        }
        finally
        {
            if (homeVm is not null) await dispatcher.RunAsync(() => homeVm.OnUnloaded());
            if (elementVm is not null) WeakReferenceMessenger.Default.UnregisterAll(elementVm);
            if (playerPageVm is not null) WeakReferenceMessenger.Default.UnregisterAll(playerPageVm);
            if (quickOptionsVm is not null) WeakReferenceMessenger.Default.UnregisterAll(quickOptionsVm);
            if (seekBarVm is not null) WeakReferenceMessenger.Default.UnregisterAll(seekBarVm);
            if (trackPickerVm is not null) WeakReferenceMessenger.Default.UnregisterAll(trackPickerVm);
            if (pickerVm is not null) WeakReferenceMessenger.Default.UnregisterAll(pickerVm);
            if (mainVm is not null) WeakReferenceMessenger.Default.UnregisterAll(mainVm);
            if (homeVm is not null) WeakReferenceMessenger.Default.UnregisterAll(homeVm);
            UnregisterCoreSingletons(provider);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task T4_03_NasAndDlnaStreaming_PersistsSourcesAndProgressAcrossRestartWithoutPlaintextPassword()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        using var fixture = new TestDirectoryFixture();
        var filesService = new RecordingFilesService();
        var navigationService = new RecordingNavigationService();
        var usbService = new StubRemovableStorageService();
        var vaultService = new MemoryCredentialVaultService();
        var networkBackend = new StubNetworkBrowserBackend
        {
            DiscoveredServers = (BrowseEntry[])
            [
                new BrowseEntry("Living Room DLNA", "UPnP", BrowseEntryKind.Server, NetworkProtocol.Upnp, new Uri("http://192.168.1.30:8200/"), null, null, null, MediaPlaybackType.Unknown, false, true)
            ],
            BrowseHandler = (uri, protocol, _, _, sourceId) => NetworkBrowseResult.Success(
            (BrowseEntry[])[
                new BrowseEntry("Cinema.mkv", ".mkv", BrowseEntryKind.MediaFile, protocol, new Uri(uri, "Cinema.mkv"), null, null, sourceId, MediaPlaybackType.Video, true, false)
            ])
        };

        string savedSourceId;
        const string cinemaUri = "smb://192.168.1.50/movies/Cinema.mkv";

        using (ServiceProvider session1 = BuildCoreServiceProvider(
            fixture.DirectoryPath,
            isXbox: true,
            filesService,
            navigationService,
            usbService,
            vaultService,
            networkBackend,
            new RecordingDisplayRequestService(),
            new StubPlayerFocusService()))
        {
            await session1.GetRequiredService<IDatabaseService>().InitializeAsync();
            INetworkSourceService netService = session1.GetRequiredService<INetworkSourceService>();
            NetworkPageViewModel networkVm = await dispatcher.RunAsync(() => session1.GetRequiredService<NetworkPageViewModel>());

            try
            {
                NetworkSource added = await netService.AddOrUpdateSourceAsync(new NetworkSourceInput(
                    null, "NAS Movies", NetworkProtocol.Smb, "192.168.1.50", "movies", 445, "nasuser", "supersecret", IsPinned: true));
                savedSourceId = added.Id;

                await await dispatcher.RunAsync(() => networkVm.LoadHubCommand.ExecuteAsync(null));
                await dispatcher.FlushAsync();

                await Assert.That(networkVm.SavedSources).HasSingleItem();
                await Assert.That(networkVm.DiscoveredServers).HasSingleItem();

                await networkVm.BrowseSourceCommand.ExecuteAsync(added);
                await Assert.That(networkVm.CurrentEntries).HasSingleItem();
                await Assert.That(networkVm.CurrentEntries[0].Name).IsEqualTo("Cinema.mkv");

                IPlaybackProgressTracker tracker = session1.GetRequiredService<IPlaybackProgressTracker>();
                tracker.UpdateProgress(cinemaUri, TimeSpan.FromMinutes(32));
                await tracker.SaveToDiskAsync();
            }
            finally
            {
                WeakReferenceMessenger.Default.UnregisterAll(networkVm);
                UnregisterCoreSingletons(session1);
            }
        }

        using (ServiceProvider session2 = BuildCoreServiceProvider(
            fixture.DirectoryPath,
            isXbox: true,
            filesService,
            navigationService,
            usbService,
            vaultService,
            networkBackend,
            new RecordingDisplayRequestService(),
            new StubPlayerFocusService()))
        {
            await session2.GetRequiredService<IDatabaseService>().InitializeAsync();
            IReadOnlyList<NetworkSource> reloadedSources = await session2.GetRequiredService<INetworkSourceService>().ListSourcesAsync();
            await Assert.That(reloadedSources).HasSingleItem();
            await Assert.That(reloadedSources[0].Id).IsEqualTo(savedSourceId);
            await Assert.That(reloadedSources[0].ToSanitizedUri()?.UserInfo).IsEqualTo(string.Empty);
            await Assert.That(vaultService.TryGetSecret(savedSourceId, "nasuser")).IsEqualTo("supersecret");

            IPlaybackProgressTracker tracker2 = session2.GetRequiredService<IPlaybackProgressTracker>();
            await tracker2.LoadFromDiskAsync();
            await Assert.That(tracker2.GetPosition(cinemaUri)).IsEqualTo(TimeSpan.FromMinutes(32));
            UnregisterCoreSingletons(session2);
        }
    }

    [Test]
    public async Task T4_04_CouchMusicAndPlaylists_ImportsExportsAndTogglesMiniPlayerCleanly()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        using var fixture = new TestDirectoryFixture();
        string songPath = Path.Combine(fixture.DirectoryPath, "Track01.mp3");
        string playlistPath = Path.Combine(fixture.DirectoryPath, "Evening.m3u8");
        await File.WriteAllBytesAsync(songPath, [0x01]);
        await File.WriteAllTextAsync(playlistPath, $"#EXTM3U\n{songPath}\n");
        StorageFolder usbRoot = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
        StorageFile songFile = await StorageFile.GetFileFromPathAsync(songPath);
        StorageFile playlistFile = await StorageFile.GetFileFromPathAsync(playlistPath);

        var filesService = new RecordingFilesService();
        var navigationService = new RecordingNavigationService();
        var usbService = new StubRemovableStorageService
        {
            Drives = (RemovableDriveInfo[])[new RemovableDriveInfo("Music USB", usbRoot.Path, usbRoot, 2, IsAccessible: true)]
        };

        using ServiceProvider provider = BuildCoreServiceProvider(
            fixture.DirectoryPath,
            isXbox: true,
            filesService,
            navigationService,
            usbService,
            new MemoryCredentialVaultService(),
            new StubNetworkBrowserBackend(),
            new RecordingDisplayRequestService(),
            new StubPlayerFocusService());

        await provider.GetRequiredService<IDatabaseService>().InitializeAsync();

        object recipient = new();
        int togglePlayerCount = 0;
        InAppMediaPickerViewModel? pickerVm = null;
        InAppSavePlaylistViewModel? saveVm = null;
        PlaylistsPageViewModel? playlistsVm = null;
        PlaylistDetailsPageViewModel? detailsVm = null;
        MainPageViewModel? mainVm = null;
        PlayerPageViewModel? playerPageVm = null;

        try
        {
            mainVm = await dispatcher.RunAsync(() => provider.GetRequiredService<MainPageViewModel>());
            mainVm.NavigationViewDisplayMode = NavigationViewDisplayMode.Compact;
            pickerVm = await dispatcher.RunAsync(() => provider.GetRequiredService<InAppMediaPickerViewModel>());
            saveVm = await dispatcher.RunAsync(() => provider.GetRequiredService<InAppSavePlaylistViewModel>());
            playlistsVm = await dispatcher.RunAsync(() => provider.GetRequiredService<PlaylistsPageViewModel>());
            detailsVm = await dispatcher.RunAsync(() => provider.GetRequiredService<PlaylistDetailsPageViewModel>());
            playerPageVm = await dispatcher.RunAsync(() => provider.GetRequiredService<PlayerPageViewModel>());

            WeakReferenceMessenger.Default.Register<QueueRequestMessage>(
                recipient,
                (_, msg) => msg.Reply(new QueueSession(provider.GetRequiredService<MediaViewModelFactory>().GetOrCreate(songFile))));
            WeakReferenceMessenger.Default.Register<TogglePlayerVisibilityMessage>(
                recipient,
                (_, _) => togglePlayerCount++);
            WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(recipient, (_, msg) =>
            {
                msg.Reply(InAppPickerResult.FromFiles((StorageFile[])[songFile]));
            });
            WeakReferenceMessenger.Default.Register<InAppSavePlaylistRequestMessage>(recipient, (_, msg) =>
            {
                msg.Reply(Task.Run(async () =>
                {
                    await saveVm.InitializeAsync(msg.Request, msg.CancellationToken);
                    await saveVm.OpenFolderCommand.ExecuteAsync(saveVm.Folders[0]);
                    saveVm.FileName = "CouchMix";
                    return await saveVm.TryCreateSaveResultAsync(msg.CancellationToken);
                }));
            });

            var playlist = new PlaylistViewModel(
                provider.GetRequiredService<IPlaylistService>(),
                provider.GetRequiredService<IPlaylistThumbnailService>(),
                provider.GetRequiredService<MediaViewModelFactory>(),
                provider.GetRequiredService<ILogger<PlaylistViewModel>>())
            {
                Name = "Couch Mix"
            };

            await dispatcher.RunAsync(() => detailsVm.OnNavigatedTo(playlist));
            await detailsVm.AddFilesCommand.ExecuteAsync(null);
            await Assert.That(playlist.Items).HasSingleItem();

            provider.GetRequiredService<PlayerSettingsContext>().LivelyActivePath = @"C:\viz\xbox_preset";
            MediaViewModel songMedia = provider.GetRequiredService<MediaViewModelFactory>().GetOrCreate(songFile);
            songMedia.MediaInfo = new MediaInfo(MediaPlaybackType.Music);
            WeakReferenceMessenger.Default.Send(new QueueCurrentItemChangedMessage(songMedia));
            await dispatcher.FlushAsync();
            WeakReferenceMessenger.Default.Send(new VisualizerChangedMessage(@"C:\viz\xbox_preset"));

            mainVm.HandleGamepadKey(VirtualKey.GamepadView);
            await Assert.That(togglePlayerCount).IsEqualTo(1);
            await Assert.That(playerPageVm.AudioOnly).IsTrue();
            await Assert.That(playerPageVm.ShowVisualizer).IsFalse();

            await playlistsVm.ExportPlaylistAsync(playlist);
            string exportedPath = Path.Combine(fixture.DirectoryPath, "CouchMix.m3u8");
            await Assert.That(File.Exists(exportedPath)).IsTrue();
            await Assert.That(filesService.PickSaveFileCalls).IsEmpty();
            await Assert.That(filesService.PickMultipleFilesCalls).IsEmpty();

            IReadOnlyList<MediaViewModel> reimported = await provider.GetRequiredService<IPlaylistService>().ImportPlaylistItemsAsync(playlistFile);
            await Assert.That(reimported).HasSingleItem();
        }
        finally
        {
            if (pickerVm is not null) WeakReferenceMessenger.Default.UnregisterAll(pickerVm);
            if (saveVm is not null) WeakReferenceMessenger.Default.UnregisterAll(saveVm);
            if (playlistsVm is not null) WeakReferenceMessenger.Default.UnregisterAll(playlistsVm);
            if (detailsVm is not null) WeakReferenceMessenger.Default.UnregisterAll(detailsVm);
            if (mainVm is not null) WeakReferenceMessenger.Default.UnregisterAll(mainVm);
            if (playerPageVm is not null) WeakReferenceMessenger.Default.UnregisterAll(playerPageVm);
            UnregisterCoreSingletons(provider);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task T4_05_DesktopHtpcTenFootToggle_SwitchesShellHintsAndHomeHubPreservingQueue()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        using var fixture = new TestDirectoryFixture();
        var filesService = new RecordingFilesService();
        var navigationService = new RecordingNavigationService();
        var usbService = new StubRemovableStorageService();

        using ServiceProvider provider = BuildCoreServiceProvider(
            fixture.DirectoryPath,
            isXbox: false,
            filesService,
            navigationService,
            usbService,
            new MemoryCredentialVaultService(),
            new StubNetworkBrowserBackend(),
            new RecordingDisplayRequestService(),
            new StubPlayerFocusService());

        await provider.GetRequiredService<IDatabaseService>().InitializeAsync();

        GeneralSettingsContext generalSettings = provider.GetRequiredService<GeneralSettingsContext>();
        PlayQueueContext queueContext = provider.GetRequiredService<PlayQueueContext>();
        var activeItem = new MediaViewModel(new UriMediaSource(new Uri("https://example.com/htpc.mkv"))) { Name = "HTPC Movie" };
        var queueItem = new QueueItemViewModel(activeItem);
        queueContext.Items.Add(queueItem);
        queueContext.CurrentItem = queueItem;

        MainPageViewModel? mainVm = null;
        CommonViewModel? commonVm = null;
        HomePageViewModel? homeVm = null;
        GamepadHintsViewModel? hintsVm = null;

        try
        {
            mainVm = await dispatcher.RunAsync(() => provider.GetRequiredService<MainPageViewModel>());
            mainVm.NavigationViewDisplayMode = NavigationViewDisplayMode.Expanded;
            commonVm = await dispatcher.RunAsync(() => provider.GetRequiredService<CommonViewModel>());
            homeVm = await dispatcher.RunAsync(() => provider.GetRequiredService<HomePageViewModel>());
            hintsVm = await dispatcher.RunAsync(() => provider.GetRequiredService<GamepadHintsViewModel>());
            IInAppPickerService pickerService = provider.GetRequiredService<IInAppPickerService>();

            await Assert.That(generalSettings.UseTenFootUi).IsFalse();
            await Assert.That(pickerService.ShouldUseInAppPicker).IsFalse();
            await Assert.That(homeVm.ShowDesktopWelcome).IsTrue();
            await Assert.That(hintsVm.ShouldShowBrowseHints).IsFalse();

            generalSettings.UseTenFootUi = true;
            await dispatcher.FlushAsync();

            await Assert.That(mainVm.IsTenFootEnabled).IsTrue();
            await Assert.That(commonVm.IsTenFootEnabled).IsTrue();
            await Assert.That(homeVm.IsTenFootEnabled).IsTrue();
            await Assert.That(homeVm.ShowOnboardingHero).IsTrue();
            await Assert.That(hintsVm.ShouldShowBrowseHints).IsTrue();
            await Assert.That(pickerService.ShouldUseInAppPicker).IsTrue();
            await Assert.That(queueContext.CurrentItem).IsSameReferenceAs(queueItem);
            await Assert.That(queueContext.Items).HasSingleItem();

            generalSettings.UseTenFootUi = false;
            await dispatcher.FlushAsync();

            await Assert.That(mainVm.IsTenFootEnabled).IsFalse();
            await Assert.That(commonVm.IsTenFootEnabled).IsFalse();
            await Assert.That(homeVm.ShowDesktopWelcome).IsTrue();
            await Assert.That(hintsVm.ShouldShowBrowseHints).IsFalse();
            await Assert.That(pickerService.ShouldUseInAppPicker).IsFalse();
            await Assert.That(queueContext.CurrentItem).IsSameReferenceAs(queueItem);
        }
        finally
        {
            if (homeVm is not null) await dispatcher.RunAsync(() => homeVm.OnUnloaded());
            if (mainVm is not null) WeakReferenceMessenger.Default.UnregisterAll(mainVm);
            if (homeVm is not null) WeakReferenceMessenger.Default.UnregisterAll(homeVm);
            UnregisterCoreSingletons(provider);
        }
    }

    [Test]
    public async Task T4_06_HostileInputAndErrorRecovery_RecoversCleanlyWithoutSystemUiOrLeakedWakeLock()
    {
        await using var dispatcher = DispatcherQueueTestHelper.CreateDedicatedDispatcher();
        using var fixture = new TestDirectoryFixture();
        var filesService = new RecordingFilesService();
        var navigationService = new RecordingNavigationService();
        var usbService = new StubRemovableStorageService();
        var networkBackend = new StubNetworkBrowserBackend
        {
            BrowseHandler = (_, _, _, _, _) => NetworkBrowseResult.Failure(NetworkBrowseErrorKind.Unreachable, "NAS offline")
        };
        var displayRequestService = new RecordingDisplayRequestService();
        var focusService = new StubPlayerFocusService();
        var mediaPlayer = new TestMediaPlayer();

        using ServiceProvider provider = BuildCoreServiceProvider(
            fixture.DirectoryPath,
            isXbox: true,
            filesService,
            navigationService,
            usbService,
            new MemoryCredentialVaultService(),
            networkBackend,
            displayRequestService,
            focusService,
            mediaPlayer);

        await provider.GetRequiredService<IDatabaseService>().InitializeAsync();

        List<NotificationMessage> notifications = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<NavigationViewDisplayModeRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(NavigationViewDisplayMode.Compact));
        WeakReferenceMessenger.Default.Register<NotificationMessage>(
            recipient,
            (_, msg) => notifications.Add(msg));
        WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(Task.FromCanceled<InAppPickerResult?>(new CancellationToken(canceled: true))));

        PlayerElementViewModel elementVm = await dispatcher.RunAsync(() => provider.GetRequiredService<PlayerElementViewModel>());
        NetworkPageViewModel networkVm = await dispatcher.RunAsync(() => provider.GetRequiredService<NetworkPageViewModel>());
        HomePageViewModel homeVm = await dispatcher.RunAsync(() => provider.GetRequiredService<HomePageViewModel>());
        PlaylistsPageViewModel playlistsVm = await dispatcher.RunAsync(() => provider.GetRequiredService<PlaylistsPageViewModel>());

        try
        {
            await InitializeMediaPlayerAsync(elementVm, provider.GetRequiredService<PlayerContext>(), mediaPlayer);
            var videoItem = new TestPlaybackItem(new UriMediaSource(new Uri("smb://nas/movies/missing.mkv")));
            videoItem.VideoTrackList.AddTrack(new VideoTrack("1", "H264"));
            mediaPlayer.RaisePlaybackItemChanged(videoItem);
            mediaPlayer.NaturalVideoWidth = 1920;
            mediaPlayer.NaturalVideoHeight = 1080;
            mediaPlayer.RaiseNaturalVideoSizeChanged();
            mediaPlayer.RaisePlaybackStateChanged(MediaPlaybackState.Playing);
            await dispatcher.FlushAsync();
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(1);

            mediaPlayer.RaiseMediaFailed();
            await dispatcher.FlushAsync();
            await Assert.That(displayRequestService.ActiveCount).IsEqualTo(0);

            NetworkSource offlineNas = await provider.GetRequiredService<INetworkSourceService>().AddOrUpdateSourceAsync(
                new NetworkSourceInput(null, "Offline NAS", NetworkProtocol.Smb, "192.168.1.250", "movies", null, null, null, false));
            await networkVm.BrowseSourceCommand.ExecuteAsync(offlineNas);
            await Assert.That(networkVm.HasError).IsTrue();
            await Assert.That(networkVm.FailedSourceId).IsEqualTo(offlineNas.Id);

            usbService.Drives = Array.Empty<RemovableDriveInfo>();
            usbService.RaiseDrivesChanged();
            await dispatcher.FlushAsync();
            await Assert.That(homeVm.RemovableDrives).IsEmpty();

            await playlistsVm.ImportPlaylistCommand.ExecuteAsync(null);
            await Assert.That(notifications.All(n => n.Level != NotificationLevel.Error)).IsTrue();
            await Assert.That(filesService.PickFileCalls).IsEmpty();
            await Assert.That(filesService.PickMultipleFilesCalls).IsEmpty();
            await Assert.That(filesService.PickFolderCount).IsEqualTo(0);
            await Assert.That(filesService.PickSaveFileCalls).IsEmpty();
        }
        finally
        {
            await dispatcher.RunAsync(() => homeVm.OnUnloaded());
            WeakReferenceMessenger.Default.UnregisterAll(elementVm);
            WeakReferenceMessenger.Default.UnregisterAll(networkVm);
            WeakReferenceMessenger.Default.UnregisterAll(homeVm);
            WeakReferenceMessenger.Default.UnregisterAll(playlistsVm);
            UnregisterCoreSingletons(provider);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }
}
