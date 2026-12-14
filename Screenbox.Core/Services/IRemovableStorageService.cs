using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Models;

namespace Screenbox.Core.Services;

/// <summary>
/// Enumerates and watches connected USB and removable storage roots.
/// </summary>
public interface IRemovableStorageService
{
    /// <summary>
    /// Raised when connected portable storage devices are added, updated, or removed.
    /// </summary>
    event EventHandler? DrivesChanged;

    /// <summary>
    /// Enumerates currently connected removable storage roots and their accessibility status.
    /// </summary>
    Task<IReadOnlyList<RemovableDriveInfo>> GetDrivesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts watching for portable storage device changes.
    /// </summary>
    void StartWatching();

    /// <summary>
    /// Stops watching for portable storage device changes.
    /// </summary>
    void StopWatching();
}
