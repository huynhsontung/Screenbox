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
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.System;

namespace Screenbox.Core.ViewModels;

/// <summary>
/// ViewModel powering the dedicated in-app playlist export/save dialog.
/// Validates playlist filenames, browses writable USB/Library targets, detects file collisions,
/// and surfaces read-only/access errors inline before closing.
/// </summary>
public sealed partial class InAppSavePlaylistViewModel : ObservableRecipient
{
    private sealed record FolderNode(string Title, StorageFolder Folder);

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    private readonly IRemovableStorageService _removableStorageService;
    private readonly LibraryContext _libraryContext;
    private readonly IPlatformInfoService _platformInfo;
    private readonly ILogger<InAppSavePlaylistViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly List<FolderNode> _folderStack = [];
    private readonly object _collisionGate = new();
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _collisionCts;
    private long _collisionVersion;

    [ObservableProperty]
    public partial IReadOnlyList<string> Breadcrumbs { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<InAppPickerEntry> Folders { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyPropertyChangedFor(nameof(CurrentFolderName))]
    public partial StorageFolder? CurrentFolder { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    public partial string FileName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SelectedExtension { get; set; } = ".m3u8";

    [ObservableProperty]
    public partial bool FileAlreadyExists { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial SavePlaylistErrorKind ErrorKind { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool HasWritableTargets { get; set; }

    [ObservableProperty]
    public partial bool CanNavigateUp { get; set; }

    public bool HasError => ErrorKind != SavePlaylistErrorKind.None;

    public bool CanSave => CurrentFolder is not null && !string.IsNullOrWhiteSpace(FileName);

    public string CurrentFolderName => CurrentFolder?.DisplayName is { Length: > 0 } display
        ? display
        : CurrentFolder?.Name ?? string.Empty;

    public InAppSavePlaylistViewModel(
        IRemovableStorageService removableStorageService,
        LibraryContext libraryContext,
        IPlatformInfoService platformInfo,
        ILogger<InAppSavePlaylistViewModel> logger,
        IMessenger? messenger = null)
        : base(messenger ?? WeakReferenceMessenger.Default)
    {
        _removableStorageService = removableStorageService;
        _libraryContext = libraryContext;
        _platformInfo = platformInfo;
        _logger = logger;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
    }

    partial void OnFileNameChanged(string value)
    {
        if (ErrorKind != SavePlaylistErrorKind.None)
        {
            ErrorKind = SavePlaylistErrorKind.None;
            ErrorMessage = string.Empty;
        }
    }

    public async Task InitializeAsync(InAppPickerRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        lock (_collisionGate)
        {
            _collisionVersion++;
            _collisionCts?.Cancel();
        }

        await RunOnDispatcherAsync(() =>
        {
            _folderStack.Clear();
            Folders = [];
            CurrentFolder = null;
            CanNavigateUp = false;
            HasWritableTargets = false;
            FileAlreadyExists = false;
            ErrorKind = SavePlaylistErrorKind.None;
            ErrorMessage = string.Empty;
            SelectedExtension = string.Equals(request.DefaultExtension, ".m3u", StringComparison.OrdinalIgnoreCase)
                ? ".m3u"
                : ".m3u8";
            FileName = string.IsNullOrWhiteSpace(request.SuggestedFileName)
                ? string.Empty
                : request.SuggestedFileName.Trim();
            Breadcrumbs = [];
        });

        await LoadCurrentLocationAsync(cancellationToken);
    }

    [RelayCommand]
    private async Task OpenFolderAsync(InAppPickerEntry? entry)
    {
        if (entry?.Folder is null || !entry.IsEnabled)
        {
            return;
        }

        await RunOnDispatcherAsync(() =>
        {
            _folderStack.Add(new FolderNode(entry.Name, entry.Folder));
            CurrentFolder = entry.Folder;
            CanNavigateUp = _folderStack.Count > 0;
            Breadcrumbs = _folderStack.Select(static n => n.Title).ToArray();
            ErrorKind = SavePlaylistErrorKind.None;
            ErrorMessage = string.Empty;
        });

        await LoadCurrentLocationAsync();
        await CheckCollisionAsync();
    }

    [RelayCommand]
    private Task NavigateUpAsync() => GoBackAsync();

    public async Task<bool> GoBackAsync()
    {
        bool popped = await RunOnDispatcherAsync(() =>
        {
            if (_folderStack.Count == 0)
            {
                return false;
            }

            _folderStack.RemoveAt(_folderStack.Count - 1);
            CurrentFolder = _folderStack.Count > 0 ? _folderStack[^1].Folder : null;
            CanNavigateUp = _folderStack.Count > 0;
            Breadcrumbs = _folderStack.Select(static n => n.Title).ToArray();
            return true;
        });

        if (!popped)
        {
            return false;
        }

        await LoadCurrentLocationAsync();
        await CheckCollisionAsync();
        return true;
    }

    [RelayCommand]
    private async Task GoToBreadcrumbAsync(int index)
    {
        bool changed = await RunOnDispatcherAsync(() =>
        {
            if (index < 0 || index >= _folderStack.Count - 1)
            {
                return false;
            }

            _folderStack.RemoveRange(index + 1, _folderStack.Count - index - 1);
            CurrentFolder = _folderStack.Count > 0 ? _folderStack[^1].Folder : null;
            CanNavigateUp = _folderStack.Count > 0;
            Breadcrumbs = _folderStack.Select(static n => n.Title).ToArray();
            return true;
        });

        if (changed)
        {
            await LoadCurrentLocationAsync();
            await CheckCollisionAsync();
        }
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadCurrentLocationAsync();

    public async Task CheckCollisionAsync(CancellationToken cancellationToken = default)
    {
        long version;
        CancellationTokenSource localCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (_collisionGate)
        {
            version = ++_collisionVersion;
            _collisionCts?.Cancel();
            _collisionCts = localCts;
        }

        CancellationToken token = localCts.Token;
        try
        {
            (StorageFolder? folder, string rawName, string defaultExt) =
                await RunOnDispatcherAsync(() => (CurrentFolder, FileName, SelectedExtension));

            if (token.IsCancellationRequested || Volatile.Read(ref _collisionVersion) != version)
            {
                return;
            }

            if (folder is null)
            {
                await RunOnDispatcherAsync(() =>
                {
                    if (Volatile.Read(ref _collisionVersion) == version)
                    {
                        FileAlreadyExists = false;
                    }
                });
                return;
            }

            (SavePlaylistErrorKind validationError, string normalizedName) = NormalizeAndValidateFileName(rawName, defaultExt);
            if (validationError != SavePlaylistErrorKind.None)
            {
                await RunOnDispatcherAsync(() =>
                {
                    if (Volatile.Read(ref _collisionVersion) == version)
                    {
                        FileAlreadyExists = false;
                    }
                });
                return;
            }

            IStorageItem? existing = await folder.TryGetItemAsync(normalizedName).AsTask(token);
            if (token.IsCancellationRequested || Volatile.Read(ref _collisionVersion) != version)
            {
                return;
            }

            await RunOnDispatcherAsync(() =>
            {
                if (Volatile.Read(ref _collisionVersion) == version)
                {
                    FileAlreadyExists = existing is not null;
                }
            });
        }
        catch (OperationCanceledException)
        {
            // Ignore canceled or superseded collision probes.
        }
        catch (Exception)
        {
            await RunOnDispatcherAsync(() =>
            {
                if (!cancellationToken.IsCancellationRequested && Volatile.Read(ref _collisionVersion) == version)
                {
                    FileAlreadyExists = false;
                }
            });
        }
        finally
        {
            lock (_collisionGate)
            {
                if (ReferenceEquals(_collisionCts, localCts))
                {
                    _collisionCts = null;
                }
            }

            localCts.Dispose();
        }
    }

    public async Task<InAppPickerResult?> TryCreateSaveResultAsync(CancellationToken cancellationToken = default)
    {
        (StorageFolder? folder, string rawName, string defaultExt) =
            await RunOnDispatcherAsync(() => (CurrentFolder, FileName, SelectedExtension));

        (SavePlaylistErrorKind validationError, string normalizedName) = NormalizeAndValidateFileName(rawName, defaultExt);
        if (validationError != SavePlaylistErrorKind.None)
        {
            await RunOnDispatcherAsync(() =>
            {
                ErrorKind = validationError;
                ErrorMessage = string.Empty;
            });
            return null;
        }

        if (folder is null)
        {
            await RunOnDispatcherAsync(() =>
            {
                ErrorKind = SavePlaylistErrorKind.NoTargetFolder;
                ErrorMessage = string.Empty;
            });
            return null;
        }

        try
        {
            StorageFile createdFile = await folder
                .CreateFileAsync(normalizedName, CreationCollisionOption.ReplaceExisting)
                .AsTask(cancellationToken);

            await RunOnDispatcherAsync(() =>
            {
                ErrorKind = SavePlaylistErrorKind.None;
                ErrorMessage = string.Empty;
            });

            return InAppPickerResult.FromExportTarget(folder, normalizedName, createdFile);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Access denied saving playlist '{FileName}'.", normalizedName);
            await RunOnDispatcherAsync(() =>
            {
                ErrorKind = SavePlaylistErrorKind.ReadOnlyOrAccessDenied;
                ErrorMessage = ex.Message;
            });
            return null;
        }
        catch (Exception ex) when (ex is IOException or COMException)
        {
            _logger.LogWarning(ex, "I/O failure saving playlist '{FileName}'.", normalizedName);
            await RunOnDispatcherAsync(() =>
            {
                ErrorKind = ex.HResult == unchecked((int)0x80070005)
                    ? SavePlaylistErrorKind.ReadOnlyOrAccessDenied
                    : SavePlaylistErrorKind.IoFailure;
                ErrorMessage = ex.Message;
            });
            return null;
        }
    }

    public static (SavePlaylistErrorKind Error, string NormalizedFileName) NormalizeAndValidateFileName(
        string? rawName,
        string defaultExtension = ".m3u8")
    {
        string trimmed = rawName?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed))
        {
            return (SavePlaylistErrorKind.EmptyFileName, string.Empty);
        }

        if (trimmed.Contains('/') ||
            trimmed.Contains('\\') ||
            trimmed.EndsWith('.') ||
            trimmed.IndexOfAny(InvalidFileNameChars) >= 0)
        {
            return (SavePlaylistErrorKind.InvalidFileName, string.Empty);
        }

        string normalizedDefaultExt = string.Equals(defaultExtension, ".m3u", StringComparison.OrdinalIgnoreCase)
            ? ".m3u"
            : ".m3u8";

        bool hasM3u8 = trimmed.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase);
        bool hasM3u = !hasM3u8 && trimmed.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase);
        string baseName = hasM3u8
            ? trimmed[..^5]
            : hasM3u
                ? trimmed[..^4]
                : trimmed;

        int firstDotIndex = baseName.IndexOf('.');
        string stem = (firstDotIndex >= 0 ? baseName[..firstDotIndex] : baseName).Trim();

        if (string.IsNullOrWhiteSpace(baseName) ||
            baseName.EndsWith('.') ||
            ReservedDeviceNames.Contains(baseName.Trim()) ||
            ReservedDeviceNames.Contains(stem))
        {
            return (SavePlaylistErrorKind.InvalidFileName, string.Empty);
        }

        string finalName = hasM3u8 || hasM3u ? trimmed : trimmed + normalizedDefaultExt;
        return (SavePlaylistErrorKind.None, finalName);
    }

    private async Task LoadCurrentLocationAsync(CancellationToken externalToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
        CancellationToken token = cts.Token;

        StorageFolder? activeFolder = await RunOnDispatcherAsync(() =>
        {
            _loadCts?.Cancel();
            _loadCts = cts;
            IsLoading = true;
            return _folderStack.Count > 0 ? _folderStack[^1].Folder : null;
        });

        try
        {
            IReadOnlyList<InAppPickerEntry> loadedFolders;
            StorageFolder? defaultRoot = null;

            if (activeFolder is null)
            {
                loadedFolders = await LoadWritableRootsAsync(token);
                defaultRoot = loadedFolders.FirstOrDefault()?.Folder;
            }
            else
            {
                loadedFolders = await LoadSubFoldersAsync(activeFolder, token);
            }

            await RunOnDispatcherAsync(() =>
            {
                if (token.IsCancellationRequested || !ReferenceEquals(_loadCts, cts))
                {
                    return;
                }

                Folders = loadedFolders;
                if (activeFolder is null)
                {
                    HasWritableTargets = loadedFolders.Count > 0;
                    CurrentFolder ??= defaultRoot;
                }
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Superseded by a newer load request.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load playlist destination folders.");
            await RunOnDispatcherAsync(() =>
            {
                if (!token.IsCancellationRequested && ReferenceEquals(_loadCts, cts))
                {
                    ErrorKind = ex is UnauthorizedAccessException
                        ? SavePlaylistErrorKind.ReadOnlyOrAccessDenied
                        : SavePlaylistErrorKind.IoFailure;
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
                }
            });
        }
    }

    private async Task<IReadOnlyList<InAppPickerEntry>> LoadWritableRootsAsync(CancellationToken token)
    {
        var roots = new List<InAppPickerEntry>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        IReadOnlyList<RemovableDriveInfo> drives = await _removableStorageService.GetDrivesAsync(token);
        foreach (RemovableDriveInfo drive in drives)
        {
            if (drive.Folder is null || !drive.IsAccessible)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(drive.Folder.Path))
            {
                seenPaths.Add(drive.Folder.Path);
            }

            roots.Add(new InAppPickerEntry(
                drive.Name,
                drive.Path,
                BrowseEntryKind.Folder,
                isSelectable: true,
                isBrowsable: true,
                isEnabled: true,
                folder: drive.Folder));
        }

        if (!_platformInfo.IsXbox)
        {
            AddLibraryFolders(_libraryContext.MusicStorageLibrary, roots, seenPaths);
            AddLibraryFolders(_libraryContext.VideosStorageLibrary, roots, seenPaths);
        }

        return roots.ToArray();
    }

    private static void AddLibraryFolders(
        StorageLibrary? library,
        List<InAppPickerEntry> roots,
        HashSet<string> seenPaths)
    {
        if (library is null)
        {
            return;
        }

        foreach (StorageFolder folder in library.Folders)
        {
            if (!string.IsNullOrEmpty(folder.Path) && !seenPaths.Add(folder.Path))
            {
                continue;
            }

            string title = string.IsNullOrWhiteSpace(folder.DisplayName) ? folder.Name : folder.DisplayName;
            roots.Add(new InAppPickerEntry(
                title,
                folder.Path,
                BrowseEntryKind.Folder,
                isSelectable: true,
                isBrowsable: true,
                isEnabled: true,
                folder: folder));
        }
    }

    private async Task<IReadOnlyList<InAppPickerEntry>> LoadSubFoldersAsync(StorageFolder folder, CancellationToken token)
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
                    isSelectable: true,
                    isBrowsable: true,
                    isEnabled: true,
                    folder: subFolder));
            }

            return entries.ToArray();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or COMException)
        {
            _logger.LogWarning(ex, "Unable to list subfolders for '{FolderName}'.", folder.Name);
            await RunOnDispatcherAsync(() =>
            {
                ErrorKind = ex is UnauthorizedAccessException
                    ? SavePlaylistErrorKind.ReadOnlyOrAccessDenied
                    : SavePlaylistErrorKind.IoFailure;
                ErrorMessage = ex.Message;
            });
            return [];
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
}
