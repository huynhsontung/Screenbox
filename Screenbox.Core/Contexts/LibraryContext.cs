using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Windows.Storage;

namespace Screenbox.Core.Contexts;

/// <summary>
/// Holds the state for library management operations
/// </summary>
public sealed partial class LibraryContext : ObservableRecipient
{
    [ObservableProperty]
    public partial StorageLibrary? MusicStorageLibrary { get; set; }

    [ObservableProperty]
    public partial StorageLibrary? VideosStorageLibrary { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedRecipients]
    public partial bool IsLoadingVideos { get; set; }

    /// <summary>The user's custom folder titles by folder path, which name the shows their videos belong to.</summary>
    public IReadOnlyDictionary<string, string> FolderTitles { get; set; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    [ObservableProperty]
    [NotifyPropertyChangedRecipients]
    public partial bool IsLoadingMusic { get; set; }

    /// <summary>
    /// What each library's root held when it was last listed, so the page can show it at once and check it behind.
    /// </summary>
    internal Dictionary<MediaPlaybackType, IReadOnlyList<IStorageItem>> RootListings { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedRecipients]
    public partial MusicLibrary Music { get; set; } = MusicLibrary.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedRecipients]
    public partial VideosLibrary Videos { get; set; } = VideosLibrary.Empty;
}

