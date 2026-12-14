using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core;

public static class ServiceHelpers
{
    public static void PopulateCoreServices(ServiceCollection services)
    {
        // View models
        services.AddTransient<PlayerElementViewModel>();
        services.AddTransient<PropertyViewModel>();
        services.AddTransient<ChapterViewModel>();
        services.AddTransient<CompositeTrackPickerViewModel>();
        services.AddTransient<SeekBarViewModel>();
        services.AddTransient<VideosPageViewModel>();
        services.AddTransient<NetworkPageViewModel>();
        services.AddTransient<FolderViewPageViewModel>();
        services.AddTransient<FolderListViewPageViewModel>();
        services.AddTransient<PlayerControlsViewModel>();
        services.AddTransient<CastControlViewModel>();
        services.AddTransient<PlayerPageViewModel>();
        services.AddTransient<MainPageViewModel>();
        services.AddTransient<PlayQueuePageViewModel>();
        services.AddTransient<SettingsPageViewModel>();
        services.AddTransient<PlayQueuePanelViewModel>();
        services.AddTransient<AlbumDetailsPageViewModel>();
        services.AddTransient<ArtistDetailsPageViewModel>();
        services.AddTransient<PlaylistDetailsPageViewModel>();
        services.AddTransient<SongsPageViewModel>();
        services.AddTransient<AlbumsPageViewModel>();
        services.AddTransient<ArtistsPageViewModel>();
        services.AddTransient<AllVideosPageViewModel>();
        services.AddTransient<MusicPageViewModel>();
        services.AddTransient<SearchResultPageViewModel>();
        services.AddTransient<NotificationViewModel>();
        services.AddTransient<HomePageViewModel>();
        services.AddTransient<PlaylistViewModel>();
        services.AddTransient<PlaylistsPageViewModel>();
        services.AddTransient<SelectionViewModel>();
        services.AddTransient<InAppMediaPickerViewModel>();
        services.AddTransient<InAppSavePlaylistViewModel>();
        services.AddTransient<PlayerQuickOptionsViewModel>();
        services.AddSingleton<CommonViewModel>();   // Shared between many pages
        services.AddSingleton<GamepadHintsViewModel>();
        services.AddSingleton<PlaybackSessionViewModel>(); // Playback customization settings; Avoid thread lock
        services.AddSingleton<VolumeViewModel>();   // Avoid thread lock

        // Factories
        services.AddSingleton<IMediaSourceFactory, MediaSourceFactory>();
        services.AddSingleton<MediaViewModelFactory>();
        services.AddSingleton<StorageItemViewModelFactory>();
        services.AddTransient<ArtistViewModelFactory>();
        services.AddTransient<AlbumViewModelFactory>();

        // Contexts
        services.AddSingleton<PlayerContext>();
        services.AddSingleton<PlaylistsContext>();
        services.AddSingleton<RecentContext>();
        services.AddSingleton<CastContext>();
        services.AddSingleton<LibraryContext>();
        services.AddSingleton<PlayQueueContext>();
        services.AddSingleton<WindowContext>();
        services.AddSingleton<PlayerSettingsContext>();
        services.AddSingleton<LibrarySettingsContext>();
        services.AddSingleton<PlaybackSettingsContext>();
        services.AddSingleton<GeneralSettingsContext>();

        // Coordinators
        services.AddSingleton<ILibraryCoordinator, LibraryCoordinator>();
        services.AddSingleton<IPlayQueueCoordinator, PlayQueueCoordinator>();
        services.AddSingleton<IPlayQueueBufferManager, PlayQueueBufferManager>();
        services.AddSingleton<IPlaybackProgressTracker, PlaybackProgressTracker>();
        services.AddSingleton<IRecentMediaCoordinator, RecentMediaCoordinator>();

        // Services
        services.AddSingleton<IPlatformInfoService, SystemPlatformInfoService>();
        services.AddSingleton<ISettingsStorage, SettingsStorage>();
        services.AddSingleton<IDatabaseService, DatabaseService>();
        services.AddSingleton<IPlayerService, PlayerService>();
        services.AddSingleton<IFilesService, FilesService>();
        services.AddSingleton<ILibraryService, LibraryService>();
        services.AddSingleton<ISearchService, SearchService>();
        services.AddSingleton<IWindowService, WindowService>();
        services.AddSingleton<ICastService, CastService>();
        services.AddSingleton<ISystemMediaTransportControlsService, SystemMediaTransportControlsService>();
        services.AddSingleton<IPlaybackControlService, PlaybackControlService>();
        services.AddSingleton<IQueueService, QueueService>();
        services.AddSingleton<IPlaylistService, PlaylistService>();
        services.AddSingleton<IPlaylistThumbnailService, PlaylistThumbnailService>();
        services.AddSingleton<ISourceMetadataService, StorageMetadataService>();
        services.AddSingleton<IPlaybackMetadataService, VlcMetadataService>();
        services.AddSingleton<IMediaThumbnailService, MediaThumbnailService>();
        services.AddSingleton<ISubtitleService, SubtitleService>();
        services.AddSingleton<IRemovableStorageService, RemovableStorageService>();
        services.AddSingleton<ICredentialVaultService, CredentialVaultService>();
        services.AddSingleton<INetworkBrowserBackend, VlcNetworkBrowserBackend>();
        services.AddSingleton<INetworkSourceService, NetworkSourceService>();
        services.AddSingleton<IInAppPickerService, InAppPickerService>();
        services.TryAddSingleton<IPlayerFocusService, DefaultPlayerFocusService>();
    }
}
