using System;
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
    /// <param name="itemsCount">The number of items contained in the folder, or <see langword="null"/> when not known.</param>
    /// <returns>A formatted accessible name consisting of the item type, name, and caption.</returns>
    public static string FormatAccessibleStorageItemName(bool isFile, string name, string fileInfo, uint? itemsCount)
    {
        string type = isFile ? Strings.Resources.File : Strings.Resources.Folder;
        if (!isFile && itemsCount is null) return string.Concat(type, CommaSeparator, name);
        string caption = isFile ? fileInfo : GetItemsCountCaption(itemsCount);
        return string.Concat(type, CommaSeparator, name, ItemSeparator, caption);
    }

    /// <summary>
    /// Formats an accessible name for a storage item that is an episode, with the full title a tile may have cut short.
    /// Anything else gets the same name as <see cref="FormatAccessibleStorageItemName"/>.
    /// </summary>
    /// <param name="isFile"><see langword="true"/> if the item is a file; otherwise <see langword="false"/>.</param>
    /// <param name="episodeNumber">The parsed episode number, or an empty string.</param>
    /// <param name="episodeTitle">The parsed episode title, or an empty string.</param>
    /// <param name="name">The name of the storage item.</param>
    /// <param name="fileInfo">The file information string.</param>
    /// <param name="itemsCount">The number of items contained in the folder, or <see langword="null"/> when not known.</param>
    /// <returns>A formatted accessible name.</returns>
    public static string FormatAccessibleEpisodeName(
        bool isFile, string episodeNumber, string episodeTitle, string name, string fileInfo, uint? itemsCount)
    {
        if (string.IsNullOrEmpty(episodeNumber))
        {
            return FormatAccessibleStorageItemName(isFile, name, fileInfo, itemsCount);
        }

        return string.Concat(
            Strings.Resources.EpisodeNumber(episodeNumber),
            CommaSeparator,
            string.IsNullOrEmpty(episodeTitle) ? name : episodeTitle,
            ItemSeparator,
            fileInfo);
    }

    /// <summary>
    /// Formats the accessible name of a folder page tile. Videos name episodes as <see cref="FormatAccessibleEpisodeName"/>
    /// does. Music has no episodes, so a song keeps its file's name and a counted folder says how many songs it holds.
    /// </summary>
    public static string FormatAccessibleTileName(bool isFile, bool isInMusicLibrary, string episodeNumber, string episodeTitle,
        string name, string fileInfo, uint? itemsCount, FolderStats? stats)
    {
        if (!isInMusicLibrary) return FormatAccessibleEpisodeName(isFile, episodeNumber, episodeTitle, name, fileInfo, itemsCount);
        if (isFile || stats is not { EpisodeCount: > 0 } s) return FormatAccessibleStorageItemName(isFile, name, fileInfo, itemsCount);
        return string.Concat(Strings.Resources.Folder, CommaSeparator, name, ItemSeparator, Strings.Resources.SongsCount(s.EpisodeCount));
    }

    /// <summary>
    /// Gets the title to show on a storage item's tile: the episode's title when the file name carries one.
    /// </summary>
    /// <param name="displayName">The item's display name.</param>
    /// <param name="episodeTitle">The parsed episode title, or an empty string.</param>
    /// <returns>The title to show.</returns>
    public static string GetStorageItemTitle(string displayName, string episodeTitle)
    {
        return string.IsNullOrEmpty(episodeTitle) ? displayName : episodeTitle;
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
    /// Gets the localized label for the menu item that toggles an item's watched state. The label
    /// names the action the item will perform, not the state it is in.
    /// </summary>
    /// <param name="isWatched"><see langword="true"/> if the item is currently watched; otherwise, <see langword="false"/>.</param>
    /// <returns>
    /// The localized "mark as unwatched" label if <paramref name="isWatched"/> is <see langword="true"/>;
    /// otherwise, the localized "mark as watched" label.
    /// </returns>
    public static string GetWatchedToggleLabel(bool isWatched)
    {
        return isWatched ? Strings.Resources.MarkAsUnwatched : Strings.Resources.MarkAsWatched;
    }

    /// <summary>
    /// Gets a caption describing a storage item based on whether it is a file or folder,
    /// preferring aggregate folder statistics over the plain item count when available.
    /// </summary>
    /// <param name="isFile"><see langword="true"/> if the item is a file; otherwise <see langword="false"/>.</param>
    /// <param name="fileInfo">The file information string.</param>
    /// <param name="itemCount">The number of items contained in the folder, or <see langword="null"/> when not known.</param>
    /// <param name="stats">
    /// Aggregate folder statistics, or <see langword="null"/> if not yet loaded or not applicable.
    /// </param>
    /// <returns>
    /// <paramref name="fileInfo"/> if the item is a file; otherwise a caption built from
    /// <paramref name="stats"/>, falling back to a localized item count caption when
    /// <paramref name="stats"/> is unavailable.
    /// </returns>
    public static string GetStorageItemCaption(bool isFile, string fileInfo, uint? itemCount, FolderStats? stats, bool isInMusicLibrary)
    {
        if (isFile) return fileInfo;
        return isInMusicLibrary ? GetMusicFolderCaption(itemCount, stats) : GetFolderStatsCaption(itemCount, stats);
    }

    /// <summary>Gets a folder's item count caption, empty until it has been counted so "Empty" only ever means none.</summary>
    private static string GetItemsCountCaption(uint? itemCount) =>
        itemCount is { } count ? Strings.Resources.ItemsCount(count) : string.Empty;

    /// <summary>
    /// Builds a Music library folder's caption, such as "24 songs · 1:12:40". Music has no watched state, so there is no
    /// unwatched count. Falls back to the plain item count until the songs have been counted.
    /// </summary>
    public static string GetMusicFolderCaption(uint? itemCount, FolderStats? stats)
    {
        if (stats is not { EpisodeCount: > 0 } s) return GetItemsCountCaption(itemCount);
        return $"{Strings.Resources.SongsCount(s.EpisodeCount)} · {Humanizer.ToDuration(s.TotalDuration)}";
    }

    /// <summary>
    /// Builds a folder caption from aggregate statistics, falling back to the plain item
    /// count when statistics are not available yet.
    /// </summary>
    /// <param name="itemCount">The number of items contained in the folder, or <see langword="null"/> when not known.</param>
    /// <param name="stats">Aggregate folder statistics, or <see langword="null"/> if not yet loaded.</param>
    /// <returns>
    /// A caption combining episode count, runtime, and unwatched count when <paramref name="stats"/>
    /// has a positive episode count; otherwise the localized plain item count caption.
    /// </returns>
    public static string GetFolderStatsCaption(uint? itemCount, FolderStats? stats)
    {
        if (stats is not { EpisodeCount: > 0 } s) return GetItemsCountCaption(itemCount);

        string episodes = Strings.Resources.EpisodesCount(s.EpisodeCount);
        string runtime = Humanizer.ToDuration(s.TotalDuration);
        return s.UnwatchedCount > 0
            ? $"{episodes} · {runtime} · {Strings.Resources.UnwatchedCount(s.UnwatchedCount)}"
            : $"{episodes} · {runtime}";
    }

    /// <summary>
    /// Formats how long an item has left, such as "12:04 left".
    /// </summary>
    /// <param name="timeLeft">The time left.</param>
    /// <returns>The label, or an empty string when the time left is not known.</returns>
    public static string GetTimeLeftLabel(TimeSpan timeLeft)
    {
        return timeLeft > TimeSpan.Zero ? Strings.Resources.TimeLeft(Humanizer.ToDuration(timeLeft)) : string.Empty;
    }

    /// <summary>
    /// Gets a tile's caption while its item is part watched, falling back to its normal caption until the time left
    /// is known.
    /// </summary>
    /// <param name="timeLeft">The time left.</param>
    /// <param name="caption">The item's normal caption.</param>
    /// <returns>A caption for the tile.</returns>
    public static string GetTimeLeftCaption(TimeSpan timeLeft, string caption)
    {
        return timeLeft > TimeSpan.Zero ? GetTimeLeftLabel(timeLeft) : caption;
    }

    /// <summary>
    /// Formats an accessible name that says the same as a tile showing <see cref="GetTimeLeftCaption"/>.
    /// </summary>
    /// <param name="title">The primary title of the item.</param>
    /// <param name="timeLeft">The time left.</param>
    /// <param name="caption">The item's normal caption.</param>
    /// <returns>The title and the caption, separated by <see cref="ItemSeparator"/>.</returns>
    public static string FormatAccessibleTimeLeftName(string title, TimeSpan timeLeft, string caption)
    {
        return FormatAccessibleName(title, GetTimeLeftCaption(timeLeft, caption));
    }

    /// <summary>
    /// Formats a count for display as a figure beside a heading.
    /// </summary>
    /// <param name="count">The count.</param>
    /// <returns>The count in the user's number format.</returns>
    public static string FormatCount(int count)
    {
        return count.ToString(CultureInfo.CurrentCulture);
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
}
