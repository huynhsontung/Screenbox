using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;

namespace Screenbox.Core.ViewModels;

public sealed partial class SearchResultPageViewModel : ObservableRecipient
{
    public string SearchQuery { get; private set; }

    public SearchResult? SearchResult { get; private set; }

    private readonly BulkObservableCollection<ArtistViewModel> _artists = new();
    private readonly BulkObservableCollection<AlbumViewModel> _albums = new();

    public ObservableCollection<ArtistViewModel> Artists => _artists;
    public ObservableCollection<AlbumViewModel> Albums => _albums;

    [ObservableProperty] public partial IReadOnlyList<MediaViewModel> Songs { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<MediaViewModel> Videos { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<PlaylistViewModel> Playlists { get; set; } = [];

    [ObservableProperty] public partial ArtistViewModel? ContextArtist { get; set; }
    [ObservableProperty] public partial AlbumViewModel? ContextAlbum { get; set; }
    [ObservableProperty] public partial MediaViewModel? ContextMedia { get; set; }
    [ObservableProperty] public partial PlaylistViewModel? ContextPlaylist { get; set; }
    [ObservableProperty] public partial bool ShowArtists { get; set; }
    [ObservableProperty] public partial bool ShowAlbums { get; set; }
    [ObservableProperty] public partial bool ShowSongs { get; set; }
    [ObservableProperty] public partial bool ShowVideos { get; set; }
    [ObservableProperty] public partial bool ShowPlaylists { get; set; }
    [ObservableProperty] public partial bool HasMoreArtists { get; set; }
    [ObservableProperty] public partial bool HasMoreAlbums { get; set; }
    [ObservableProperty] public partial bool HasMoreSongs { get; set; }
    [ObservableProperty] public partial bool HasMoreVideos { get; set; }
    [ObservableProperty] public partial bool HasMorePlaylists { get; set; }

    /// <summary>Whether the search found nothing at all, so the page says so instead of staying blank.</summary>
    public bool HasNoResults => !(ShowArtists || ShowAlbums || ShowSongs || ShowVideos || ShowPlaylists);

    private readonly INavigationService _navigationService;

    public SearchResultPageViewModel(INavigationService navigationService)
    {
        _navigationService = navigationService;
        SearchQuery = string.Empty;
    }

    public void Load(SearchResult searchResult)
    {
        SearchResult = searchResult;
        SearchQuery = searchResult.Query;
        if (searchResult.Artists.Count > 0)
        {
            ShowArtists = true;
        }

        if (searchResult.Albums.Count > 0)
        {
            ShowAlbums = true;
        }

        if (searchResult.Songs.Count > 0)
        {
            ShowSongs = true;
            Songs = searchResult.Songs.Take(5).ToArray();
        }
        else
        {
            ShowSongs = false;
            Songs = [];
        }

        if (searchResult.Videos.Count > 0)
        {
            ShowVideos = true;
            Videos = searchResult.Videos.Take(6).ToArray();
        }
        else
        {
            ShowVideos = false;
            Videos = [];
        }

        if (searchResult.Playlists.Count > 0)
        {
            ShowPlaylists = true;
            Playlists = searchResult.Playlists.Take(6).ToArray();
        }
        else
        {
            ShowPlaylists = false;
            Playlists = [];
        }

        UpdateHasMoreProperties(searchResult);
    }

    public void UpdateGridItems(int requestedCount)
    {
        if (SearchResult == null) return;
        SyncCollection(_artists, SearchResult.Artists, requestedCount);
        SyncCollection(_albums, SearchResult.Albums, requestedCount);
        UpdateHasMoreProperties(SearchResult);
    }

    private void UpdateHasMoreProperties(SearchResult searchResult)
    {
        HasMoreArtists = Artists.Count < searchResult.Artists.Count;
        HasMoreAlbums = Albums.Count < searchResult.Albums.Count;
        HasMoreSongs = Songs.Count < searchResult.Songs.Count;
        HasMoreVideos = Videos.Count < searchResult.Videos.Count;
        HasMorePlaylists = Playlists.Count < searchResult.Playlists.Count;
    }

    [RelayCommand]
    private void Play(MediaViewModel media)
    {
        Messenger.Send(new PlayMediaMessage(media));
    }

    [RelayCommand]
    private void PlaySong(MediaViewModel media)
    {
        if (SearchResult == null) return;
        Messenger.SendQueueAndPlay(media, SearchResult.Songs, origin: QueueOrigin.ForLibraryQueue(media));
    }

    [RelayCommand(CanExecute = nameof(SearchResultPageViewModel.HasMoreArtists))]
    private void SeeAllArtists()
    {
        _navigationService.Navigate(typeof(ArtistSearchResultPageViewModel), this);
    }

    [RelayCommand(CanExecute = nameof(SearchResultPageViewModel.HasMoreAlbums))]
    private void SeeAllAlbums()
    {
        _navigationService.Navigate(typeof(AlbumSearchResultPageViewModel), this);
    }

    [RelayCommand(CanExecute = nameof(SearchResultPageViewModel.HasMoreSongs))]
    private void SeeAllSongs()
    {
        _navigationService.Navigate(typeof(SongSearchResultPageViewModel), this);
    }

    [RelayCommand(CanExecute = nameof(SearchResultPageViewModel.HasMoreVideos))]
    private void SeeAllVideos()
    {
        _navigationService.Navigate(typeof(VideoSearchResultPageViewModel), this);
    }

    [RelayCommand(CanExecute = nameof(HasMorePlaylists))]
    private void SeeAllPlaylists()
    {
        _navigationService.Navigate(typeof(PlaylistSearchResultPageViewModel), this);
    }

    private static void SyncCollection<T>(BulkObservableCollection<T> target, IReadOnlyList<T> source, int desiredCount)
    {
        desiredCount = Math.Min(desiredCount, source.Count);
        if (desiredCount <= 0)
        {
            target.Clear();
            return;
        }

        if (target.Count == 0)
        {
            target.AddRange(source.Take(desiredCount));
            return;
        }

        if (target.Count > desiredCount)
        {
            using (target.DeferNotifications())
            {
                int countToRemove = target.Count - desiredCount;
                for (int i = 0; i < countToRemove; i++)
                {
                    target.RemoveAt(target.Count - 1);
                }
            }
        }
        else if (target.Count < desiredCount)
        {
            target.AddRange(source.Skip(target.Count).Take(desiredCount - target.Count));
        }
    }
}
