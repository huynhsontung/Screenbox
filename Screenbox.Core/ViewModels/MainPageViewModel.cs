using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Core.ViewModels;

public sealed partial class MainPageViewModel : ObservableRecipient,
    IRecipient<PropertyChangedMessage<PlayerVisibilityState>>,
    IRecipient<NavigationViewDisplayModeRequestMessage>,
    IRecipient<CriticalErrorMessage>,
    IRecipient<SettingChangedMessage<GeneralSettingsContext, bool>>
{
    private const int TriggerSeekMultiplier = 4;
    private const int VolumeAdjustmentStep = 2;

    [ObservableProperty] public partial bool PlayerVisible { get; set; }
    [ObservableProperty] public partial bool ShouldUseMargin { get; set; }
    [ObservableProperty] public partial bool IsPaneOpen { get; set; }
    [ObservableProperty] public partial string SearchQuery { get; set; }
    [ObservableProperty] public partial string CriticalErrorMessage { get; set; }
    [ObservableProperty] public partial bool HasCriticalError { get; set; }

    /// <summary>Gets whether the Background glow setting is on, following it while the app is open.</summary>
    [ObservableProperty] public partial bool IsBackgroundGlowEnabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedRecipients]
    public partial NavigationViewDisplayMode NavigationViewDisplayMode { get; set; }

    private readonly PlayerSettingsContext _playerSettings;
    private readonly GeneralSettingsContext _generalSettings;
    private readonly ISearchService _searchService;
    private readonly INavigationService _navigationService;
    private readonly ILibraryCoordinator _libraryCoordinator;
    private readonly PlaylistsContext _playlistsContext;
    private readonly IPlaylistService _playlistService;
    private readonly IRecentMediaCoordinator _recentMediaCoordinator;
    private readonly ILogger<MainPageViewModel> _logger;

    /// <summary>
    /// Gets the collection of search suggestions for the current search query.
    /// </summary>
    /// <value>
    /// A collection of <see cref="SearchSuggestion"/> objects representing suggestions for the search box.
    /// </value>
    public ObservableCollection<SearchSuggestion> SearchSuggestions { get; }

    public MainPageViewModel(PlayerSettingsContext playerSettings, GeneralSettingsContext generalSettings, ISearchService searchService, INavigationService navigationService,
        LibraryContext libraryContext, ILibraryCoordinator libraryCoordinator,
        PlaylistsContext playlistsContext, IPlaylistService playlistService,
        IRecentMediaCoordinator recentMediaCoordinator,
        ILogger<MainPageViewModel> logger)
    {
        _playerSettings = playerSettings;
        _generalSettings = generalSettings;
        _searchService = searchService;
        _navigationService = navigationService;
        _libraryCoordinator = libraryCoordinator;
        _playlistsContext = playlistsContext;
        _playlistService = playlistService;
        _recentMediaCoordinator = recentMediaCoordinator;
        _logger = logger;
        SearchQuery = string.Empty;
        CriticalErrorMessage = string.Empty;
        SearchSuggestions = new ObservableCollection<SearchSuggestion>();
        IsBackgroundGlowEnabled = generalSettings.BackgroundGlow;

        Messenger.Register<PropertyChangedMessage<PlayerVisibilityState>>(this);
        Messenger.Register<NavigationViewDisplayModeRequestMessage>(this);
        Messenger.Register<CriticalErrorMessage>(this);
        Messenger.Register<SettingChangedMessage<GeneralSettingsContext, bool>>(this);
    }

    public void Receive(SettingChangedMessage<GeneralSettingsContext, bool> message)
    {
        if (message.PropertyName == nameof(GeneralSettingsContext.BackgroundGlow))
        {
            IsBackgroundGlowEnabled = message.NewValue;
        }
    }

    public void Receive(CriticalErrorMessage message)
    {
        HasCriticalError = true;
        CriticalErrorMessage = message.Message;
    }

    public void Receive(PropertyChangedMessage<PlayerVisibilityState> message)
    {
        PlayerVisible = message.NewValue == PlayerVisibilityState.Visible;
        ShouldUseMargin = message.NewValue != PlayerVisibilityState.Hidden;
    }

    public void Receive(NavigationViewDisplayModeRequestMessage message)
    {
        message.Reply(NavigationViewDisplayMode);
    }

    public bool TryGetPageTypeFromParameter(object? parameter, out Type pageType)
    {
        pageType = typeof(object);
        return parameter is NavigationMetadata metadata &&
               _navigationService.TryGetPageType(metadata.RootViewModelType, out pageType);
    }

    /// <summary>
    /// Interprets supported gamepad input and executes the corresponding playback command.
    /// </summary>
    /// <remarks>
    /// The following gamepad keys are handled:
    /// <list type="bullet">
    /// <item><description><see cref="VirtualKey.GamepadRightThumbstickLeft"/> and <see cref="VirtualKey.GamepadLeftShoulder"/>: Rewind the playback by the configured rewind step.</description></item>
    /// <item><description><see cref="VirtualKey.GamepadRightThumbstickRight"/> and <see cref="VirtualKey.GamepadRightShoulder"/>: Fast forward the playback by the configured fast forward step.</description></item>
    /// <item><description><see cref="VirtualKey.GamepadLeftTrigger"/> when <see cref="PlayerVisible"/>: Rewind the playback by the configured rewind step multiplied by the trigger seek multiplier (<c>4×</c>).</description></item>
    /// <item><description><see cref="VirtualKey.GamepadRightTrigger"/> when <see cref="PlayerVisible"/>: Fast forward the playback by the configured fast forward step multiplied by the trigger seek multiplier (<c>4×</c>).</description></item>
    /// <item><description><see cref="VirtualKey.GamepadRightThumbstickUp"/>: Increase the volume by <c>2</c>.</description></item>
    /// <item><description><see cref="VirtualKey.GamepadRightThumbstickDown"/>: Decrease the volume by <c>2</c>.</description></item>
    /// <item><description><see cref="VirtualKey.GamepadX"/>: Toggle play/pause.</description></item>
    /// <item><description><see cref="VirtualKey.GamepadView"/> when <see cref="PlayerVisible"/> or <see cref="NavigationViewDisplayMode"/> is <see cref="NavigationViewDisplayMode.Expanded"/>: Toggle player visibility.</description></item>
    /// </list>
    /// The default seek intervals are based on the configured <see cref="PlayerSettingsContext.RewindStep"/>
    /// and <see cref="PlayerSettingsContext.FastForwardStep"/> values.
    /// </remarks>
    /// <param name="key">The virtual key that was pressed.</param>
    public void HandleGamepadKey(VirtualKey key)
    {
        QueueSession queue = Messenger.Send(new QueueRequestMessage());
        if (queue.IsEmpty) return;

        int rewindStep = _playerSettings.RewindStep;
        int fastForwardStep = _playerSettings.FastForwardStep;

        switch (key)
        {
            case VirtualKey.GamepadRightThumbstickLeft:
            case VirtualKey.GamepadLeftShoulder:
                Messenger.SendSeekWithStatus(TimeSpan.FromSeconds(-rewindStep));
                break;
            case VirtualKey.GamepadRightThumbstickRight:
            case VirtualKey.GamepadRightShoulder:
                Messenger.SendSeekWithStatus(TimeSpan.FromSeconds(fastForwardStep));
                break;
            case VirtualKey.GamepadLeftTrigger when PlayerVisible:
                Messenger.SendSeekWithStatus(TimeSpan.FromSeconds(-rewindStep * TriggerSeekMultiplier));
                break;
            case VirtualKey.GamepadRightTrigger when PlayerVisible:
                Messenger.SendSeekWithStatus(TimeSpan.FromSeconds(fastForwardStep * TriggerSeekMultiplier));
                break;
            case VirtualKey.GamepadRightThumbstickUp:
                int volumeUp = Messenger.Send(new ChangeVolumeRequestMessage(VolumeAdjustmentStep, true));
                Messenger.Send(new PlayerOsdUpdateMessage(PlaybackCommandKind.Volume, value: volumeUp).ShowBadge().ShowMessage());
                break;
            case VirtualKey.GamepadRightThumbstickDown:
                int volumeDown = Messenger.Send(new ChangeVolumeRequestMessage(-VolumeAdjustmentStep, true));
                Messenger.Send(new PlayerOsdUpdateMessage(PlaybackCommandKind.Volume, value: volumeDown).ShowBadge().ShowMessage());
                break;
            case VirtualKey.GamepadX:
                Messenger.Send(new TogglePlayPauseMessage(true));
                break;
            case VirtualKey.GamepadView when PlayerVisible || NavigationViewDisplayMode == NavigationViewDisplayMode.Expanded:
                Messenger.Send(new TogglePlayerVisibilityMessage());
                break;
            default:
                return;
        }
    }

    public void OnDrop(DataPackageView data)
    {
        Messenger.Send(new DragDropMessage(data));
    }

    /// <summary>
    /// Updates the <see cref="SearchSuggestions"/> collection based on the specified
    /// search query text.
    /// </summary>
    /// <param name="text">A search query string used to filter suggestions.</param>
    public void UpdateSearchSuggestions(string text)
    {
        IReadOnlyList<SearchSuggestion> suggestions = _searchService.GetSuggestions(text);

        // Special case: prevent AutoSuggestBox suggestion list animations when there are no results.
        for (int i = 0; i < suggestions.Count; i++)
        {
            SearchSuggestion newItem = suggestions[i];
            if (i < SearchSuggestions.Count)
            {
                SearchSuggestion oldItem = SearchSuggestions[i];
                if (!Equals(oldItem, newItem))
                {
                    SearchSuggestions[i] = newItem;
                }
            }
            else
            {
                SearchSuggestions.Add(newItem);
            }
        }

        for (int i = SearchSuggestions.Count - 1; i >= suggestions.Count; i--)
        {
            SearchSuggestions.RemoveAt(i);
        }
    }

    /// <summary>
    /// Clears the <see cref="SearchSuggestions"/> collection.
    /// </summary>
    public void ClearSearchSuggestions()
    {
        SearchSuggestions.Clear();
    }

    public void SubmitSearch(string queryText)
    {
        string searchQuery = queryText.Trim();
        if (searchQuery.Length > 0)
        {
            SearchResult result = _searchService.SearchLocalLibrary(searchQuery);
            _navigationService.Navigate(typeof(SearchResultPageViewModel), result);
        }
    }

    public void SelectSuggestion(SearchSuggestion chosenSuggestion)
    {
        if (chosenSuggestion.Data is null) return;

        switch (chosenSuggestion.Data)
        {
            case MediaViewModel media:
                Messenger.Send(new PlayMediaMessage(media));
                break;
            case AlbumViewModel album:
                _navigationService.Navigate(typeof(AlbumDetailsPageViewModel), album);
                break;
            case ArtistViewModel artist:
                _navigationService.Navigate(typeof(ArtistDetailsPageViewModel), artist);
                break;
            case PlaylistViewModel playlist:
                _navigationService.Navigate(typeof(PlaylistDetailsPageViewModel), playlist);
                break;
        }
    }

    public async Task FetchLibraries()
    {
        try
        {
            await _libraryCoordinator.EnsureWatchingAsync();
        }
        catch (Exception)
        {
            // pass
        }

        try
        {
            await Task.WhenAll(
                FetchMusicLibraryAsync(),
                FetchVideosLibraryAsync(),
                FetchPlaylistsAsync());

            // Fetch playlists again to ensure items are updated after libraries are fetched
            // This is necessary because playlist items may reference media that is not yet loaded in the library context
            // Fetching library may take too long so we can't wait for it to finish before fetching playlists
            await FetchPlaylistsAsync();

            // Replace placeholder album/artist/playlist items now that both libraries and playlists are loaded
            await _recentMediaCoordinator.LoadAsync(forceReload: true);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to fetch startup libraries.");
        }
    }

    private async Task FetchMusicLibraryAsync()
    {
        try
        {
            await _libraryCoordinator.FetchMusicAsync();
        }
        catch (UnauthorizedAccessException)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.MusicLibraryAccessDenied));
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.None, message: e.Message));
            _logger.LogError(e, "Failed to fetch the music library.");
        }
    }

    private async Task FetchVideosLibraryAsync()
    {
        try
        {
            await _libraryCoordinator.FetchVideosAsync();
        }
        catch (UnauthorizedAccessException)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.VideosLibraryAccessDenied));
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.None, message: e.Message));
            _logger.LogError(e, "Failed to fetch the videos library.");
        }
    }

    /// <summary>
    /// Fetches playlists from storage and populates the PlaylistsContext.
    /// </summary>
    private async Task FetchPlaylistsAsync()
    {
        try
        {
            var loaded = await _playlistService.ListPlaylistsAsync();
            _playlistsContext.Playlists.Clear();
            foreach (var p in loaded)
            {
                var playlist = Ioc.Default.GetRequiredService<PlaylistViewModel>();
                try
                {
                    playlist.Load(p);
                    _playlistsContext.Playlists.Add(playlist);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Failed to load playlist '{PlaylistId}'.", p.Id);
                }
            }
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.None, message: e.Message));
            _logger.LogError(e, "Failed to fetch playlists.");
        }
    }
}
