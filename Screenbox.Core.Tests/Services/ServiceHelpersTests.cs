using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Enums;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Windows.Foundation.Collections;
using Windows.Media;
using Windows.Media.Playback;

namespace Screenbox.Core.Tests.Services;

public partial class ServiceHelpersTests
{
    [Test]
    public async Task PopulateCoreServices_RegistersSourceAndPlaybackMetadataServices()
    {
        ServiceCollection services = new();
        ServiceHelpers.PopulateCoreServices(services);
        services.AddLogging();

        using ServiceProvider provider = services.BuildServiceProvider();

        ISourceMetadataService sourceService = provider.GetRequiredService<ISourceMetadataService>();
        IPlaybackMetadataService playbackService = provider.GetRequiredService<IPlaybackMetadataService>();
        IMediaThumbnailService thumbnailService = provider.GetRequiredService<IMediaThumbnailService>();

        await Assert.That(sourceService).IsNotNull();
        await Assert.That(sourceService).IsTypeOf<StorageMetadataService>();

        await Assert.That(playbackService).IsNotNull();
        await Assert.That(playbackService).IsTypeOf<VlcMetadataService>();

        await Assert.That(thumbnailService).IsNotNull();
        await Assert.That(thumbnailService).IsTypeOf<MediaThumbnailService>();

        ISubtitleService subtitleService = provider.GetRequiredService<ISubtitleService>();
        await Assert.That(subtitleService).IsNotNull();
        await Assert.That(subtitleService).IsTypeOf<SubtitleService>();

        IMediaSourceFactory mediaSourceFactory = provider.GetRequiredService<IMediaSourceFactory>();
        await Assert.That(mediaSourceFactory).IsNotNull();
        await Assert.That(mediaSourceFactory).IsTypeOf<MediaSourceFactory>();
    }

    [Test]
    public async Task PopulateCoreServices_ResolvesPropertyViewModel()
    {
        ServiceCollection services = new();
        ServiceHelpers.PopulateCoreServices(services);
        services.AddLogging();
        services.AddSingleton<ISettingsStorage>(new SettingsStorage(new PropertySet()));

        using ServiceProvider provider = services.BuildServiceProvider();

        PropertyViewModel propertyVm = provider.GetRequiredService<PropertyViewModel>();
        await Assert.That(propertyVm).IsNotNull();
    }

    [Test]
    public async Task PopulateCoreServices_ResolvesPlaylistThumbnailService()
    {
        ServiceCollection services = new();
        ServiceHelpers.PopulateCoreServices(services);
        services.AddLogging();

        using ServiceProvider provider = services.BuildServiceProvider();

        IPlaylistThumbnailService thumbnailService = provider.GetRequiredService<IPlaylistThumbnailService>();
        await Assert.That(thumbnailService).IsNotNull();
        await Assert.That(thumbnailService).IsTypeOf<PlaylistThumbnailService>();
    }

    [Test]
    public async Task PopulateCoreServices_ResolvesPlatformInfoGeneralSettingsAndGamepadHints()
    {
        ServiceCollection services = new();
        ServiceHelpers.PopulateCoreServices(services);
        services.AddLogging();
        services.AddSingleton<ISettingsStorage>(new SettingsStorage(new PropertySet()));

        using ServiceProvider provider = services.BuildServiceProvider();

        IPlatformInfoService platformInfo = provider.GetRequiredService<IPlatformInfoService>();
        GeneralSettingsContext generalSettings = provider.GetRequiredService<GeneralSettingsContext>();
        GamepadHintsViewModel gamepadHints = provider.GetRequiredService<GamepadHintsViewModel>();

        await Assert.That(platformInfo).IsNotNull();
        await Assert.That(platformInfo).IsTypeOf<SystemPlatformInfoService>();
        await Assert.That(generalSettings).IsNotNull();
        await Assert.That(gamepadHints).IsNotNull();
        await Assert.That(gamepadHints.IsTenFootEnabled).IsEqualTo(generalSettings.UseTenFootUi);
    }

    [Test]
    public async Task PopulateCoreServices_ResolvesM3NetworkRemovableAndPageViewModels()
    {
        ServiceCollection services = new();
        ServiceHelpers.PopulateCoreServices(services);
        services.AddLogging();
        services.AddSingleton<ISettingsStorage>(new SettingsStorage(new PropertySet()));
        services.AddSingleton<INavigationService>(new Helpers.RecordingNavigationService());

        using ServiceProvider provider = services.BuildServiceProvider();

        await Assert.That(provider.GetRequiredService<IRemovableStorageService>()).IsTypeOf<RemovableStorageService>();
        await Assert.That(provider.GetRequiredService<ICredentialVaultService>()).IsTypeOf<CredentialVaultService>();
        await Assert.That(provider.GetRequiredService<INetworkBrowserBackend>()).IsTypeOf<VlcNetworkBrowserBackend>();
        await Assert.That(provider.GetRequiredService<INetworkSourceService>()).IsTypeOf<NetworkSourceService>();
        await Assert.That(provider.GetRequiredService<IInAppPickerService>()).IsTypeOf<InAppPickerService>();
        await Assert.That(provider.GetRequiredService<InAppMediaPickerViewModel>()).IsNotNull();
        await Assert.That(provider.GetRequiredService<InAppSavePlaylistViewModel>()).IsNotNull();
        await Assert.That(provider.GetRequiredService<HomePageViewModel>()).IsNotNull();
        await Assert.That(provider.GetRequiredService<NetworkPageViewModel>()).IsNotNull();
        await Assert.That(provider.GetRequiredService<VideosPageViewModel>()).IsNotNull();
        await Assert.That(provider.GetRequiredService<MusicPageViewModel>()).IsNotNull();
    }

    [Test]
    [NotInParallel("DefaultMessenger")]
    public async Task PopulateCoreServices_ResolvesPlayerFocusQuickOptionsAndPlayerPageViewModels()
    {
        ServiceCollection services = new();
        ServiceHelpers.PopulateCoreServices(services);
        services.AddLogging();
        services.AddSingleton<ISettingsStorage>(new SettingsStorage(new PropertySet()));
        services.AddSingleton<INavigationService>(new Helpers.RecordingNavigationService());
        services.AddSingleton<IWindowService>(new Helpers.StubWindowService());
        using var smtcService = new NoOpSmtcService();
        services.AddSingleton<ISystemMediaTransportControlsService>(smtcService);

        using ServiceProvider provider = services.BuildServiceProvider();

        IPlayerFocusService focusService = provider.GetRequiredService<IPlayerFocusService>();
        MainPageViewModel? mainPage = null;
        PlayerQuickOptionsViewModel? quickOptions = null;
        PlayerPageViewModel? playerPage = null;
        PlayerControlsViewModel? playerControls = null;
        FolderViewPageViewModel? folderView = null;
        FolderListViewPageViewModel? folderListView = null;
        SettingsPageViewModel? settingsPage = null;

        try
        {
            mainPage = provider.GetRequiredService<MainPageViewModel>();
            quickOptions = provider.GetRequiredService<PlayerQuickOptionsViewModel>();
            playerPage = provider.GetRequiredService<PlayerPageViewModel>();
            playerControls = provider.GetRequiredService<PlayerControlsViewModel>();
            folderView = provider.GetRequiredService<FolderViewPageViewModel>();
            folderListView = provider.GetRequiredService<FolderListViewPageViewModel>();
            settingsPage = provider.GetRequiredService<SettingsPageViewModel>();

            await Assert.That(focusService).IsTypeOf<DefaultPlayerFocusService>();
            await Assert.That(mainPage).IsNotNull();
            await Assert.That(quickOptions).IsNotNull();
            await Assert.That(playerPage).IsNotNull();
            await Assert.That(playerControls).IsNotNull();
            await Assert.That(folderView).IsNotNull();
            await Assert.That(folderListView).IsNotNull();
            await Assert.That(settingsPage).IsNotNull();
        }
        finally
        {
            if (mainPage is not null) WeakReferenceMessenger.Default.UnregisterAll(mainPage);
            if (quickOptions is not null) WeakReferenceMessenger.Default.UnregisterAll(quickOptions);
            if (playerPage is not null) WeakReferenceMessenger.Default.UnregisterAll(playerPage);
            if (playerControls is not null) WeakReferenceMessenger.Default.UnregisterAll(playerControls);
            if (folderView is not null) WeakReferenceMessenger.Default.UnregisterAll(folderView);
            if (folderListView is not null) WeakReferenceMessenger.Default.UnregisterAll(folderListView);
            if (settingsPage is not null) WeakReferenceMessenger.Default.UnregisterAll(settingsPage);
            WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<CommonViewModel>());
            WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<GamepadHintsViewModel>());
            WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<PlaybackSessionViewModel>());
            WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<VolumeViewModel>());
            WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<IPlayQueueCoordinator>());
            WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<IPlaybackProgressTracker>());
            WeakReferenceMessenger.Default.UnregisterAll(provider.GetRequiredService<IRecentMediaCoordinator>());
        }
    }

    private sealed partial class NoOpSmtcService : ISystemMediaTransportControlsService, IDisposable
    {
        private readonly MediaPlayer _winRtPlayer = new();
        public SystemMediaTransportControls TransportControls => _winRtPlayer.SystemMediaTransportControls;
        public void UpdatePlaybackPosition(TimeSpan position, TimeSpan startTime, TimeSpan endTime) { }
        public void UpdatePlaybackStatus(MediaPlaybackState state) { }
        public Task UpdateTransportControlsDisplayAsync(MediaViewModel? item) => Task.CompletedTask;
        public void ClosePlayback() { }
        public void Dispose() => _winRtPlayer.Dispose();
    }
}
