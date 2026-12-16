using Screenbox.Core.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;

namespace Screenbox.Core.ViewModels;

public sealed partial class AlbumDetailsPageViewModel : ObservableRecipient
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Year))]
    [NotifyPropertyChangedFor(nameof(SongsCount))]
    [NotifyPropertyChangedFor(nameof(TotalDuration))]
    public partial AlbumViewModel? Source { get; set; }

    [ObservableProperty]
    public partial MediaViewModel? ContextMedia { get; set; }

    public uint? Year => Source?.Year;

    public int SongsCount => Source?.RelatedSongs.Count ?? 0;

    public TimeSpan TotalDuration => Source != null ? GetTotalDuration(Source.RelatedSongs) : TimeSpan.Zero;

    // Snapshot built once per navigation; revisit if progressive library updates (like SongsPageViewModel) are added.
    [ObservableProperty]
    public partial IReadOnlyList<MediaViewModel> SortedItems { get; set; } = [];

    private readonly IMediaThumbnailService _thumbnailService;

    public AlbumDetailsPageViewModel(IMediaThumbnailService thumbnailService)
    {
        _thumbnailService = thumbnailService;
    }

    public void OnNavigatedTo(object? parameter)
    {
        Source = parameter switch
        {
            NavigationMetadata { Parameter: AlbumViewModel source } => source,
            AlbumViewModel source => source,
            _ => throw new ArgumentException("Navigation parameter is not an album")
        };
    }

    async partial void OnSourceChanged(AlbumViewModel? value)
    {
        if (value == null)
        {
            SortedItems = [];
            return;
        }

        value.UpdateProperties();

        SortedItems = value.RelatedSongs.OrderBy(m =>
                m.MediaInfo.MusicProperties.TrackNumber != 0    // Track number should start with 1
                    ? m.MediaInfo.MusicProperties.TrackNumber
                    : uint.MaxValue)
            .ThenBy(m => m.Name, StringComparer.CurrentCulture)
            .ToList();

        if (value.AlbumArt == null)
        {
            await value.LoadAlbumArtAsync(_thumbnailService);
        }
    }

    [RelayCommand]
    private void Play(MediaViewModel item)
    {
        Messenger.SendQueueAndPlay(
            item,
            SortedItems,
            origin: Source is not null ? QueueOrigin.ForAlbum(Source) : null);
    }

    [RelayCommand]
    private void ShuffleAndPlay()
    {
        if (Source == null || Source.RelatedSongs.Count == 0) return;
        Messenger.SendShuffleAndPlay(SortedItems, QueueOrigin.ForAlbum(Source));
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
