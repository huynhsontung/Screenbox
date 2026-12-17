using System;
using System.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Screenbox.Core.Models;

namespace Screenbox.Core.Contexts;

/// <summary>
/// Holds the state of the library scan the user starts in Settings. It outlives the Settings page, so a page opened
/// again during a scan shows it and can stop it.
/// </summary>
public sealed partial class MetadataScanContext : ObservableObject
{
    /// <summary>Gets whether a scan is running.</summary>
    [ObservableProperty]
    public partial bool IsScanning { get; private set; }

    /// <summary>Gets how far the scan has got. The folder count is 0 until the folders have been counted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Percentage))]
    public partial MetadataScanProgress Progress { get; internal set; }

    /// <summary>Gets the scan's progress from 0 to 100. The folder being checked now does not count as done.</summary>
    public int Percentage => Progress.FolderCount == 0 ? 0 : Math.Max(Progress.Folder - 1, 0) * 100 / Progress.FolderCount;

    private CancellationTokenSource? _cancellation;

    /// <summary>Starts a scan's state afresh, and gets the token that <see cref="Stop"/> cancels.</summary>
    internal CancellationToken Begin()
    {
        _cancellation = new CancellationTokenSource();
        Progress = default;
        IsScanning = true;
        return _cancellation.Token;
    }

    internal void End()
    {
        IsScanning = false;
        _cancellation?.Dispose();
        _cancellation = null;
    }

    /// <summary>Stops the running scan, if there is one.</summary>
    public void Stop() => _cancellation?.Cancel();
}
