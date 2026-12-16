using Microsoft.Extensions.DependencyInjection;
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
        services.AddTransient<SkipOpeningViewModel>();
        services.AddTransient<SeekBarViewModel>();
        services.AddTransient<VideosPageViewModel>();
        services.AddTransient<NetworkPageViewModel>();
        services.AddTransient<FolderViewPageViewModel>();
        services.AddTransient<FindMatchViewModel>();
        services.AddTransient<ClipViewModel>();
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
        services.AddSingleton<CommonViewModel>();   // Shared between many pages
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
        services.AddSingleton<WatchStateContext>();
        services.AddSingleton<CastContext>();
        services.AddSingleton<LibraryContext>();
        services.AddSingleton<MetadataScanContext>();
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
        services.AddSingleton<IMetadataScrapeCoordinator, MetadataScrapeCoordinator>();
        services.AddSingleton<ISubtitleResizeCoordinator, SubtitleResizeCoordinator>();
        services.AddSingleton<IRecentMediaCoordinator, RecentMediaCoordinator>();

        // Services
        services.AddSingleton<ISettingsStorage, SettingsStorage>();
        services.AddSingleton<IDatabaseService, DatabaseService>();
        services.AddSingleton<IFolderCategoryStore>(provider => (DatabaseService)provider.GetRequiredService<IDatabaseService>());
        services.AddSingleton<IShowTrackDefaultsStore>(provider => (DatabaseService)provider.GetRequiredService<IDatabaseService>());
        services.AddSingleton<IPlayerService, PlayerService>();
        services.AddSingleton<IFilesService, FilesService>();
        services.AddSingleton<IArtworkService, ArtworkService>();
        services.AddSingleton<ILibraryService, LibraryService>();
        services.AddSingleton<ISearchService, SearchService>();
        services.AddSingleton<IWindowService, WindowService>();
        services.AddSingleton<ICastService, CastService>();
        services.AddSingleton<ISystemMediaTransportControlsService, SystemMediaTransportControlsService>();
        services.AddSingleton<IPlaybackControlService, PlaybackControlService>();
        services.AddSingleton<IQueueService, QueueService>();
        services.AddSingleton<IPlaylistService, PlaylistService>();
        services.AddSingleton<IWatchStateService, WatchStateService>();
        services.AddSingleton<IFolderStatsService, FolderStatsService>();
        services.AddSingleton<IResizedSubtitleStore, ResizedSubtitleStore>();

        // Metadata scraping is opt-in and off by default. Only the factory and the coordinator are
        // registered here - never an HttpClient or a provider - so nothing network-capable is
        // constructed at app startup. The factory constructs its single shared HttpClient lazily,
        // on first use, only after the coordinator has confirmed the user opted in.
        services.AddSingleton<IMetadataProviderFactory, MetadataProviderFactory>();

        // Opt-in too. Constructing it subscribes to nothing; only turning it on starts the helper and follows playback.
        // Its DiscordActivityLabels come from the app, which owns the strings.
        services.AddSingleton<IDiscordPresenceService, DiscordPresenceService>();
        services.AddSingleton<IPlaylistThumbnailService, PlaylistThumbnailService>();
        services.AddSingleton<ISourceMetadataService, StorageMetadataService>();
        services.AddSingleton<IPlaybackMetadataService, VlcMetadataService>();
        services.AddSingleton<IMediaThumbnailService, MediaThumbnailService>();
        services.AddSingleton<ISubtitleService, SubtitleService>();
    }
}
