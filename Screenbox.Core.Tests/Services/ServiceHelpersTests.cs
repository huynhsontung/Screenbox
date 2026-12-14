using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Windows.Foundation.Collections;

namespace Screenbox.Core.Tests.Services;

public class ServiceHelpersTests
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

        using ServiceProvider provider = services.BuildServiceProvider();

        IPlayerFocusService focusService = provider.GetRequiredService<IPlayerFocusService>();
        MainPageViewModel mainPage = provider.GetRequiredService<MainPageViewModel>();
        PlayerQuickOptionsViewModel quickOptions = provider.GetRequiredService<PlayerQuickOptionsViewModel>();
        PlayerPageViewModel playerPage = provider.GetRequiredService<PlayerPageViewModel>();

        try
        {
            await Assert.That(focusService).IsTypeOf<DefaultPlayerFocusService>();
            await Assert.That(mainPage).IsNotNull();
            await Assert.That(quickOptions).IsNotNull();
            await Assert.That(playerPage).IsNotNull();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(mainPage);
            WeakReferenceMessenger.Default.UnregisterAll(quickOptions);
            WeakReferenceMessenger.Default.UnregisterAll(playerPage);
        }
    }
}
