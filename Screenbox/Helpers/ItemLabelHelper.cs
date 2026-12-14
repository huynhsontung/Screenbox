using System;
using System.Collections.Generic;
using System.Globalization;
using Screenbox.Core;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Windows.Globalization;
using Windows.Globalization.NumberFormatting;

namespace Screenbox.Helpers;

/// <summary>
/// Provides <see langword="static"/> helper methods for formatting accessible names
/// and captions for UI items.
/// </summary>
public static class ItemLabelHelper
{
    private const string CommaSeparator = ", ";
    private const string ItemSeparator = "; ";
    private const string SpaceSeparator = " ";

    /// <summary>
    /// Formats an accessible name using a primary title and a secondary subtitle.
    /// </summary>
    /// <param name="title">The primary title of the item.</param>
    /// <param name="subtitle">The secondary subtitle of the item.</param>
    /// <returns>
    /// A formatted accessible name consisting of <paramref name="title"/> and
    /// <paramref name="subtitle"/> separated by <see cref="ItemSeparator"/>.
    /// </returns>
    public static string FormatAccessibleName(string title, string subtitle)
    {
        return string.Concat(title, ItemSeparator, subtitle);
    }

    /// <summary>
    /// Formats an accessible name using a title and a numeric item count.
    /// </summary>
    /// <param name="title">The primary title of the item.</param>
    /// <param name="count">The numeric count associated with the item.</param>
    /// <returns>
    /// A formatted accessible name consisting of <paramref name="title"/> and a localized
    /// item count caption separated by <see cref="ItemSeparator"/>.
    /// </returns>
    public static string FormatAccessibleName(string title, double count)
    {
        string caption = Strings.Resources.ItemsCount(count);
        return string.Concat(title, ItemSeparator, caption);
    }

    /// <summary>
    /// Formats an accessible name using a title and a duration value.
    /// </summary>
    /// <param name="title">The primary title of the item.</param>
    /// <param name="duration">The duration associated with the item.</param>
    /// <returns>
    /// A formatted accessible name consisting of <paramref name="title"/> and a humanized
    /// duration caption separated by <see cref="ItemSeparator"/>.
    /// </returns>
    public static string FormatAccessibleName(string title, TimeSpan duration)
    {
        string caption = Humanizer.ToDuration(duration);
        return string.Concat(title, ItemSeparator, caption);
    }

    /// <summary>
    /// Formats a play/pause label combined with a contextual item title.
    /// </summary>
    /// <param name="isPlaying"><see langword="true"/> if the item is playing; otherwise <see langword="false"/>.</param>
    /// <param name="title">The contextual title associated with the media item.</param>
    /// <returns>
    /// A formatted label consisting of a localized play/pause command and the item title.
    /// </returns>
    public static string FormatPlayPauseLabel(bool isPlaying, string title)
    {
        string playPauseText = isPlaying ? Strings.Resources.Pause : Strings.Resources.Play;
        return string.Concat(playPauseText, SpaceSeparator, title);
    }

    /// <summary>
    /// Formats an accessible name for a storage item based on whether it is a file or folder.
    /// </summary>
    /// <param name="isFile"><see langword="true"/> if the item is a file; otherwise <see langword="false"/>.</param>
    /// <param name="name">The name of the storage item.</param>
    /// <param name="fileInfo">The file information string.</param>
    /// <param name="itemsCount">The number of items contained in the folder.</param>
    /// <returns>A formatted accessible name consisting of the item type, name, and caption.</returns>
    public static string FormatAccessibleStorageItemName(bool isFile, string name, string fileInfo, uint itemsCount)
    {
        string type = isFile ? Strings.Resources.File : Strings.Resources.Folder;
        string caption = isFile ? fileInfo : Strings.Resources.ItemsCount(itemsCount);
        return string.Concat(type, CommaSeparator, name, ItemSeparator, caption);
    }

    /// <summary>
    /// Formats an accessible name for a search suggestion based on its type.
    /// </summary>
    /// <param name="type">A value indicating the type of the search suggestion.</param>
    /// <param name="text">The text of the search suggestion.</param>
    /// <returns>
    /// A formatted accessible name consisting of a localized prefix and the suggestion text,
    /// or <paramref name="text"/> if no prefix applies.
    /// </returns>
    public static string FormatAccessibleSearchSuggestionName(SearchSuggestionType type, string text)
    {
        string? prefix = type switch
        {
            SearchSuggestionType.Song => Strings.Resources.Song,
            SearchSuggestionType.Album => Strings.Resources.PropertyAlbum,
            SearchSuggestionType.Artist => Strings.Resources.Artist,
            SearchSuggestionType.Video => Strings.Resources.Video,
            _ => null
        };

        return prefix is null ? text : string.Concat(prefix, SpaceSeparator, text);
    }

    /// <summary>
    /// Gets the display name for a language option.
    /// </summary>
    /// <param name="languageCode">The language tag, or the special value <c>LanguageSystemDefault</c> for the system default option.</param>
    /// <returns>The localized label for the system default option; otherwise, the native name of the language.</returns>
    public static string GetLanguageLabel(string languageCode)
    {
        return string.Equals(languageCode, "LanguageSystemDefault", StringComparison.OrdinalIgnoreCase)
            ? Strings.Resources.LanguageSystemDefault
            : new Language(languageCode).NativeName;
    }

    /// <summary>
    /// Gets the localized label for a media property.
    /// </summary>
    /// <param name="property">The media property to localize.</param>
    /// <returns>The localized media property label.</returns>
    public static string GetMediaPropertyResourceString(MediaProperty property)
    {
        return property switch
        {
            MediaProperty.Title => Strings.Resources.PropertyTitle,
            MediaProperty.Subtitle => Strings.Resources.PropertySubtitle,
            MediaProperty.Year => Strings.Resources.PropertyYear,
            MediaProperty.Producers => Strings.Resources.PropertyProducers,
            MediaProperty.Writers => Strings.Resources.PropertyWriters,
            MediaProperty.Length => Strings.Resources.PropertyLength,
            MediaProperty.Resolution => Strings.Resources.PropertyResolution,
            MediaProperty.BitRate => Strings.Resources.PropertyBitRate,
            MediaProperty.ContributingArtists => Strings.Resources.PropertyContributingArtists,
            MediaProperty.Album => Strings.Resources.PropertyAlbum,
            MediaProperty.AlbumArtist => Strings.Resources.PropertyAlbumArtist,
            MediaProperty.Composers => Strings.Resources.PropertyComposers,
            MediaProperty.Genre => Strings.Resources.PropertyGenre,
            MediaProperty.Track => Strings.Resources.PropertyTrack,
            MediaProperty.FileType => Strings.Resources.PropertyFileType,
            MediaProperty.ContentType => Strings.Resources.PropertyContentType,
            MediaProperty.Size => Strings.Resources.PropertySize,
            MediaProperty.LastModified => Strings.Resources.PropertyLastModified,
            _ => property.ToString()
        };
    }

    /// <summary>
    /// Gets the localized label for a play/pause command.
    /// </summary>
    /// <param name="isPlaying"><see langword="true"/> if the media is playing; otherwise, <see langword="false"/>.</param>
    /// <returns>
    /// The localized pause label if <paramref name="isPlaying"/> is <see langword="true"/>;
    /// otherwise, the localized play label.
    /// </returns>
    public static string GetPlayPauseLabel(bool isPlaying)
    {
        return isPlaying ? Strings.Resources.Pause : Strings.Resources.Play;
    }

    /// <summary>
    /// Gets a caption describing a storage item based on whether it is a file or folder.
    /// </summary>
    /// <param name="isFile"><see langword="true"/> if the item is a file; otherwise <see langword="false"/>.</param>
    /// <param name="fileInfo">The file information string.</param>
    /// <param name="itemCount">The number of items contained in the folder.</param>
    /// <returns><paramref name="fileInfo"/> if the item is a file; otherwise a localized item count caption.</returns>
    public static string GetStorageItemCaption(bool isFile, string fileInfo, uint itemCount)
    {
        return isFile ? fileInfo : Strings.Resources.ItemsCount(itemCount);
    }

    /// <summary>
    /// Gets the label for a maximum volume option.
    /// </summary>
    /// <param name="maxVolume">The maximum volume percentage.</param>
    /// <returns>
    /// The localized "None" label if <paramref name="maxVolume"/> is 100 or less (no boost);
    /// otherwise, the percentage followed by a percent sign.
    /// </returns>
    public static string GetVolumeBoostLabel(int maxVolume)
    {
        return maxVolume <= 100
            ? Strings.Resources.None
            : new PercentFormatter { FractionDigits = 0 }.Format(maxVolume / 100.0);
    }

    /// <summary>
    /// Gets the specified value, or a localized default string.
    /// </summary>
    /// <param name="value">The input string to evaluate.</param>
    /// <returns>
    /// The specified value if it is not <see langword="null"/> or empty; otherwise, the localized default string.
    /// </returns>
    public static string GetValueOrDefault(string value)
    {
        return string.IsNullOrEmpty(value) ? Strings.Resources.Default : value;
    }

    /// <summary>
    /// Gets the specified value, or a provided fallback string.
    /// </summary>
    /// <param name="value">The input string to evaluate.</param>
    /// <param name="fallback">The fallback string to use when <paramref name="value"/> is empty.</param>
    /// <returns>
    /// The specified value if it is not <see langword="null"/> or empty; otherwise, <paramref name="fallback"/>.
    /// </returns>
    public static string GetValueOrFallback(string value, string fallback)
    {
        return string.IsNullOrEmpty(value) ? fallback : value;
    }

    /// <summary>
    /// Gets a localized caption for a live media collection shortcut (folder or playlist file).
    /// </summary>
    /// <param name="isPlaylistFile"><see langword="true"/> if the collection originates from a playlist file; otherwise <see langword="false"/>.</param>
    /// <returns>A localized caption string.</returns>
    public static string GetMediaCollectionCaption(bool isPlaylistFile)
    {
        return isPlaylistFile ? string.Empty : Strings.Resources.Folder;
    }

    /// <summary>
    /// Formats an accessible name for a live media collection shortcut.
    /// </summary>
    /// <param name="name">The display name of the folder or playlist.</param>
    /// <param name="isPlaylistFile"><see langword="true"/> if the collection originates from a playlist file; otherwise <see langword="false"/>.</param>
    /// <returns>A formatted accessible name.</returns>
    public static string FormatAccessibleMediaCollectionName(string name, bool isPlaylistFile)
    {
        string caption = GetMediaCollectionCaption(isPlaylistFile);
        return string.IsNullOrEmpty(caption) ? name : FormatAccessibleName(name, caption);
    }

    public static string GetOnboardingTitle(HomeOnboardingActionKind kind) => kind switch
    {
        HomeOnboardingActionKind.BrowseUsbMedia => Strings.Resources.HomeOnboardingBrowseUsbTitle,
        HomeOnboardingActionKind.NetworkSources => Strings.Resources.HomeOnboardingNetworkTitle,
        HomeOnboardingActionKind.OpenUrl => Strings.Resources.HomeOnboardingOpenUrlTitle,
        _ => string.Empty
    };

    public static string GetOnboardingSubtitle(HomeOnboardingActionKind kind) => kind switch
    {
        HomeOnboardingActionKind.BrowseUsbMedia => Strings.Resources.HomeOnboardingBrowseUsbSubtitle,
        HomeOnboardingActionKind.NetworkSources => Strings.Resources.HomeOnboardingNetworkSubtitle,
        HomeOnboardingActionKind.OpenUrl => Strings.Resources.HomeOnboardingOpenUrlSubtitle,
        _ => string.Empty
    };

    public static string GetHomeShortcutTitle(HomeShortcutTarget target) => target switch
    {
        HomeShortcutTarget.Videos => Strings.Resources.Videos,
        HomeShortcutTarget.Music => Strings.Resources.Music,
        HomeShortcutTarget.Network => Strings.Resources.Network,
        HomeShortcutTarget.Playlists => Strings.Resources.Playlists,
        _ => string.Empty
    };

    public static string GetDriveCaption(RemovableDriveInfo drive) =>
        GetDriveCaption(drive.IsAccessible, drive.SupportedItemCount, drive.Path);

    public static string GetDriveCaption(bool isAccessible, uint? supportedItemCount, string path)
    {
        if (!isAccessible)
        {
            return Strings.Resources.HomeUsbDriveAccessDenied;
        }

        if (supportedItemCount is { } count)
        {
            return count == 0
                ? Strings.Resources.HomeUsbDriveEmpty
                : Strings.Resources.ItemsCount(count);
        }

        return path;
    }

    public static string FormatDriveAccessibleName(string name, bool isAccessible, uint? supportedItemCount, string path) =>
        FormatAccessibleName(name, GetDriveCaption(isAccessible, supportedItemCount, path));

    public static string GetNetworkProtocolLabel(NetworkProtocol protocol) => protocol switch
    {
        NetworkProtocol.Smb => "SMB",
        NetworkProtocol.Http => "HTTP",
        NetworkProtocol.Https => "HTTPS",
        NetworkProtocol.Ftp => "FTP",
        NetworkProtocol.WebDav => "WebDAV",
        NetworkProtocol.Upnp => "UPnP",
        _ => protocol.ToString()
    };

    public static string GetNetworkSourceSubtitle(NetworkSource source) =>
        GetNetworkSourceSubtitle(source.Protocol, source.Host, source.ShareOrPath);

    public static string GetNetworkSourceSubtitle(NetworkProtocol protocol, string host, string shareOrPath)
    {
        string protocolLabel = GetNetworkProtocolLabel(protocol);
        return string.IsNullOrEmpty(shareOrPath)
            ? $"{protocolLabel} • {host}"
            : $"{protocolLabel} • {host}/{shareOrPath}";
    }

    public static string FormatNetworkSourceAccessibleName(string name, NetworkProtocol protocol, string host, string shareOrPath) =>
        FormatAccessibleName(name, GetNetworkSourceSubtitle(protocol, host, shareOrPath));

    public static string GetPinButtonLabel(bool isPinned) =>
        isPinned ? Strings.Resources.UnpinFromHome : Strings.Resources.PinToHome;

    public static string GetBrowseEntrySubtitle(BrowseEntry entry)
    {
        if (entry.Kind == BrowseEntryKind.Folder)
        {
            return Strings.Resources.Folder;
        }

        return entry.Subtitle ?? GetNetworkProtocolLabel(entry.Protocol);
    }

    public static string GetVideosEmptySubtext(bool showXboxActions) =>
        showXboxActions ? Strings.Resources.NoVideosXboxSubtext : Strings.Resources.NoVideosPanelSubtext;

    public static string GetMusicEmptySubtext(bool showXboxActions) =>
        showXboxActions ? Strings.Resources.NoMusicXboxSubtext : Strings.Resources.NoMusicPanelSubtext;

    public static string GetNetworkErrorMessage(string? errorMessage) =>
        string.IsNullOrWhiteSpace(errorMessage) ? Strings.Resources.NetworkUnreachableError : errorMessage;

    public static string GetPickerTitle(InAppPickerMode mode) => mode switch
    {
        InAppPickerMode.OpenFolder => Strings.Resources.InAppPickerSelectFolderTitle,
        InAppPickerMode.PickSubtitle => Strings.Resources.InAppPickerSelectSubtitleTitle,
        InAppPickerMode.ImportPlaylist => Strings.Resources.InAppPickerImportPlaylistTitle,
        InAppPickerMode.ExportPlaylist => Strings.Resources.InAppPickerExportPlaylistTitle,
        _ => Strings.Resources.InAppPickerSelectFilesTitle
    };

    public static string GetPickerPrimaryButtonText(InAppPickerMode mode) => mode switch
    {
        InAppPickerMode.OpenFolder => Strings.Resources.InAppPickerSelectCurrentFolder,
        _ => Strings.Resources.Open
    };

    public static string GetPickerFilterLabel(InAppPickerMode mode) => mode switch
    {
        InAppPickerMode.PickSubtitle => Strings.Resources.InAppPickerFilterSubtitles,
        InAppPickerMode.ImportPlaylist => Strings.Resources.InAppPickerFilterPlaylists,
        InAppPickerMode.OpenFolder => Strings.Resources.Folder,
        _ => Strings.Resources.InAppPickerFilterAllSupported
    };

    public static string GetPickerEntryName(string name, InAppPickerLibraryCategory libraryCategory) => libraryCategory switch
    {
        InAppPickerLibraryCategory.Videos => Strings.Resources.Videos,
        InAppPickerLibraryCategory.Music => Strings.Resources.Music,
        _ => name
    };

    public static IReadOnlyList<string> GetPickerBreadcrumbs(
        IReadOnlyList<string> breadcrumbs,
        IReadOnlyList<InAppPickerLibraryCategory> categories)
    {
        if (breadcrumbs.Count == 0)
        {
            return Array.Empty<string>();
        }

        var localized = new string[breadcrumbs.Count];
        for (int i = 0; i < breadcrumbs.Count; i++)
        {
            InAppPickerLibraryCategory category = i < categories.Count
                ? categories[i]
                : InAppPickerLibraryCategory.None;
            localized[i] = GetPickerEntryName(breadcrumbs[i], category);
        }

        return localized;
    }

    public static string GetPickerEntryGlyph(BrowseEntryKind kind) => kind switch
    {
        BrowseEntryKind.Folder => "\uE8B7",
        BrowseEntryKind.Server => "\uE968",
        BrowseEntryKind.Playlist => "\uE8FD",
        _ => "\uE8D2"
    };

    public static string GetPickerSelectionGlyph(bool isSelected) =>
        isSelected ? "\uE73A" : "\uE739";

    public static double GetPickerEntryOpacity(bool isEnabled) =>
        isEnabled ? 1.0 : 0.45;

    public static string FormatItemsSelectedCount(int count) =>
        Strings.Resources.ItemsSelected(count);

    public static string GetSavePlaylistErrorMessage(SavePlaylistErrorKind kind, string? fallbackMessage) => kind switch
    {
        SavePlaylistErrorKind.EmptyFileName => Strings.Resources.InAppSavePlaylistEmptyFileNameError,
        SavePlaylistErrorKind.InvalidFileName => Strings.Resources.InAppSavePlaylistInvalidFileNameError,
        SavePlaylistErrorKind.NoTargetFolder => Strings.Resources.InAppSavePlaylistNoTargetFolderError,
        SavePlaylistErrorKind.ReadOnlyOrAccessDenied => Strings.Resources.InAppSavePlaylistReadOnlyError,
        SavePlaylistErrorKind.IoFailure when !string.IsNullOrWhiteSpace(fallbackMessage) => fallbackMessage,
        SavePlaylistErrorKind.IoFailure => Strings.Resources.InAppSavePlaylistReadOnlyError,
        _ => string.Empty
    };
}
