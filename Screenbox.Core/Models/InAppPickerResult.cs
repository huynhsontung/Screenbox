using System;
using System.Collections.Generic;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Models;

/// <summary>
/// Represents the selection returned by an in-app or system picker flow.
/// </summary>
public sealed record InAppPickerResult(
    IReadOnlyList<StorageFile> Files,
    IReadOnlyList<BrowseEntry> NetworkEntries,
    IReadOnlyList<MediaViewModel> MediaItems,
    StorageFolder? Folder = null,
    BrowseTarget? NetworkFolder = null,
    StorageFile? SaveFile = null,
    StorageFolder? ExportTargetFolder = null,
    string? ExportFileName = null)
{
    /// <summary>
    /// Gets a value indicating whether at least one file, network entry, or library media item was selected.
    /// </summary>
    public bool HasItems => Files.Count > 0 || NetworkEntries.Count > 0 || MediaItems.Count > 0;

    /// <summary>
    /// Creates an <see cref="InAppPickerResult"/> containing selected files, network entries, and/or media items.
    /// </summary>
    public static InAppPickerResult FromFiles(
        IReadOnlyList<StorageFile> files,
        IReadOnlyList<BrowseEntry>? networkEntries = null,
        IReadOnlyList<MediaViewModel>? mediaItems = null) =>
        new(
            files ?? Array.Empty<StorageFile>(),
            networkEntries ?? Array.Empty<BrowseEntry>(),
            mediaItems ?? Array.Empty<MediaViewModel>());

    /// <summary>
    /// Creates an <see cref="InAppPickerResult"/> for a selected <see cref="StorageFolder"/>.
    /// </summary>
    public static InAppPickerResult FromFolder(StorageFolder folder) =>
        new(
            Array.Empty<StorageFile>(),
            Array.Empty<BrowseEntry>(),
            Array.Empty<MediaViewModel>(),
            Folder: folder);

    /// <summary>
    /// Creates an <see cref="InAppPickerResult"/> for a selected remote network folder and its entries.
    /// </summary>
    public static InAppPickerResult FromNetworkFolder(BrowseTarget networkFolder, IReadOnlyList<BrowseEntry> entries) =>
        new(
            Array.Empty<StorageFile>(),
            entries ?? Array.Empty<BrowseEntry>(),
            Array.Empty<MediaViewModel>(),
            NetworkFolder: networkFolder);

    /// <summary>
    /// Creates an <see cref="InAppPickerResult"/> for a selected save destination <see cref="StorageFile"/>.
    /// </summary>
    public static InAppPickerResult FromSaveFile(StorageFile file) =>
        new(
            Array.Empty<StorageFile>(),
            Array.Empty<BrowseEntry>(),
            Array.Empty<MediaViewModel>(),
            SaveFile: file);

    /// <summary>
    /// Creates an <see cref="InAppPickerResult"/> for an in-app playlist export destination folder and filename.
    /// </summary>
    public static InAppPickerResult FromExportTarget(
        StorageFolder folder,
        string fileName,
        StorageFile? createdFile = null) =>
        new(
            Array.Empty<StorageFile>(),
            Array.Empty<BrowseEntry>(),
            Array.Empty<MediaViewModel>(),
            SaveFile: createdFile,
            ExportTargetFolder: folder,
            ExportFileName: fileName);
}
