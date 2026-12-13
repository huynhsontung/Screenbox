using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.System;

namespace Screenbox.Core.ViewModels;

/// <summary>
/// ViewModel powering the dedicated in-app media and source picker across USB drives,
/// network/DLNA locations, and local media libraries.
/// </summary>
public sealed partial class InAppMediaPickerViewModel : ObservableRecipient
{
    private sealed record PickerBrowseNode(
        string Title,
        StorageFolder? Folder = null,
        BrowseTarget? NetworkTarget = null,
        InAppPickerLibraryCategory LibraryCategory = InAppPickerLibraryCategory.None);

    private readonly IRemovableStorageService _removableStorageService;
    private readonly INetworkSourceService _networkSourceService;
    private readonly LibraryContext _libraryContext;
    private readonly PlayerContext _playerContext;
    private readonly MediaViewModelFactory _mediaFactory;
    private readonly ILogger<InAppMediaPickerViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly List<PickerBrowseNode> _browseStack = [];
    private CancellationTokenSource? _loadCts;

    public InAppPickerRequest Request { get; private set; } =
        new(InAppPickerMode.OpenFiles, FilesHelpers.SupportedFormats, AllowMultiple: true);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUsbTabSelected))]
    [NotifyPropertyChangedFor(nameof(IsNetworkTabSelected))]
    [NotifyPropertyChangedFor(nameof(IsLibraryTabSelected))]
    public partial InAppPickerSourceTab SelectedTab { get; set; } = InAppPickerSourceTab.UsbDevices;

    [ObservableProperty]
    public partial IReadOnlyList<string> Breadcrumbs { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<InAppPickerLibraryCategory> BreadcrumbCategories { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial IReadOnlyList<InAppPickerEntry> Entries { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedCount))]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    public partial IReadOnlyList<InAppPickerEntry> SelectedEntries { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    public partial bool CanSelectCurrentFolder { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanNavigateUp))]
    public partial bool CanGoBack { get; set; }

    [ObservableProperty]
    public partial bool ShowUsbPermissionGuidance { get; set; }

    [ObservableProperty]
    public partial InAppPickerEntry? FocusedEntry { get; set; }

    public bool IsUsbTabSelected => SelectedTab == InAppPickerSourceTab.UsbDevices;

    public bool IsNetworkTabSelected => SelectedTab == InAppPickerSourceTab.Network;

    public bool IsLibraryTabSelected => SelectedTab == InAppPickerSourceTab.Library;

    public bool CanNavigateUp => CanGoBack;

    public int SelectedCount => SelectedEntries.Count;

    public bool IsEmpty => !IsLoading && !HasError && Entries.Count == 0;

    public bool IsMultiSelect => Request.AllowMultiple && Request.Mode == InAppPickerMode.OpenFiles;

    public bool IsOpenFolderMode => Request.Mode == InAppPickerMode.OpenFolder;

    public InAppPickerMode Mode => Request.Mode;

    public bool CanConfirm => IsOpenFolderMode
        ? CanSelectCurrentFolder || SelectedEntries.Any(e => e.IsBrowsable && e.IsEnabled)
        : SelectedEntries.Count > 0;

    public string CurrentFolderDisplayName => _browseStack.Count > 0 ? _browseStack[^1].Title : string.Empty;

    public event EventHandler? ConfirmRequested;

    public InAppMediaPickerViewModel(
        IRemovableStorageService removableStorageService,
        INetworkSourceService networkSourceService,
        LibraryContext libraryContext,
        PlayerContext playerContext,
        MediaViewModelFactory mediaFactory,
        ILogger<InAppMediaPickerViewModel> logger,
        IMessenger? messenger = null)
        : base(messenger ?? WeakReferenceMessenger.Default)
    {
        _removableStorageService = removableStorageService;
        _networkSourceService = networkSourceService;
        _libraryContext = libraryContext;
        _playerContext = playerContext;
        _mediaFactory = mediaFactory;
        _logger = logger;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
    }

    public async Task InitializeAsync(InAppPickerRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        await RunOnDispatcherAsync(() =>
        {
            Request = request;
            _browseStack.Clear();
            SelectedEntries = [];
            Entries = [];
            FocusedEntry = null;
            HasError = false;
            ErrorMessage = string.Empty;
            ShowUsbPermissionGuidance = false;
            CanGoBack = false;
            CanSelectCurrentFolder = false;
            SelectedTab = request.InitialTab ?? InAppPickerSourceTab.UsbDevices;
            UpdateBreadcrumbsCore();
            OnPropertyChanged(nameof(Mode));
            OnPropertyChanged(nameof(IsMultiSelect));
            OnPropertyChanged(nameof(IsOpenFolderMode));
            OnPropertyChanged(nameof(CanConfirm));
            OnPropertyChanged(nameof(CurrentFolderDisplayName));
        });

        await LoadCurrentLocationAsync(cancellationToken);
    }

    [RelayCommand]
    private async Task SelectTabAsync(InAppPickerSourceTab tab)
    {
        bool changed = await RunOnDispatcherAsync(() =>
        {
            if (SelectedTab == tab && _browseStack.Count == 0)
            {
                return false;
            }

            SelectedTab = tab;
            _browseStack.Clear();
            SelectedEntries = [];
            FocusedEntry = null;
            ShowUsbPermissionGuidance = false;
            CanGoBack = false;
            CanSelectCurrentFolder = false;
            UpdateBreadcrumbsCore();
            OnPropertyChanged(nameof(CurrentFolderDisplayName));
            return true;
        });

        if (changed)
        {
            await LoadCurrentLocationAsync();
        }
    }

    [RelayCommand]
    private Task PreviousTabAsync()
    {
        InAppPickerSourceTab previous = SelectedTab switch
        {
            InAppPickerSourceTab.UsbDevices => InAppPickerSourceTab.Library,
            InAppPickerSourceTab.Network => InAppPickerSourceTab.UsbDevices,
            _ => InAppPickerSourceTab.Network
        };
        return SelectTabAsync(previous);
    }

    [RelayCommand]
    private Task NextTabAsync()
    {
        InAppPickerSourceTab next = SelectedTab switch
        {
            InAppPickerSourceTab.UsbDevices => InAppPickerSourceTab.Network,
            InAppPickerSourceTab.Network => InAppPickerSourceTab.Library,
            _ => InAppPickerSourceTab.UsbDevices
        };
        return SelectTabAsync(next);
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadCurrentLocationAsync();

    [RelayCommand]
    private async Task NavigateUpAsync()
    {
        await GoBackAsync();
    }

    public async Task<bool> GoBackAsync()
    {
        bool popped = await RunOnDispatcherAsync(() =>
        {
            if (_browseStack.Count == 0)
            {
                return false;
            }

            _browseStack.RemoveAt(_browseStack.Count - 1);
            SelectedEntries = [];
            FocusedEntry = null;
            UpdateNavigationStateCore();
            return true;
        });

        if (!popped)
        {
            return false;
        }

        await LoadCurrentLocationAsync();
        return true;
    }

    [RelayCommand]
    private async Task GoToBreadcrumbAsync(int index)
    {
        bool changed = await RunOnDispatcherAsync(() =>
        {
            if (index < 0 || index >= _browseStack.Count - 1)
            {
                return false;
            }

            _browseStack.RemoveRange(index + 1, _browseStack.Count - index - 1);
            SelectedEntries = [];
            FocusedEntry = null;
            UpdateNavigationStateCore();
            return true;
        });

        if (changed)
        {
            await LoadCurrentLocationAsync();
        }
    }

    [RelayCommand]
    private async Task ActivateEntryAsync(InAppPickerEntry? entry)
    {
        if (entry is null || !entry.IsEnabled)
        {
            return;
        }

        if (entry.IsBrowsable)
        {
            PickerBrowseNode? node = CreateBrowseNode(entry);
            if (node is null)
            {
                return;
            }

            await RunOnDispatcherAsync(() =>
            {
                _browseStack.Add(node);
                SelectedEntries = [];
                FocusedEntry = null;
                UpdateNavigationStateCore();
            });

            await LoadCurrentLocationAsync();
            return;
        }

        if (!entry.IsSelectable)
        {
            return;
        }

        if (IsMultiSelect)
        {
            ToggleSelectionCore(entry);
        }
        else
        {
            await RunOnDispatcherAsync(() =>
            {
                foreach (InAppPickerEntry candidate in Entries)
                {
                    candidate.IsSelected = ReferenceEquals(candidate, entry);
                }

                SelectedEntries = (InAppPickerEntry[])[entry];
            });

            ConfirmRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private void ToggleSelection(InAppPickerEntry? entry)
    {
        if (entry is null || !entry.IsEnabled || !entry.IsSelectable)
        {
            return;
        }

        if (IsMultiSelect)
        {
            ToggleSelectionCore(entry);
        }
        else
        {
            foreach (InAppPickerEntry candidate in Entries)
            {
                candidate.IsSelected = ReferenceEquals(candidate, entry);
            }

            SelectedEntries = (InAppPickerEntry[])[entry];
        }
    }

    [RelayCommand]
    private void SelectAll()
    {
        if (!IsMultiSelect)
        {
            return;
        }

        var selected = new List<InAppPickerEntry>();
        foreach (InAppPickerEntry entry in Entries)
        {
            if (entry.IsSelectable && entry.IsEnabled)
            {
                entry.IsSelected = true;
                selected.Add(entry);
            }
        }

        SelectedEntries = selected.ToArray();
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (InAppPickerEntry entry in Entries)
        {
            entry.IsSelected = false;
        }

        SelectedEntries = [];
    }

    public async Task<InAppPickerResult?> BuildResultAsync(
        InAppPickerEntry? overrideFolderEntry = null,
        bool preferCurrentFolder = false,
        CancellationToken cancellationToken = default)
    {
        if (IsOpenFolderMode)
        {
            return await BuildFolderResultAsync(overrideFolderEntry, preferCurrentFolder, cancellationToken);
        }

        IReadOnlyList<InAppPickerEntry> snapshot = await RunOnDispatcherAsync(() => SelectedEntries);
        if (snapshot.Count == 0)
        {
            return null;
        }

        var files = new List<StorageFile>();
        var networkEntries = new List<BrowseEntry>();
        var mediaItems = new List<MediaViewModel>();

        foreach (InAppPickerEntry entry in snapshot)
        {
            if (entry.NetworkEntry is not null)
            {
                networkEntries.Add(entry.NetworkEntry);
            }
            else if (entry.File is not null)
            {
                files.Add(entry.File);
            }
            else if (entry.MediaItem is not null)
            {
                mediaItems.Add(entry.MediaItem);
            }
        }

        return files.Count == 0 && networkEntries.Count == 0 && mediaItems.Count == 0
            ? null
            : InAppPickerResult.FromFiles(files, networkEntries, mediaItems);
    }

    private async Task<InAppPickerResult?> BuildFolderResultAsync(
        InAppPickerEntry? overrideFolderEntry,
        bool preferCurrentFolder,
        CancellationToken cancellationToken)
    {
        (InAppPickerEntry? targetEntry, PickerBrowseNode? currentNode) = await RunOnDispatcherAsync(() =>
        {
            PickerBrowseNode? node = _browseStack.Count > 0 ? _browseStack[^1] : null;
            if (overrideFolderEntry is { IsBrowsable: true, IsEnabled: true })
            {
                return (overrideFolderEntry, node);
            }

            if (preferCurrentFolder && CanSelectCurrentFolder)
            {
                return ((InAppPickerEntry?)null, node);
            }

            InAppPickerEntry? selected = SelectedEntries.FirstOrDefault(e => e.IsBrowsable && e.IsEnabled);
            return (selected, node);
        });

        StorageFolder? folder = targetEntry?.Folder ?? currentNode?.Folder;
        if (folder is not null)
        {
            return InAppPickerResult.FromFolder(folder);
        }

        BrowseTarget? networkTarget = targetEntry is not null
            ? CreateBrowseNode(targetEntry)?.NetworkTarget
            : currentNode?.NetworkTarget;

        if (networkTarget is not null)
        {
            if (networkTarget.Folder is { } netFolder)
            {
                return InAppPickerResult.FromFolder(netFolder);
            }

            NetworkBrowseResult browseResult = await _networkSourceService.BrowseAsync(
                networkTarget,
                _playerContext.MediaPlayer,
                allowedExtensions: null,
                cancellationToken);
            if (!browseResult.IsSuccess)
            {
                return null;
            }

            BrowseEntry[] playableEntries = browseResult.Entries.Where(e => e.IsPlayable).ToArray();
            return InAppPickerResult.FromNetworkFolder(networkTarget, playableEntries);
        }

        return null;
    }

    private async Task LoadCurrentLocationAsync(CancellationToken externalToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
        CancellationToken token = cts.Token;

        (InAppPickerSourceTab tab, PickerBrowseNode? node) = await RunOnDispatcherAsync(() =>
        {
            _loadCts?.Cancel();
            _loadCts = cts;
            IsLoading = true;
            HasError = false;
            ErrorMessage = string.Empty;
            ShowUsbPermissionGuidance = false;
            Entries = [];
            SelectedEntries = [];
            FocusedEntry = null;
            return (SelectedTab, _browseStack.Count > 0 ? _browseStack[^1] : null);
        });

        try
        {
            IReadOnlyList<InAppPickerEntry> loadedEntries;
            bool showUsbGuidance = false;

            if (node is null)
            {
                (loadedEntries, showUsbGuidance) = tab switch
                {
                    InAppPickerSourceTab.UsbDevices => await LoadUsbRootAsync(token),
                    InAppPickerSourceTab.Network => (await LoadNetworkRootAsync(token), false),
                    _ => (LoadLibraryRoot(), false)
                };
            }
            else if (node.Folder is not null)
            {
                loadedEntries = await LoadStorageFolderAsync(node.Folder, token);
            }
            else if (node.NetworkTarget is not null)
            {
                loadedEntries = await LoadNetworkTargetAsync(node.NetworkTarget, token);
            }
            else if (node.LibraryCategory != InAppPickerLibraryCategory.None)
            {
                loadedEntries = LoadLibraryCategory(node.LibraryCategory);
            }
            else
            {
                loadedEntries = [];
            }

            await RunOnDispatcherAsync(() =>
            {
                if (token.IsCancellationRequested || !ReferenceEquals(_loadCts, cts))
                {
                    return;
                }

                ShowUsbPermissionGuidance = showUsbGuidance;
                Entries = loadedEntries;
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Superseded by a newer navigation or cancellation.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load picker entries.");
            await RunOnDispatcherAsync(() =>
            {
                if (!token.IsCancellationRequested && ReferenceEquals(_loadCts, cts))
                {
                    HasError = true;
                    ErrorMessage = ex.Message;
                }
            });
        }
        finally
        {
            await RunOnDispatcherAsync(() =>
            {
                if (ReferenceEquals(_loadCts, cts))
                {
                    _loadCts = null;
                    IsLoading = false;
                    OnPropertyChanged(nameof(IsEmpty));
                    OnPropertyChanged(nameof(CanConfirm));
                }
            });
        }
    }

    private async Task<(IReadOnlyList<InAppPickerEntry> Entries, bool ShowPermissionGuidance)> LoadUsbRootAsync(CancellationToken token)
    {
        IReadOnlyList<RemovableDriveInfo> drives = await _removableStorageService.GetDrivesAsync(token);
        bool showGuidance = drives.Any(d => !d.IsAccessible || d.IsEmpty);
        var entries = new List<InAppPickerEntry>(drives.Count);

        foreach (RemovableDriveInfo drive in drives)
        {
            if (drive.Folder is null || !drive.IsAccessible)
            {
                continue;
            }

            entries.Add(new InAppPickerEntry(
                drive.Name,
                drive.Path,
                BrowseEntryKind.Folder,
                isSelectable: IsOpenFolderMode,
                isBrowsable: true,
                isEnabled: true,
                folder: drive.Folder));
        }

        return (entries.ToArray(), showGuidance);
    }

    private async Task<IReadOnlyList<InAppPickerEntry>> LoadNetworkRootAsync(CancellationToken token)
    {
        IReadOnlyList<NetworkSource> saved = await _networkSourceService.ListSourcesAsync(token);
        IReadOnlyList<BrowseEntry> discovered =
            await _networkSourceService.DiscoverServersAsync(_playerContext.MediaPlayer, token);

        var entries = new List<InAppPickerEntry>(saved.Count + discovered.Count);
        foreach (NetworkSource source in saved)
        {
            entries.Add(new InAppPickerEntry(
                source.Name,
                $"{source.Protocol.ToString().ToUpperInvariant()} · {source.Host}",
                BrowseEntryKind.Server,
                isSelectable: IsOpenFolderMode,
                isBrowsable: true,
                isEnabled: true,
                networkSource: source));
        }

        foreach (BrowseEntry server in discovered)
        {
            entries.Add(new InAppPickerEntry(
                server.Name,
                server.Subtitle ?? server.Protocol.ToString().ToUpperInvariant(),
                server.Kind,
                isSelectable: IsOpenFolderMode && (server.Folder is not null || server.Uri is not null),
                isBrowsable: true,
                isEnabled: server.Folder is not null || server.Uri is not null,
                folder: server.Folder,
                networkEntry: server));
        }

        return entries.ToArray();
    }

    private IReadOnlyList<InAppPickerEntry> LoadLibraryRoot()
    {
        var entries = new List<InAppPickerEntry>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (_libraryContext.VideosStorageLibrary is { Folders.Count: > 0 } videosLib)
        {
            foreach (StorageFolder folder in videosLib.Folders)
            {
                if (!string.IsNullOrEmpty(folder.Path) && !seenPaths.Add(folder.Path))
                {
                    continue;
                }

                string title = string.IsNullOrWhiteSpace(folder.DisplayName) ? folder.Name : folder.DisplayName;
                entries.Add(new InAppPickerEntry(
                    title,
                    folder.Path,
                    BrowseEntryKind.Folder,
                    isSelectable: IsOpenFolderMode,
                    isBrowsable: true,
                    isEnabled: true,
                    folder: folder));
            }
        }

        if (_libraryContext.MusicStorageLibrary is { Folders.Count: > 0 } musicLib)
        {
            foreach (StorageFolder folder in musicLib.Folders)
            {
                if (!string.IsNullOrEmpty(folder.Path) && !seenPaths.Add(folder.Path))
                {
                    continue;
                }

                string title = string.IsNullOrWhiteSpace(folder.DisplayName) ? folder.Name : folder.DisplayName;
                entries.Add(new InAppPickerEntry(
                    title,
                    folder.Path,
                    BrowseEntryKind.Folder,
                    isSelectable: IsOpenFolderMode,
                    isBrowsable: true,
                    isEnabled: true,
                    folder: folder));
            }
        }

        if (Request.Mode == InAppPickerMode.OpenFiles)
        {
            if (_libraryContext.Videos.Videos.Count > 0)
            {
                entries.Add(new InAppPickerEntry(
                    string.Empty,
                    _libraryContext.Videos.Videos.Count.ToString(),
                    BrowseEntryKind.Folder,
                    isSelectable: false,
                    isBrowsable: true,
                    isEnabled: true,
                    libraryCategory: InAppPickerLibraryCategory.Videos));
            }

            if (_libraryContext.Music.Songs.Count > 0)
            {
                entries.Add(new InAppPickerEntry(
                    string.Empty,
                    _libraryContext.Music.Songs.Count.ToString(),
                    BrowseEntryKind.Folder,
                    isSelectable: false,
                    isBrowsable: true,
                    isEnabled: true,
                    libraryCategory: InAppPickerLibraryCategory.Music));
            }
        }

        return entries.ToArray();
    }

    private IReadOnlyList<InAppPickerEntry> LoadLibraryCategory(InAppPickerLibraryCategory category)
    {
        IReadOnlyList<MediaViewModel> sourceItems = category == InAppPickerLibraryCategory.Videos
            ? _libraryContext.Videos.Videos
            : _libraryContext.Music.Songs;

        HashSet<string> allowedSet = GetEffectiveAllowedExtensionSet();
        var entries = new List<InAppPickerEntry>(sourceItems.Count);
        foreach (MediaViewModel media in sourceItems)
        {
            string ext = TryGetExtension(media.Location);
            if (!IsExtensionAllowed(ext, allowedSet))
            {
                continue;
            }

            entries.Add(new InAppPickerEntry(
                media.Name,
                ext,
                BrowseEntryKind.MediaFile,
                isSelectable: true,
                isBrowsable: false,
                isEnabled: true,
                mediaItem: media,
                mediaType: media.MediaType,
                extension: ext));
        }

        return entries.ToArray();
    }

    private async Task<IReadOnlyList<InAppPickerEntry>> LoadStorageFolderAsync(StorageFolder folder, CancellationToken token)
    {
        try
        {
            IReadOnlyList<StorageFolder> subFolders = await folder.GetFoldersAsync().AsTask(token);
            var entries = new List<InAppPickerEntry>(subFolders.Count);

            foreach (StorageFolder subFolder in subFolders)
            {
                string title = string.IsNullOrWhiteSpace(subFolder.DisplayName) ? subFolder.Name : subFolder.DisplayName;
                entries.Add(new InAppPickerEntry(
                    title,
                    null,
                    BrowseEntryKind.Folder,
                    isSelectable: IsOpenFolderMode,
                    isBrowsable: true,
                    isEnabled: true,
                    folder: subFolder));
            }

            if (!IsOpenFolderMode)
            {
                HashSet<string> allowedSet = GetEffectiveAllowedExtensionSet();
                IReadOnlyList<StorageFile> files = await folder.GetFilesAsync().AsTask(token);
                foreach (StorageFile file in files)
                {
                    string ext = NormalizeExtension(string.IsNullOrEmpty(file.FileType) ? TryGetExtension(file.Name) : file.FileType);
                    if (!IsExtensionAllowed(ext, allowedSet))
                    {
                        continue;
                    }

                    MediaPlaybackType mediaType = FilesHelpers.GetMediaTypeForFile(file);
                    BrowseEntryKind kind = mediaType == MediaPlaybackType.Playlist
                        ? BrowseEntryKind.Playlist
                        : BrowseEntryKind.MediaFile;

                    entries.Add(new InAppPickerEntry(
                        file.Name,
                        ext,
                        kind,
                        isSelectable: true,
                        isBrowsable: false,
                        isEnabled: true,
                        file: file,
                        mediaType: mediaType,
                        extension: ext));
                }
            }

            return entries.ToArray();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or COMException)
        {
            _logger.LogWarning(ex, "Unable to browse folder '{FolderName}'.", folder.Name);
            await RunOnDispatcherAsync(() =>
            {
                HasError = true;
                ErrorMessage = ex.Message;
            });
            return [];
        }
    }

    private async Task<IReadOnlyList<InAppPickerEntry>> LoadNetworkTargetAsync(BrowseTarget target, CancellationToken token)
    {
        IReadOnlyList<string> allowedExtensions = GetEffectiveAllowedExtensions();
        NetworkBrowseResult result = await _networkSourceService.BrowseAsync(
            target,
            _playerContext.MediaPlayer,
            allowedExtensions,
            token);

        if (!result.IsSuccess)
        {
            await RunOnDispatcherAsync(() =>
            {
                HasError = true;
                ErrorMessage = result.ErrorMessage ?? string.Empty;
            });
            return [];
        }

        HashSet<string> allowedSet = GetEffectiveAllowedExtensionSet();
        var entries = new List<InAppPickerEntry>(result.Entries.Count);

        foreach (BrowseEntry entry in result.Entries)
        {
            if (entry.IsBrowsable)
            {
                entries.Add(new InAppPickerEntry(
                    entry.Name,
                    entry.Subtitle,
                    entry.Kind,
                    isSelectable: IsOpenFolderMode,
                    isBrowsable: true,
                    isEnabled: true,
                    folder: entry.Folder,
                    networkEntry: entry,
                    mediaType: entry.MediaType));
                continue;
            }

            if (IsOpenFolderMode)
            {
                continue;
            }

            string ext = GetBrowseEntryExtension(entry);
            if (!IsExtensionAllowed(ext, allowedSet))
            {
                continue;
            }

            // M3uPlaylistMediaSource only imports local/DLNA StorageFile playlists cleanly;
            // disable remote URI-only playlist entries in ImportPlaylist mode to prevent silent empty imports.
            bool canSelect = Request.Mode != InAppPickerMode.ImportPlaylist || entry.File is not null;
            entries.Add(new InAppPickerEntry(
                entry.Name,
                entry.Subtitle ?? ext,
                entry.Kind,
                isSelectable: canSelect,
                isBrowsable: false,
                isEnabled: canSelect,
                file: entry.File,
                networkEntry: entry,
                mediaType: entry.MediaType,
                extension: ext));
        }

        return entries.ToArray();
    }

    private PickerBrowseNode? CreateBrowseNode(InAppPickerEntry entry)
    {
        if (entry.Folder is not null)
        {
            return new PickerBrowseNode(entry.Name, Folder: entry.Folder);
        }

        if (entry.NetworkSource is not null)
        {
            return new PickerBrowseNode(entry.Name, NetworkTarget: BrowseTarget.FromNetworkSource(entry.NetworkSource));
        }

        if (entry.NetworkEntry is { } netEntry)
        {
            if (netEntry.Folder is not null)
            {
                return new PickerBrowseNode(entry.Name, Folder: netEntry.Folder);
            }

            if (netEntry.Uri is not null)
            {
                return new PickerBrowseNode(
                    entry.Name,
                    NetworkTarget: BrowseTarget.FromUri(netEntry.Uri, netEntry.Protocol, entry.Name, netEntry.SourceId));
            }
        }

        if (SelectedTab == InAppPickerSourceTab.Library &&
            entry.LibraryCategory != InAppPickerLibraryCategory.None)
        {
            return new PickerBrowseNode(entry.Name, LibraryCategory: entry.LibraryCategory);
        }

        return null;
    }

    private void ToggleSelectionCore(InAppPickerEntry entry)
    {
        entry.IsSelected = !entry.IsSelected;
        SelectedEntries = Entries.Where(e => e.IsSelected).ToArray();
    }

    private void UpdateNavigationStateCore()
    {
        CanGoBack = _browseStack.Count > 0;
        CanSelectCurrentFolder = IsOpenFolderMode &&
                                 _browseStack.Count > 0 &&
                                 (_browseStack[^1].Folder is not null || _browseStack[^1].NetworkTarget is not null);
        UpdateBreadcrumbsCore();
        OnPropertyChanged(nameof(CurrentFolderDisplayName));
        OnPropertyChanged(nameof(CanConfirm));
    }

    private void UpdateBreadcrumbsCore()
    {
        if (_browseStack.Count == 0)
        {
            Breadcrumbs = [];
            BreadcrumbCategories = [];
            return;
        }

        Breadcrumbs = _browseStack.Select(static n => n.Title).ToArray();
        BreadcrumbCategories = _browseStack.Select(static n => n.LibraryCategory).ToArray();
    }

    private IReadOnlyList<string> GetEffectiveAllowedExtensions()
    {
        if (IsOpenFolderMode)
        {
            return Array.Empty<string>();
        }

        if (Request.AllowedExtensions.Count > 0)
        {
            return Request.AllowedExtensions;
        }

        return Request.Mode switch
        {
            InAppPickerMode.PickSubtitle => FilesHelpers.SupportedSubtitleFormats,
            InAppPickerMode.ImportPlaylist => FilesHelpers.SupportedPlaylistFormats,
            _ => FilesHelpers.SupportedFormats
        };
    }

    private HashSet<string> GetEffectiveAllowedExtensionSet()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string rawExt in GetEffectiveAllowedExtensions())
        {
            string normalized = NormalizeExtension(rawExt);
            if (!string.IsNullOrEmpty(normalized))
            {
                set.Add(normalized);
            }
        }

        return set;
    }

    private static bool IsExtensionAllowed(string extension, HashSet<string> allowedSet)
    {
        if (allowedSet.Count == 0)
        {
            return false;
        }

        string normalized = NormalizeExtension(extension);
        return !string.IsNullOrEmpty(normalized) && allowedSet.Contains(normalized);
    }

    private static string GetBrowseEntryExtension(BrowseEntry entry)
    {
        if (entry.File is not null)
        {
            return NormalizeExtension(string.IsNullOrEmpty(entry.File.FileType) ? TryGetExtension(entry.File.Name) : entry.File.FileType);
        }

        if (entry.Uri is not null)
        {
            string uriExt = TryGetExtension(entry.Uri.AbsolutePath);
            if (!string.IsNullOrEmpty(uriExt))
            {
                return uriExt;
            }
        }

        return TryGetExtension(entry.Name);
    }

    private static string TryGetExtension(string? pathOrName)
    {
        if (string.IsNullOrWhiteSpace(pathOrName))
        {
            return string.Empty;
        }

        try
        {
            return NormalizeExtension(Path.GetExtension(pathOrName));
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }

    private static string NormalizeExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return string.Empty;
        }

        string trimmed = extension.Trim();
        return trimmed.StartsWith('.') ? trimmed : "." + trimmed;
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
}
