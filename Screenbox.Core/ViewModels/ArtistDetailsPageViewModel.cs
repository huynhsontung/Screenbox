using Screenbox.Core.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;

namespace Screenbox.Core.ViewModels;

/// <summary>
/// Represents the view model for the artist details page.
/// </summary>
public sealed partial class ArtistDetailsPageViewModel : ObservableRecipient
{
    // Snapshot built once per navigation; revisit if progressive library updates (like SongsPageViewModel) are added.
    /// <summary>
    /// Gets the albums grouped with their related media items.
    /// </summary>
    /// <value>The grouped collection of albums and associated songs.</value>
    [ObservableProperty]
    public partial IReadOnlyList<AlbumMediaGroup> GroupedAlbums { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalDuration))]
    [NotifyPropertyChangedFor(nameof(SongsCount))]
    public partial ArtistViewModel? Source { get; set; }

    [ObservableProperty]
    public partial MediaViewModel? ContextMedia { get; set; }

    public TimeSpan TotalDuration => Source != null ? GetTotalDuration(Source.RelatedSongs) : TimeSpan.Zero;

    public int SongsCount => Source?.RelatedSongs.Count ?? 0;

    private readonly LibraryContext _libraryContext;
    private readonly IMediaThumbnailService _thumbnailService;

    private List<MediaViewModel>? _itemList;

    public ArtistDetailsPageViewModel(LibraryContext libraryContext, IMediaThumbnailService thumbnailService)
    {
        _libraryContext = libraryContext;
        _thumbnailService = thumbnailService;
    }

    public void OnNavigatedTo(object? parameter)
    {
        Source = parameter switch
        {
            NavigationMetadata { Parameter: ArtistViewModel source } => source,
            ArtistViewModel source => source,
            _ => throw new ArgumentException("Navigation parameter is not an artist")
        };
    }

    async partial void OnSourceChanged(ArtistViewModel? value)
    {
        _itemList = null;
        if (value is null)
        {
            GroupedAlbums = [];
            return;
        }

        List<AlbumMediaGroup> albumGroups = value.RelatedSongs
            .OrderBy(m => m.MediaInfo.MusicProperties.TrackNumber)
            .ThenBy(m => m.Name, StringComparer.CurrentCulture)
            .GroupBy(m => m.Album ?? _libraryContext.Music.UnknownAlbum)
            .OrderByDescending(g => g.Key?.Year ?? 0)
            .Select(static g => new AlbumMediaGroup(g))
            .ToList();

        GroupedAlbums = albumGroups;

        IEnumerable<Task> loadingTasks = albumGroups
            .Where(g => g.Key is { AlbumArt: null })
            .Select(g => g.Key?.LoadAlbumArtAsync(_thumbnailService))
            .OfType<Task>();
        await Task.WhenAll(loadingTasks);
    }

    [RelayCommand]
    private void Play(MediaViewModel? media)
    {
        _itemList ??= GroupedAlbums.SelectMany<IGrouping<AlbumViewModel, MediaViewModel>, MediaViewModel>(static g => g).ToList();
        Messenger.SendQueueAndPlay(
            media ?? _itemList[0],
            _itemList,
            origin: Source is not null ? QueueOrigin.ForArtist(Source) : null);
    }

    [RelayCommand]
    private void ShuffleAndPlay()
    {
        if (Source == null || Source.RelatedSongs.Count == 0) return;
        _itemList ??= GroupedAlbums.SelectMany<IGrouping<AlbumViewModel, MediaViewModel>, MediaViewModel>(static g => g).ToList();
        Messenger.SendShuffleAndPlay(_itemList, QueueOrigin.ForArtist(Source));
    }

    private static TimeSpan GetTotalDuration(IEnumerable<MediaViewModel> items)
    {
        TimeSpan duration = TimeSpan.Zero;
        foreach (MediaViewModel item in items)
        {
            duration += item.Duration;
        }

        return duration;
    }
}
