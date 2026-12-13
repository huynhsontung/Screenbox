using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Core.ViewModels;

public sealed partial class CommonViewModel : ObservableRecipient,
    IRecipient<SettingChangedMessage<PlayerSettingsContext, bool>>,
    IRecipient<TenFootModeChangedMessage>,
    IRecipient<PropertyChangedMessage<NavigationViewDisplayMode>>,
    IRecipient<PropertyChangedMessage<PlayerVisibilityState>>
{
    public Dictionary<Type, string> NavigationStates { get; }

    public bool IsAdvancedModeEnabled => _playerSettings.AdvancedMode;

    [ObservableProperty] public partial bool IsTenFootEnabled { get; set; }
    [ObservableProperty] public partial NavigationViewDisplayMode NavigationViewDisplayMode { get; set; }
    [ObservableProperty] public partial Thickness EffectiveContentPagePadding { get; set; }
    [ObservableProperty] public partial Thickness EffectiveGridViewPagePadding { get; set; }
    [ObservableProperty] public partial Thickness EffectiveHeaderNavViewMargin { get; set; }
    [ObservableProperty] public partial Thickness MainContentGridPadding { get; set; }
    [ObservableProperty] public partial Style? GridViewItemContainerStyle { get; set; }
    [ObservableProperty] public partial Style? MediaListViewStyle { get; set; }
    [ObservableProperty] public partial Thickness ScrollBarMargin { get; set; }
    [ObservableProperty] public partial Thickness FooterBottomPaddingMargin { get; set; }
    [ObservableProperty] public partial double FooterBottomPaddingHeight { get; set; }

    private readonly INavigationService _navigationService;
    private readonly IInAppPickerService _inAppPickerService;
    private readonly MediaViewModelFactory _mediaFactory;
    private readonly PlayerSettingsContext _playerSettings;
    private readonly GeneralSettingsContext _generalSettings;
    private readonly IQueueService _queueService;
    private readonly PlaylistsContext _playlistsContext;
    private readonly Dictionary<string, object> _pageStates;
    private PlayerVisibilityState _playerVisibilityState = PlayerVisibilityState.Hidden;

    public CommonViewModel(INavigationService navigationService,
        IInAppPickerService inAppPickerService,
        MediaViewModelFactory mediaFactory,
        PlayerSettingsContext playerSettings,
        GeneralSettingsContext generalSettings,
        IQueueService queueService,
        PlaylistsContext playlistsContext)
    {
        _navigationService = navigationService;
        _inAppPickerService = inAppPickerService;
        _mediaFactory = mediaFactory;
        _playerSettings = playerSettings;
        _generalSettings = generalSettings;
        _queueService = queueService;
        _playlistsContext = playlistsContext;

        var displayModeRequest = Messenger.Send<NavigationViewDisplayModeRequestMessage>();
        NavigationViewDisplayMode = displayModeRequest.HasReceivedResponse
            ? displayModeRequest.Response
            : NavigationViewDisplayMode.Expanded;
        IsTenFootEnabled = _generalSettings.UseTenFootUi;
        UpdateLayoutMetrics();
        UpdateFooterMetrics();

        NavigationStates = new Dictionary<Type, string>();
        _pageStates = new Dictionary<string, object>();

        Messenger.Register<SettingChangedMessage<PlayerSettingsContext, bool>>(this);
        Messenger.Register<TenFootModeChangedMessage>(this);
        Messenger.Register<PropertyChangedMessage<NavigationViewDisplayMode>>(this);
        Messenger.Register<PropertyChangedMessage<PlayerVisibilityState>>(this);
    }

    public void Receive(SettingChangedMessage<PlayerSettingsContext, bool> message)
    {
        if (message.PropertyName == nameof(PlayerSettingsContext.AdvancedMode))
        {
            OnPropertyChanged(nameof(IsAdvancedModeEnabled));
        }
    }

    public void Receive(TenFootModeChangedMessage message)
    {
        IsTenFootEnabled = message.IsTenFootEnabled;
    }

    public void Receive(PropertyChangedMessage<NavigationViewDisplayMode> message)
    {
        this.NavigationViewDisplayMode = message.NewValue;
    }

    public void Receive(PropertyChangedMessage<PlayerVisibilityState> message)
    {
        _playerVisibilityState = message.NewValue;
        UpdateFooterMetrics();
    }

    partial void OnIsTenFootEnabledChanged(bool value)
    {
        UpdateLayoutMetrics();
        UpdateFooterMetrics();
    }

    partial void OnNavigationViewDisplayModeChanged(NavigationViewDisplayMode value)
    {
        UpdateLayoutMetrics();
    }

    private void UpdateLayoutMetrics()
    {
        bool isMinimal = NavigationViewDisplayMode == NavigationViewDisplayMode.Minimal;
        EffectiveContentPagePadding = TenFootLayoutMetrics.GetContentPagePadding(IsTenFootEnabled, isMinimal);
        EffectiveGridViewPagePadding = TenFootLayoutMetrics.GetGridViewPagePadding(IsTenFootEnabled, isMinimal);
        EffectiveHeaderNavViewMargin = TenFootLayoutMetrics.GetHeaderNavViewMargin(IsTenFootEnabled, isMinimal);
        MainContentGridPadding = TenFootLayoutMetrics.GetMainContentGridPadding(IsTenFootEnabled);
        GridViewItemContainerStyle = GetAppResourceOrFallback<Style?>(
            IsTenFootEnabled ? "TenFootGridViewItemMediaCardStyle" : "GridViewItemMediaCardStyle",
            null);
        MediaListViewStyle = GetAppResourceOrFallback<Style?>(
            IsTenFootEnabled ? "TenFootMediaListViewStyle" : "MediaListViewStyle",
            null);
    }

    private void UpdateFooterMetrics()
    {
        if (_playerVisibilityState == PlayerVisibilityState.Hidden)
        {
            ScrollBarMargin = new Thickness(0);
            FooterBottomPaddingMargin = new Thickness(0);
            FooterBottomPaddingHeight = 0;
            return;
        }

        if (IsTenFootEnabled)
        {
            ScrollBarMargin = GetAppResourceOrFallback("TvSafeContentScrollBarMargin", TenFootLayoutMetrics.TvSafeScrollBarMargin);
            FooterBottomPaddingMargin = GetAppResourceOrFallback("TvSafeContentBottomMargin", TenFootLayoutMetrics.TvSafeBottomMargin);
            FooterBottomPaddingHeight = GetAppResourceOrFallback("TvSafeContentBottomPaddingHeight", TenFootLayoutMetrics.TvSafeBottomPaddingHeight);
        }
        else
        {
            ScrollBarMargin = GetAppResourceOrFallback("ContentPageScrollBarMargin", TenFootLayoutMetrics.DesktopScrollBarMargin);
            FooterBottomPaddingMargin = GetAppResourceOrFallback("ContentPageBottomMargin", TenFootLayoutMetrics.DesktopBottomMargin);
            FooterBottomPaddingHeight = GetAppResourceOrFallback("ContentPageBottomPaddingHeight", TenFootLayoutMetrics.DesktopBottomPaddingHeight);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static T GetAppResourceOrFallback<T>(string key, T fallback)
    {
        try
        {
            if (Application.Current?.Resources?.TryGetValue(key, out object? value) == true && value is T typed)
            {
                return typed;
            }
        }
        catch (Exception)
        {
            // Headless unit test environment without WinUI Application instance
        }

        return fallback;
    }

    public void SavePageState(object state, string pageTypeName, int backStackDepth)
    {
        _pageStates[pageTypeName + backStackDepth] = state;
    }

    public bool TryGetPageState(string pageTypeName, int backStackDepth, out object? state)
    {
        return _pageStates.TryGetValue(pageTypeName + backStackDepth, out state);
    }

    [RelayCommand]
    private void PlayNext(object? item)
    {
        if (TryGetMedia(item) is { } media)
        {
            Messenger.SendPlayNext(media);
        }
    }

    [RelayCommand]
    private void AddToQueue(object? item)
    {
        if (TryGetMedia(item) is { } media)
        {
            Messenger.SendAddToQueue(media);
        }
    }

    private static MediaViewModel? TryGetMedia(object? item) => item switch
    {
        MediaViewModel media => media,
        IMediaContainer container => container.Media,
        _ => null
    };

    [RelayCommand]
    private void OpenAlbum(AlbumViewModel? album)
    {
        if (album == null) return;
        _navigationService.Navigate(typeof(AlbumDetailsPageViewModel),
            new NavigationMetadata(typeof(MusicPageViewModel), album));
    }

    [RelayCommand]
    private void OpenArtist(ArtistViewModel? artist)
    {
        if (artist == null) return;
        _navigationService.Navigate(typeof(ArtistDetailsPageViewModel),
            new NavigationMetadata(typeof(MusicPageViewModel), artist));
    }

    [RelayCommand]
    private void OpenPlaylist(PlaylistViewModel? playlist)
    {
        if (playlist == null) return;
        _navigationService.Navigate(typeof(PlaylistDetailsPageViewModel),
            new NavigationMetadata(typeof(PlaylistsPageViewModel), playlist));
    }

    /// <summary>
    /// Opens a file picker for the user to select one or more media files to play.
    /// </summary>
    [RelayCommand]
    private async Task OpenFilesAsync()
    {
        try
        {
            InAppPickerResult? result = await _inAppPickerService.PickMultipleFilesAsync();
            if (result is null || !result.HasItems) return;

            var extraMedia = new List<MediaViewModel>(result.MediaItems.Count + result.NetworkEntries.Count);
            extraMedia.AddRange(result.MediaItems);
            foreach (BrowseEntry entry in result.NetworkEntries)
            {
                if (entry.File is not null)
                {
                    extraMedia.Add(_mediaFactory.GetOrCreate(entry.File));
                }
                else if (entry.Uri is not null)
                {
                    MediaViewModel vm = _mediaFactory.GetOrCreate(entry.Uri);
                    if (!string.IsNullOrWhiteSpace(entry.Name))
                    {
                        vm.Name = entry.Name;
                    }

                    extraMedia.Add(vm);
                }
            }

            if (result.Files.Count > 0 && extraMedia.Count == 0)
            {
                await Messenger.PlayFilesAsync(result.Files, _queueService, _generalSettings.EnqueueAllFilesInFolder);
                return;
            }

            if (result.Files.Count == 0 && extraMedia.Count == 1)
            {
                QueueSession singleSession = await _queueService.ParseQueueAsync(extraMedia[0]);
                Messenger.Send(new SetQueueMessage(singleSession, shouldPlay: true));
                return;
            }

            var queueItems = new List<QueueItemViewModel>();
            if (result.Files.Count > 0)
            {
                QueueSession? filesSession = await _queueService.TryCreateQueueAsync(result.Files);
                if (filesSession is not null)
                {
                    queueItems.AddRange(filesSession.Items);
                }
            }

            foreach (MediaViewModel media in extraMedia)
            {
                QueueSession parsed = await _queueService.ParseQueueAsync(media);
                queueItems.AddRange(parsed.Items);
            }

            if (queueItems.Count > 0)
            {
                Messenger.Send(new SetQueueMessage(new QueueSession(0, queueItems), shouldPlay: true));
            }
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.FileOpenFailed, message: e.Message));
        }
    }

}
