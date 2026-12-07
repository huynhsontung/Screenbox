using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Models;
using Screenbox.Core.Services;

namespace Screenbox.Core.ViewModels;

/// <summary>Find match: searches the metadata sources for a folder and pins the match the user chooses.</summary>
public sealed partial class FindMatchViewModel : ObservableObject
{
    private readonly IMetadataScrapeCoordinator _coordinator;
    private readonly IDatabaseService _database;
    private readonly LibrarySettingsContext _settings;
    private string _folderPath = string.Empty;
    private string? _currentKey;
    private CancellationTokenSource? _search;

    public FindMatchViewModel(IMetadataScrapeCoordinator coordinator, IDatabaseService database, LibrarySettingsContext settings)
    {
        _coordinator = coordinator;
        _database = database;
        _settings = settings;
    }

    /// <summary>The latest search's results, in the sources' order.</summary>
    public ObservableCollection<FoundMatch> Results { get; } = [];

    [ObservableProperty] public partial string Query { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsSearching { get; set; }
    [ObservableProperty] public partial bool HasNoMatches { get; set; }
    [ObservableProperty] public partial bool IsPinned { get; set; }

    /// <summary>The text the last finished search was for, for the no matches message.</summary>
    [ObservableProperty] public partial string SearchedQuery { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChoice))]
    public partial FoundMatch? Selected { get; set; }

    public bool HasChoice => Selected is not null;

    /// <summary>Whether there is nothing to search with: online metadata is off, or no source is ticked.</summary>
    public bool IsMetadataOff => !_settings.MetadataEnabled || Sources.Count == 0;

    /// <summary>Whether online metadata is on but no source is ticked, which is how it starts.</summary>
    public bool HasNoSources => _settings.MetadataEnabled && Sources.Count == 0;

    /// <summary>The ids of the sources ticked in Settings, in the order they are searched.</summary>
    public IReadOnlyList<string> Sources
    {
        get
        {
            List<string> sources = [];
            if (_settings.MetadataUseAniList) sources.Add("anilist");
            if (_settings.MetadataUseJikan) sources.Add("jikan");
            if (_settings.MetadataUseTmdb) sources.Add("tmdb");
            return sources;
        }
    }

    /// <summary>Whether the folder's pin changed, so its poster may have too.</summary>
    public bool Changed { get; private set; }

    /// <summary>Reads the folder's current match and pin, then searches its name.</summary>
    public async Task LoadAsync(string folderPath, string folderName)
    {
        _folderPath = folderPath;
        Query = MetadataScrapeCoordinator.ResolveQuery(folderPath, folderName);
        IsPinned = (await _database.LoadFolderMetadataAsync(folderPath))?.ProviderPin is { Length: > 0 };
        _currentKey = await _database.LoadScrapeCacheAsync(folderPath) is { Provider.Length: > 0, ProviderId.Length: > 0 } cache
            ? cache.Provider + ":" + cache.ProviderId
            : null;
        await SearchAsync();
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        _search?.Cancel();
        CancellationTokenSource search = _search = new CancellationTokenSource();
        Results.Clear();
        Selected = null;
        HasNoMatches = false;
        if (IsMetadataOff || string.IsNullOrWhiteSpace(Query)) return;

        IsSearching = true;
        try
        {
            string query = Query.Trim();
            IReadOnlyList<FoundMatch> found = await _coordinator.FindMatchesAsync(query, search.Token);
            if (search.IsCancellationRequested) return;
            foreach (FoundMatch match in found)
            {
                Results.Add(match with { IsCurrent = match.Key == _currentKey });
            }

            // The sources report a network failure as no results, so this also covers being offline.
            SearchedQuery = query;
            HasNoMatches = Results.Count == 0;
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested)
        {
        }
        finally
        {
            if (_search == search) IsSearching = false;
        }
    }

    /// <summary>Stops a search that is still running, when the dialog closes.</summary>
    public void CancelSearch() => _search?.Cancel();

    /// <summary>Pins the chosen match.</summary>
    public async Task UseSelectedAsync()
    {
        if (Selected is not { } chosen) return;
        await _coordinator.PinMatchAsync(_folderPath, chosen, CancellationToken.None);
        Changed = true;
    }

    [RelayCommand]
    private async Task LetScansChooseAsync()
    {
        await _coordinator.UnpinAsync(_folderPath);
        IsPinned = false;
        Changed = true;
    }
}
