using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Windows.Devices.Enumeration;
using Windows.Storage;

namespace Screenbox.Core.Services;

/// <summary>
/// <see cref="IRemovableStorageService"/> implementation backed by <see cref="KnownFolders.RemovableDevices"/>
/// and <see cref="DeviceWatcher"/>.
/// </summary>
public sealed partial class RemovableStorageService : IRemovableStorageService, IDisposable
{
    private readonly IFilesService _filesService;
    private readonly ILogger<RemovableStorageService> _logger;
    private readonly object _watcherLock = new();
    private DeviceWatcher? _watcher;

    public event EventHandler? DrivesChanged;

    public RemovableStorageService(IFilesService filesService, ILogger<RemovableStorageService> logger)
    {
        _filesService = filesService;
        _logger = logger;
    }

    public async Task<IReadOnlyList<RemovableDriveInfo>> GetDrivesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            if (SystemInformation.IsKnownFolderRequestAccessSupported)
            {
                KnownFoldersAccessStatus accessStatus =
                    await KnownFolders.RequestAccessAsync(KnownFolderId.RemovableDevices).AsTask(cancellationToken);

                bool isAllowed = accessStatus == KnownFoldersAccessStatus.Allowed ||
                                 (SystemInformation.IsKnownFolderAllowedPerAppFolderSupported &&
                                  accessStatus == KnownFoldersAccessStatus.AllowedPerAppFolder);
                if (!isAllowed)
                {
                    _logger.LogWarning("RemovableDevices access denied with status {AccessStatus}.", accessStatus);
                    return Array.Empty<RemovableDriveInfo>();
                }
            }

            IReadOnlyList<StorageFolder> folders = await KnownFolders.RemovableDevices.GetFoldersAsync().AsTask(cancellationToken);
            if (folders.Count == 0)
            {
                return Array.Empty<RemovableDriveInfo>();
            }

            var drives = new List<RemovableDriveInfo>(folders.Count);
            foreach (StorageFolder folder in folders)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string name = string.IsNullOrWhiteSpace(folder.DisplayName) ? folder.Name : folder.DisplayName;
                string path = folder.Path ?? string.Empty;
                uint? itemCount = null;
                bool isAccessible = true;

                try
                {
                    itemCount = await _filesService.GetSupportedItemCountAsync(folder).AsTask(cancellationToken);
                }
                catch (UnauthorizedAccessException ex)
                {
                    isAccessible = false;
                    _logger.LogWarning(ex, "Access denied reading removable drive {DriveName}.", name);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex) when (ex is COMException or PlatformNotSupportedException)
                {
                    isAccessible = false;
                    _logger.LogWarning(ex, "Unable to query supported items on removable drive {DriveName}.", name);
                }

                drives.Add(new RemovableDriveInfo(name, path, folder, itemCount, isAccessible));
            }

            return drives;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or PlatformNotSupportedException)
        {
            _logger.LogWarning(ex, "Failed to enumerate removable devices.");
            return Array.Empty<RemovableDriveInfo>();
        }
    }

    public void StartWatching()
    {
        lock (_watcherLock)
        {
            if (_watcher is not null)
            {
                return;
            }

            try
            {
                DeviceWatcher watcher = DeviceInformation.CreateWatcher(DeviceClass.PortableStorageDevice);
                watcher.Added += OnDeviceChanged;
                watcher.Removed += OnDeviceChanged;
                watcher.Updated += OnDeviceChanged;
                watcher.Start();
                _watcher = watcher;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to start portable storage DeviceWatcher.");
            }
        }
    }

    public void StopWatching()
    {
        DeviceWatcher? watcher;
        lock (_watcherLock)
        {
            watcher = _watcher;
            _watcher = null;
        }

        if (watcher is null)
        {
            return;
        }

        try
        {
            watcher.Added -= OnDeviceChanged;
            watcher.Removed -= OnDeviceChanged;
            watcher.Updated -= OnDeviceChanged;
            if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
            {
                watcher.Stop();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to stop portable storage DeviceWatcher.");
        }
    }

    public void Dispose()
    {
        StopWatching();
    }

    private void OnDeviceChanged(DeviceWatcher sender, object args)
    {
        DrivesChanged?.Invoke(this, EventArgs.Empty);
    }
}
