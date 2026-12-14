using CommunityToolkit.Mvvm.ComponentModel;
using Screenbox.Core.Enums;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Models;

/// <summary>
/// Unified display item shown inside the in-app media picker and playlist export dialogs.
/// </summary>
public sealed partial class InAppPickerEntry : ObservableObject
{
    public string Name { get; }

    public string? Subtitle { get; }

    public BrowseEntryKind Kind { get; }

    public bool IsSelectable { get; }

    public bool IsBrowsable { get; }

    public bool IsEnabled { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public StorageFile? File { get; }

    public StorageFolder? Folder { get; }

    public NetworkSource? NetworkSource { get; }

    public BrowseEntry? NetworkEntry { get; }

    public MediaViewModel? MediaItem { get; }

    public MediaPlaybackType MediaType { get; }

    public string? Extension { get; }

    public InAppPickerLibraryCategory LibraryCategory { get; }

    public bool IsFolder => Kind is BrowseEntryKind.Folder or BrowseEntryKind.Server;

    public InAppPickerEntry(
        string name,
        string? subtitle,
        BrowseEntryKind kind,
        bool isSelectable,
        bool isBrowsable,
        bool isEnabled = true,
        StorageFile? file = null,
        StorageFolder? folder = null,
        NetworkSource? networkSource = null,
        BrowseEntry? networkEntry = null,
        MediaViewModel? mediaItem = null,
        MediaPlaybackType mediaType = MediaPlaybackType.Unknown,
        string? extension = null,
        InAppPickerLibraryCategory libraryCategory = InAppPickerLibraryCategory.None)
    {
        Name = name;
        Subtitle = subtitle;
        Kind = kind;
        IsSelectable = isSelectable;
        IsBrowsable = isBrowsable;
        IsEnabled = isEnabled;
        File = file;
        Folder = folder;
        NetworkSource = networkSource;
        NetworkEntry = networkEntry;
        MediaItem = mediaItem;
        MediaType = mediaType;
        Extension = extension;
        LibraryCategory = libraryCategory;
    }
}
