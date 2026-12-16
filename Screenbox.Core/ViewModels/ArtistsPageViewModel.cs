using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using CommunityToolkit.WinUI;
using Screenbox.Core.Contexts;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Windows.System;

namespace Screenbox.Core.ViewModels;

public sealed partial class ArtistsPageViewModel : BaseMusicContentViewModel,
    IRecipient<PropertyChangedMessage<MusicLibrary>>
{
    private readonly BulkObservableCollection<ObservableArtistGroup> _groupedArtists = new();

    public ObservableCollection<ObservableArtistGroup> GroupedArtists => _groupedArtists;

    [ObservableProperty]
    public partial ArtistViewModel? ContextArtist { get; set; }

    private readonly LibraryContext _libraryContext;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _refreshTimer;

    public ArtistsPageViewModel(LibraryContext libraryContext)
    {
        _libraryContext = libraryContext;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _refreshTimer = _dispatcherQueue.CreateTimer();
        PopulateGroups();

        Messenger.Register<PropertyChangedMessage<MusicLibrary>>(this);
    }

    public void Receive(PropertyChangedMessage<MusicLibrary> message)
    {
        _dispatcherQueue.TryEnqueue(FetchArtists);
    }

    public void OnNavigatedFrom()
    {
        _refreshTimer.Stop();
    }

    public void FetchArtists()
    {
        // No need to run fetch async. HomePageViewModel should already called the method.
        IsLoading = _libraryContext.IsLoadingMusic;
        Songs = _libraryContext.Music.Songs;

        var groups = GetDefaultGrouping(_libraryContext);
        GroupedArtists.SyncObservableGroups(groups, (key, items)
                => items as ObservableArtistGroup ?? new ObservableArtistGroup(key, items));

        // Progressively update when it's still loading
        if (_libraryContext.IsLoadingMusic)
        {
            _refreshTimer.Debounce(FetchArtists, TimeSpan.FromSeconds(5));
        }
        else
        {
            _refreshTimer.Stop();
        }
    }

    private List<IGrouping<string, ArtistViewModel>> GetDefaultGrouping(LibraryContext context)
    {
        var groups = context.Music.Artists.Values
            .OrderBy(a => a.Name, StringComparer.CurrentCulture)
            .GroupBy(artist => artist == context.Music.UnknownArtist
                ? MediaGroupingHelpers.OtherGroupSymbol
                : MediaGroupingHelpers.GetCharacterGroupLabel(artist.Name))
            .ToList();

        var sortedGroup = new List<IGrouping<string, ArtistViewModel>>();
        foreach (string groupHeader in MediaGroupingHelpers.CharacterGroupLabels)
        {
            if (groups.Find(g => g.Key == groupHeader) is { } group)
            {
                sortedGroup.Add(group);
            }
            else
            {
                sortedGroup.Add(new ListGrouping<string, ArtistViewModel>(groupHeader));
            }
        }

        return sortedGroup;
    }

    private void PopulateGroups()
    {
        _groupedArtists.ReplaceAll(MediaGroupingHelpers.CharacterGroupLabels.Select(static key => new ObservableArtistGroup(key)));
    }
}
