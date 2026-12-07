using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Windows.Devices.Enumeration;
using Windows.Storage;
using Windows.Storage.Search;
using Windows.System;

namespace Screenbox.Core.Coordinators;

/// <summary>
/// Stateful coordinator that owns library watchers/timers and invokes <see cref="ILibraryService"/> operations.
/// </summary>
public sealed partial class LibraryCoordinator : ILibraryCoordinator,
    IRecipient<SettingChangedMessage<LibrarySettingsContext, bool>>,
    IRecipient<FolderTitleChangedMessage>
{
    private readonly LibraryContext _context;
    private readonly ILibraryService _libraryService;
    private readonly LibrarySettingsContext _librarySettings;
    private readonly ILogger<LibraryCoordinator> _logger;
    private readonly IDatabaseService _database;
    private readonly MediaViewModelFactory _mediaFactory;

    private readonly DispatcherQueueTimer _musicRefreshTimer;
    private readonly DispatcherQueueTimer _videosRefreshTimer;
    private readonly DispatcherQueueTimer _storageDeviceRefreshTimer;

    private readonly DeviceWatcher? _portableStorageDeviceWatcher;

    private StorageFileQueryResult? _musicQuery;
    private StorageFileQueryResult? _videosQuery;
    private CancellationTokenSource? _musicFetchCts;
    private CancellationTokenSource? _videosFetchCts;

    private bool UseIndexer => _librarySettings.UseIndexer;
    private bool SearchRemovableStorage => _librarySettings.SearchRemovableStorage && SystemInformation.IsXbox;

    public LibraryCoordinator(
        LibraryContext context,
        ILibraryService libraryService,
        LibrarySettingsContext librarySettings,
        IDatabaseService database,
        MediaViewModelFactory mediaFactory,
        ILogger<LibraryCoordinator> logger)
    {
        _database = database;
        _mediaFactory = mediaFactory;
        _context = context;
        _libraryService = libraryService;
        _librarySettings = librarySettings;
        _logger = logger;

        DispatcherQueue dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _musicRefreshTimer = dispatcherQueue.CreateTimer();
        _videosRefreshTimer = dispatcherQueue.CreateTimer();
        _storageDeviceRefreshTimer = dispatcherQueue.CreateTimer();

        WeakReferenceMessenger.Default.Register<SettingChangedMessage<LibrarySettingsContext, bool>>(this);
        WeakReferenceMessenger.Default.Register<FolderTitleChangedMessage>(this);

        if (SystemInformation.IsXbox)
        {
            _portableStorageDeviceWatcher = DeviceInformation.CreateWatcher(DeviceClass.PortableStorageDevice);
            _portableStorageDeviceWatcher.Removed += OnPortableStorageDeviceChanged;
            _portableStorageDeviceWatcher.Updated += OnPortableStorageDeviceChanged;
        }
    }

    /// <summary>Renames the videos under a folder whose custom title changed, so every screen shows the new name now.</summary>
    public void Receive(FolderTitleChangedMessage message)
    {
        Dictionary<string, string> titles = new(_context.FolderTitles, StringComparer.OrdinalIgnoreCase);
        if (message.Title is null) titles.Remove(message.Path);
        else titles[message.Path] = message.Title;
        _context.FolderTitles = titles;

        string prefix = message.Path.TrimEnd('\\') + '\\';
        foreach (MediaViewModel media in _context.Videos.Videos.Where(media =>
                     media.Location.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            _mediaFactory.Describe(media);
        }
    }

    // Read before the videos are listed, so their names use the user's titles from the start.
    private async Task LoadFolderTitlesAsync()
    {
        try
        {
            Dictionary<string, string> titles = new(StringComparer.OrdinalIgnoreCase);
            foreach (FolderMetadataDto folder in await _database.ListFolderMetadataAsync())
            {
                if (!string.IsNullOrWhiteSpace(folder.CustomTitle)) titles[folder.Path] = folder.CustomTitle;
            }

            _context.FolderTitles = titles;
        }
        catch (Exception e)
        {
            // Without the titles, shows are named by their folders, which is still not a file name.
            _logger.LogWarning(e, "Could not read custom folder titles.");
        }
    }

    public async void Receive(SettingChangedMessage<LibrarySettingsContext, bool> message)
    {
        if (message.PropertyName is nameof(LibrarySettingsContext.UseIndexer) or nameof(LibrarySettingsContext.SearchRemovableStorage))
        {
            try
            {
                await RefreshWatchersAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to refresh library watchers after setting change.");
            }
        }
    }

    /// <inheritdoc/>
    public async Task EnsureWatchingAsync()
    {
        await EnsureWatchingMusicAsync();
        await EnsureWatchingVideosAsync();

        if (SearchRemovableStorage)
        {
            StartPortableStorageDeviceWatcher();
        }
    }

    /// <inheritdoc/>
    public async Task RefreshWatchersAsync()
    {
        StopWatching();
        await EnsureWatchingAsync();
    }

    /// <inheritdoc/>
    public async Task FetchMusicAsync(bool useCache = true)
    {
        if (_context.MusicStorageLibrary is null || _musicQuery is null) return;
        _musicFetchCts?.Cancel();
        using CancellationTokenSource cts = new();
        _musicFetchCts = cts;
        _context.IsLoadingMusic = true;
        try
        {
            var progress = new Progress<MusicLibrary>(report =>
            {
                _context.Music = report;
            });
            var result = await _libraryService.FetchMusicAsync(_context.MusicStorageLibrary, _musicQuery, useCache, cts.Token, progress);
            _context.IsLoadingMusic = false;
            _context.Music = result;
        }
        catch (OperationCanceledException)
        {
            // ignored
        }
        finally
        {
            if (!cts.Token.IsCancellationRequested)
            {
                _context.IsLoadingMusic = false;
            }

            _musicFetchCts = null;
        }
    }

    /// <inheritdoc/>
    public async Task FetchVideosAsync(bool useCache = true)
    {
        if (_context.VideosStorageLibrary is null || _videosQuery is null) return;
        _videosFetchCts?.Cancel();
        using CancellationTokenSource cts = new();
        _videosFetchCts = cts;
        _context.IsLoadingVideos = true;
        try
        {
            await LoadFolderTitlesAsync();
            var progress = new Progress<VideosLibrary>(report =>
            {
                _context.Videos = report;
            });
            var result = await _libraryService.FetchVideosAsync(_context.VideosStorageLibrary, _videosQuery, useCache, cts.Token, progress);
            _context.IsLoadingVideos = false;
            _context.Videos = result;
        }
        catch (OperationCanceledException)
        {
            // ignored
        }
        finally
        {
            if (!cts.Token.IsCancellationRequested)
            {
                _context.IsLoadingVideos = false;
            }

            _videosFetchCts = null;
        }
    }

    public void Dispose()
    {
        StopWatching();

        if (_portableStorageDeviceWatcher is not null)
        {
            _portableStorageDeviceWatcher.Removed -= OnPortableStorageDeviceChanged;
            _portableStorageDeviceWatcher.Updated -= OnPortableStorageDeviceChanged;
        }
    }

    private void StopWatching()
    {
        if (_musicQuery is not null)
        {
            _musicQuery.ContentsChanged -= OnMusicQueryContentsChanged;
            _musicQuery = null;
        }

        if (_videosQuery is not null)
        {
            _videosQuery.ContentsChanged -= OnVideosQueryContentsChanged;
            _videosQuery = null;
        }

        if (_portableStorageDeviceWatcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
        {
            _portableStorageDeviceWatcher.Stop();
        }

        _musicRefreshTimer.Stop();
        _videosRefreshTimer.Stop();
        _storageDeviceRefreshTimer.Stop();
    }

    private async Task EnsureWatchingMusicAsync()
    {
        if (_context.MusicStorageLibrary is null)
        {
            _context.MusicStorageLibrary = await _libraryService.InitializeMusicLibraryAsync();
        }

        if (_musicQuery is not null && ShouldUpdateQuery(_musicQuery, UseIndexer))
        {
            _musicQuery.ContentsChanged -= OnMusicQueryContentsChanged;
            _musicQuery = null;
        }

        var hasAccess = true;
        if (SystemInformation.IsKnownFolderRequestAccessSupported)
        {
            var result = await KnownFolders.RequestAccessAsync(KnownFolderId.MusicLibrary);
            hasAccess = result == KnownFoldersAccessStatus.Allowed ||
                        (SystemInformation.IsKnownFolderAllowedPerAppFolderSupported &&
                         result == KnownFoldersAccessStatus.AllowedPerAppFolder);
        }

        if (_musicQuery is null && hasAccess)
        {
            _musicQuery = _libraryService.CreateMusicLibraryQuery(UseIndexer);
            _musicQuery.ContentsChanged += OnMusicQueryContentsChanged;
        }
    }

    private async Task EnsureWatchingVideosAsync()
    {
        if (_context.VideosStorageLibrary is null)
        {
            _context.VideosStorageLibrary = await _libraryService.InitializeVideosLibraryAsync();
        }

        if (_videosQuery is not null && ShouldUpdateQuery(_videosQuery, UseIndexer))
        {
            _videosQuery.ContentsChanged -= OnVideosQueryContentsChanged;
            _videosQuery = null;
        }

        var hasAccess = true;
        if (SystemInformation.IsKnownFolderRequestAccessSupported)
        {
            var result = await KnownFolders.RequestAccessAsync(KnownFolderId.VideosLibrary);
            hasAccess = result == KnownFoldersAccessStatus.Allowed ||
                        (SystemInformation.IsKnownFolderAllowedPerAppFolderSupported &&
                         result == KnownFoldersAccessStatus.AllowedPerAppFolder);
        }

        if (_videosQuery is null && hasAccess)
        {
            _videosQuery = _libraryService.CreateVideosLibraryQuery(UseIndexer);
            _videosQuery.ContentsChanged += OnVideosQueryContentsChanged;
        }
    }

    private void OnMusicQueryContentsChanged(object sender, object args)
    {
        async void FetchAction()
        {
            try
            {
                await FetchMusicAsync();
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to refresh the music library after a contents change notification.");
            }
        }

        _musicRefreshTimer.Debounce(FetchAction, TimeSpan.FromMilliseconds(1000));
    }

    private void OnVideosQueryContentsChanged(object sender, object args)
    {
        async void FetchAction()
        {
            try
            {
                await FetchVideosAsync();
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to refresh the videos library after a contents change notification.");
            }
        }

        _videosRefreshTimer.Debounce(FetchAction, TimeSpan.FromMilliseconds(1000));
    }

    private void OnPortableStorageDeviceChanged(DeviceWatcher sender, DeviceInformationUpdate args)
    {
        if (!SearchRemovableStorage) return;

        async void FetchAction()
        {
            try
            {
                await FetchVideosAsync();
                await FetchMusicAsync();
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to refresh libraries after a portable storage device change.");
            }
        }

        _storageDeviceRefreshTimer.Debounce(FetchAction, TimeSpan.FromMilliseconds(1000));
    }

    private void StartPortableStorageDeviceWatcher()
    {
        if (_portableStorageDeviceWatcher?.Status is DeviceWatcherStatus.Created or DeviceWatcherStatus.Stopped)
        {
            _portableStorageDeviceWatcher.Start();
        }
    }

    private static bool ShouldUpdateQuery(IStorageQueryResultBase query, bool useIndexer)
    {
        QueryOptions options = query.GetCurrentQueryOptions();
        bool agree1 = !useIndexer && options.IndexerOption == IndexerOption.DoNotUseIndexer;
        bool agree2 = useIndexer && options.IndexerOption != IndexerOption.DoNotUseIndexer;
        return !agree1 && !agree2;
    }
}
