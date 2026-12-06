using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.System;

namespace Screenbox.Core.ViewModels;

public sealed partial class NetworkPageViewModel : ObservableRecipient,
    IRecipient<PropertyChangedMessage<IMediaPlayer?>>,
    IRecipient<NetworkSourcesChangedMessage>
{
    private readonly INetworkSourceService _networkSourceService;
    private readonly PlayerContext _playerContext;
    private readonly MediaViewModelFactory _mediaFactory;
    private readonly ILogger<NetworkPageViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly List<BrowseTarget> _browseStack = [];
    private readonly SemaphoreSlim _savedSourcesLock = new(1, 1);
    private CancellationTokenSource? _browseCts;
    private CancellationTokenSource? _discoverCts;
    private int _savedSourcesRefreshQueued;

    [ObservableProperty] public partial string TitleText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    [NotifyPropertyChangedFor(nameof(IsHubVisible))]
    [NotifyPropertyChangedFor(nameof(IsCurrentFolderEmpty))]
    public partial bool IsBrowsing { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCurrentFolderEmpty))]
    [NotifyPropertyChangedFor(nameof(ShowNoDiscoveredServers))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCurrentFolderEmpty))]
    public partial bool HasError { get; set; }

    [ObservableProperty] public partial string ErrorMessage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailedSource))]
    public partial string? FailedSourceId { get; set; }

    [ObservableProperty] public partial NetworkBrowseErrorKind LastErrorKind { get; set; }

    public ObservableCollection<string> Breadcrumbs { get; } = [];

    public ObservableCollection<NetworkSource> SavedSources { get; } = [];

    public ObservableCollection<BrowseEntry> DiscoveredServers { get; } = [];

    public ObservableCollection<BrowseEntry> CurrentEntries { get; } = [];

    public bool CanGoBack => IsBrowsing;

    public bool IsHubVisible => !IsBrowsing;

    public bool HasSavedSources => SavedSources.Count > 0;

    public bool HasDiscoveredServers => DiscoveredServers.Count > 0;

    public bool ShowNoDiscoveredServers => !IsLoading && DiscoveredServers.Count == 0;

    public bool HasFailedSource => !string.IsNullOrEmpty(FailedSourceId);

    public bool IsCurrentFolderEmpty => IsBrowsing && !IsLoading && !HasError && CurrentEntries.Count == 0;

    public NetworkPageViewModel(
        INetworkSourceService networkSourceService,
        PlayerContext playerContext,
        MediaViewModelFactory mediaFactory,
        ILogger<NetworkPageViewModel> logger,
        IMessenger? messenger = null)
        : base(messenger ?? WeakReferenceMessenger.Default)
    {
        _networkSourceService = networkSourceService;
        _playerContext = playerContext;
        _mediaFactory = mediaFactory;
        _logger = logger;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        TitleText = string.Empty;
        ErrorMessage = string.Empty;

        SavedSources.CollectionChanged += SavedSources_OnCollectionChanged;
        DiscoveredServers.CollectionChanged += DiscoveredServers_OnCollectionChanged;
        CurrentEntries.CollectionChanged += CurrentEntries_OnCollectionChanged;

        Messenger.Register<PropertyChangedMessage<IMediaPlayer?>>(this);
        Messenger.Register<NetworkSourcesChangedMessage>(this);
    }

    public void Receive(PropertyChangedMessage<IMediaPlayer?> message)
    {
        if (ReferenceEquals(message.Sender, _playerContext) && message.NewValue is not null)
        {
            _dispatcherQueue.TryExecuteOrEnqueue(() =>
            {
                if (!IsBrowsing)
                {
                    _ = RunFireAndForgetAsync(RefreshDiscoveredServersAsync, "discovering LAN media servers");
                }
            });
        }
    }

    public void Receive(NetworkSourcesChangedMessage message)
    {
        QueueSavedSourcesRefresh();
    }

    public void OnNavigatedTo(object? parameter)
    {
        switch (parameter)
        {
            case NavigationMetadata { Parameter: IReadOnlyList<StorageFolder> crumbs }:
                UpdateBreadcrumbs(crumbs);
                break;
            case IReadOnlyList<StorageFolder> crumbs:
                UpdateBreadcrumbs(crumbs);
                break;
            case NavigationMetadata { Parameter: NetworkSource source }:
                _ = RunFireAndForgetAsync(() => BrowseSourceAsync(source), "browsing network source");
                break;
            case NetworkSource source:
                _ = RunFireAndForgetAsync(() => BrowseSourceAsync(source), "browsing network source");
                break;
        }
    }

    [RelayCommand]
    private async Task LoadHubAsync()
    {
        await RunOnDispatcherAsync(ReturnToHubRootCore);
        await RefreshSavedSourcesAsync();
        await RefreshDiscoveredServersAsync();
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        bool isBrowsing = await RunOnDispatcherAsync(() => IsBrowsing);
        if (isBrowsing)
        {
            await BrowseCurrentTargetAsync();
            return;
        }

        await RefreshSavedSourcesAsync();
        await RefreshDiscoveredServersAsync();
    }

    [RelayCommand]
    private async Task BrowseSourceAsync(NetworkSource? source)
    {
        if (source is null)
        {
            return;
        }

        await RefreshSavedSourcesAsync();
        await RunOnDispatcherAsync(() =>
        {
            _browseStack.Clear();
            _browseStack.Add(BrowseTarget.FromNetworkSource(source));
        });
        await BrowseCurrentTargetAsync();
    }

    [RelayCommand]
    private async Task OpenEntryAsync(BrowseEntry? entry)
    {
        if (entry is null)
        {
            return;
        }

        if (entry.IsBrowsable)
        {
            BrowseTarget? target = entry.Folder is not null
                ? BrowseTarget.FromFolder(entry.Folder, entry.Protocol)
                : entry.Uri is not null
                    ? BrowseTarget.FromUri(entry.Uri, entry.Protocol, entry.Name, entry.SourceId)
                    : null;

            if (target is null)
            {
                return;
            }

            await RunOnDispatcherAsync(() => _browseStack.Add(target));
            await BrowseCurrentTargetAsync();
            return;
        }

        if (entry.IsPlayable)
        {
            MediaViewModel? selectedMedia = CreateMediaViewModel(entry);
            if (selectedMedia is null)
            {
                return;
            }

            if (entry.Kind == BrowseEntryKind.Playlist)
            {
                Messenger.Send(new PlayMediaMessage(selectedMedia, false));
                return;
            }

            BrowseEntry[] snapshot = await RunOnDispatcherAsync(() => CurrentEntries.ToArray());
            var queue = new List<MediaViewModel>();
            foreach (BrowseEntry candidate in snapshot)
            {
                if (!candidate.IsPlayable || candidate.Kind == BrowseEntryKind.Playlist)
                {
                    continue;
                }

                MediaViewModel? itemMedia = ReferenceEquals(candidate, entry)
                    ? selectedMedia
                    : CreateMediaViewModel(candidate);
                if (itemMedia is not null)
                {
                    queue.Add(itemMedia);
                }
            }

            if (queue.Count > 1)
            {
                Messenger.SendQueueAndPlay(selectedMedia, queue, pauseIfExists: true);
            }
            else
            {
                Messenger.Send(new PlayMediaMessage(selectedMedia, false));
            }
        }
    }

    [RelayCommand]
    private void GoBack()
    {
        if (_dispatcherQueue is null)
        {
            GoBackCore();
            return;
        }

        _dispatcherQueue.TryExecuteOrEnqueue(GoBackCore);
    }

    private void GoBackCore()
    {
        if (_browseStack.Count <= 1)
        {
            ReturnToHubRootCore();
            return;
        }

        _browseStack.RemoveAt(_browseStack.Count - 1);
        _ = RunFireAndForgetAsync(BrowseCurrentTargetAsync, "browsing parent network folder");
    }

    [RelayCommand]
    private async Task GoToBreadcrumbAsync(int index)
    {
        bool shouldBrowse = await RunOnDispatcherAsync(() =>
        {
            if (index < 0 || index >= _browseStack.Count - 1)
            {
                return false;
            }

            _browseStack.RemoveRange(index + 1, _browseStack.Count - index - 1);
            return true;
        });

        if (shouldBrowse)
        {
            await BrowseCurrentTargetAsync();
        }
    }

    [RelayCommand]
    private async Task RetryBrowseAsync()
    {
        bool isEmpty = await RunOnDispatcherAsync(() => _browseStack.Count == 0);
        if (isEmpty)
        {
            await RefreshAsync();
            return;
        }

        await BrowseCurrentTargetAsync();
    }

    public async Task<NetworkSource> AddSourceAsync(NetworkSourceInput input)
    {
        NetworkSource created = await _networkSourceService.AddOrUpdateSourceAsync(input);
        await RefreshSavedSourcesAsync();
        return created;
    }

    [RelayCommand]
    private async Task TogglePinAsync(NetworkSource? source)
    {
        if (source is null)
        {
            return;
        }

        await _networkSourceService.SetPinnedAsync(source.Id, !source.IsPinned);
        await RefreshSavedSourcesAsync();
    }

    [RelayCommand]
    private async Task RemoveSourceAsync(string? sourceId)
    {
        if (string.IsNullOrWhiteSpace(sourceId))
        {
            return;
        }

        await _networkSourceService.RemoveSourceAsync(sourceId);
        await RefreshSavedSourcesAsync();

        await RunOnDispatcherAsync(() =>
        {
            if (string.Equals(FailedSourceId, sourceId, StringComparison.Ordinal) ||
                _browseStack.Any(t => string.Equals(t.SourceId, sourceId, StringComparison.Ordinal)))
            {
                ReturnToHubRootCore();
            }
        });
    }

    private void QueueSavedSourcesRefresh()
    {
        if (Interlocked.Exchange(ref _savedSourcesRefreshQueued, 1) == 0)
        {
            _ = RunFireAndForgetAsync(DrainSavedSourcesRefreshAsync, "refreshing saved network sources");
        }
    }

    private async Task DrainSavedSourcesRefreshAsync()
    {
        while (Interlocked.Exchange(ref _savedSourcesRefreshQueued, 0) == 1)
        {
            await RefreshSavedSourcesAsync();
        }
    }

    private async Task RefreshSavedSourcesAsync()
    {
        await _savedSourcesLock.WaitAsync();
        try
        {
            IReadOnlyList<NetworkSource> sources = await _networkSourceService.ListSourcesAsync();
            await RunOnDispatcherAsync(() => SyncCollection(SavedSources, sources));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load saved network sources.");
        }
        finally
        {
            _savedSourcesLock.Release();
        }
    }

    private async Task RefreshDiscoveredServersAsync()
    {
        using var cts = new CancellationTokenSource();
        CancellationToken token = cts.Token;

        IMediaPlayer? mediaPlayer = await RunOnDispatcherAsync(() =>
        {
            _discoverCts?.Cancel();
            _discoverCts = cts;
            IsLoading = true;
            return _playerContext.MediaPlayer;
        });

        try
        {
            IReadOnlyList<BrowseEntry> servers =
                await _networkSourceService.DiscoverServersAsync(mediaPlayer, token);
            await RunOnDispatcherAsync(() =>
            {
                if (!token.IsCancellationRequested && ReferenceEquals(_discoverCts, cts))
                {
                    SyncCollection(DiscoveredServers, servers);
                }
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Superseded by newer discovery request.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to discover LAN media servers.");
        }
        finally
        {
            await RunOnDispatcherAsync(() =>
            {
                if (ReferenceEquals(_discoverCts, cts))
                {
                    _discoverCts = null;
                    if (!IsBrowsing)
                    {
                        IsLoading = false;
                    }
                }
            });
        }
    }

    private async Task BrowseCurrentTargetAsync()
    {
        using var cts = new CancellationTokenSource();
        CancellationToken token = cts.Token;

        BrowseTarget? target = await RunOnDispatcherAsync<BrowseTarget?>(() =>
        {
            if (_browseStack.Count == 0)
            {
                ReturnToHubRootCore();
                return null;
            }

            _discoverCts?.Cancel();
            _browseCts?.Cancel();
            _browseCts = cts;

            BrowseTarget currentTarget = _browseStack[^1];
            UpdateBrowseBreadcrumbs();
            IsBrowsing = true;
            IsLoading = true;
            HasError = false;
            ErrorMessage = string.Empty;
            FailedSourceId = null;
            LastErrorKind = NetworkBrowseErrorKind.None;
            CurrentEntries.Clear();
            Messenger.Send(new BackNavigationStateChangedMessage());
            return currentTarget;
        });

        if (target is null)
        {
            return;
        }

        try
        {
            NetworkBrowseResult result =
                await _networkSourceService.BrowseAsync(target, _playerContext.MediaPlayer, token);
            await RunOnDispatcherAsync(() =>
            {
                if (token.IsCancellationRequested || !ReferenceEquals(_browseCts, cts))
                {
                    return;
                }

                if (result.IsSuccess)
                {
                    SyncCollection(CurrentEntries, result.Entries);
                }
                else
                {
                    HasError = true;
                    LastErrorKind = result.ErrorKind;
                    ErrorMessage = result.ErrorMessage ?? string.Empty;
                    FailedSourceId = target.SourceId;
                }
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Superseded by newer browse request.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unexpected error browsing network location.");
            await RunOnDispatcherAsync(() =>
            {
                if (!token.IsCancellationRequested && ReferenceEquals(_browseCts, cts))
                {
                    HasError = true;
                    LastErrorKind = NetworkBrowseErrorKind.Unknown;
                    ErrorMessage = ex.Message;
                    FailedSourceId = target.SourceId;
                }
            });
        }
        finally
        {
            await RunOnDispatcherAsync(() =>
            {
                if (ReferenceEquals(_browseCts, cts))
                {
                    _browseCts = null;
                    IsLoading = false;
                    OnPropertyChanged(nameof(IsCurrentFolderEmpty));
                }
            });
        }
    }

    private void ReturnToHubRootCore()
    {
        _browseCts?.Cancel();
        _browseCts = null;
        _browseStack.Clear();
        CurrentEntries.Clear();
        Breadcrumbs.Clear();
        TitleText = string.Empty;
        HasError = false;
        ErrorMessage = string.Empty;
        FailedSourceId = null;
        LastErrorKind = NetworkBrowseErrorKind.None;
        IsLoading = false;
        IsBrowsing = false;
        Messenger.Send(new BackNavigationStateChangedMessage());
    }

    private async Task RunFireAndForgetAsync(Func<Task> action, string context)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // Expected when superseded by a newer request.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unexpected error while {Context}.", context);
        }
    }

    private Task RunOnDispatcherAsync(Action action)
    {
        if (_dispatcherQueue is null || _dispatcherQueue.HasThreadAccess)
        {
            action();
            return Task.CompletedTask;
        }

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_dispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    action();
                    tcs.TrySetResult();
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            }))
        {
            tcs.TrySetResult();
        }

        return tcs.Task;
    }

    private Task<T> RunOnDispatcherAsync<T>(Func<T> func)
    {
        if (_dispatcherQueue is null || _dispatcherQueue.HasThreadAccess)
        {
            return Task.FromResult(func());
        }

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_dispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    tcs.TrySetResult(func());
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            }))
        {
            tcs.TrySetCanceled();
        }

        return tcs.Task;
    }

    private void UpdateBrowseBreadcrumbs()
    {
        Breadcrumbs.Clear();
        foreach (BrowseTarget target in _browseStack)
        {
            Breadcrumbs.Add(target.Title);
        }

        TitleText = _browseStack.LastOrDefault()?.Title ?? string.Empty;
    }

    private void UpdateBreadcrumbs(IReadOnlyList<StorageFolder>? crumbs)
    {
        Breadcrumbs.Clear();
        if (crumbs == null) return;
        TitleText = crumbs.LastOrDefault()?.DisplayName ?? string.Empty;
        foreach (StorageFolder storageFolder in crumbs)
        {
            Breadcrumbs.Add(storageFolder.DisplayName);
        }
    }

    private MediaViewModel? CreateMediaViewModel(BrowseEntry entry)
    {
        if (entry.File is not null)
        {
            return _mediaFactory.GetOrCreate(entry.File);
        }

        if (entry.Uri is not null)
        {
            MediaViewModel vm = _mediaFactory.GetOrCreate(entry.Uri);
            if (!string.IsNullOrWhiteSpace(entry.Name))
            {
                vm.Name = entry.Name;
            }

            return vm;
        }

        return null;
    }

    private static void SyncCollection<T>(ObservableCollection<T> target, IReadOnlyList<T> source)
    {
        for (int i = 0; i < source.Count; i++)
        {
            T item = source[i];
            if (i < target.Count)
            {
                if (!EqualityComparer<T>.Default.Equals(target[i], item))
                {
                    target[i] = item;
                }
            }
            else
            {
                target.Add(item);
            }
        }

        for (int i = target.Count - 1; i >= source.Count; i--)
        {
            target.RemoveAt(i);
        }
    }

    private void SavedSources_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnPropertyChanged(nameof(HasSavedSources));

    private void DiscoveredServers_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasDiscoveredServers));
        OnPropertyChanged(nameof(ShowNoDiscoveredServers));
    }

    private void CurrentEntries_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnPropertyChanged(nameof(IsCurrentFolderEmpty));
}
