using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Screenbox.Core.Models;

namespace Screenbox.Core.Helpers;

/// <summary>What a video file is, as far as its name and folders tell.</summary>
public enum MediaNameKind
{
    /// <summary>A numbered episode of a series.</summary>
    Episode,

    /// <summary>A film, or any video that is not numbered.</summary>
    Film,

    /// <summary>An opening, ending, trailer or other extra of a series.</summary>
    Extra
}

/// <summary>A video's name as every screen and Discord show it.</summary>
/// <param name="Kind">What the video is.</param>
/// <param name="Line">The one-line name, such as "Kestrel Road, S1 E3". Never a file name.</param>
/// <param name="Series">The series or film the video belongs to, if known.</param>
/// <param name="EpisodeTitle">The episode's own title, if the file has one.</param>
public sealed record MediaName(MediaNameKind Kind, string Line, string? Series, string? EpisodeTitle);

/// <summary>
/// Names videos by their show and episode rather than their file. Pure logic with no I/O, shared by the app's screens
/// and Discord so both use the same words.
/// </summary>
public static partial class MediaNames
{
    /// <summary>How far above a file the folders are read.</summary>
    public const int MaxFolderDepth = 32;

    // "Season 2", "Show Season 2" and "Show 2nd Season" all name season 2.
    [GeneratedRegex(@"(?:^|\s)(?:Season\s*(\d{1,2})|(\d{1,2})(?:st|nd|rd|th)\s+Season)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonFolderRegex();

    /// <summary>Names a file from its path, the library's folders and the user's custom folder titles.</summary>
    /// <param name="path">The file's full path.</param>
    /// <param name="libraryRoots">The library's folders.</param>
    /// <param name="folderTitles">Custom titles by folder path.</param>
    public static MediaName Describe(string path, IReadOnlySet<string> libraryRoots, IReadOnlyDictionary<string, string> folderTitles)
    {
        (IReadOnlyList<string> paths, bool inLibrary) = ShowFolders.Walk(path, libraryRoots, MaxFolderDepth);
        List<string> folders = new(paths.Count);
        foreach (string folder in paths) folders.Add(Path.GetFileName(folder));
        int seriesIndex = FindSeriesFolder(folders);
        string? customTitle = seriesIndex >= 0 && folderTitles.TryGetValue(paths[seriesIndex], out string? title) ? title : null;
        return Describe(Path.GetFileName(path), folders, inLibrary, customTitle);
    }

    /// <summary>Names a file from its name and the folders above it.</summary>
    /// <param name="fileName">The file's name, with its extension.</param>
    /// <param name="folders">The folders above the file, nearest first, up to but not including the library folder.</param>
    /// <param name="isInLibrary">True when the file is inside a library folder.</param>
    /// <param name="customTitle">The series folder's custom title, if it has one.</param>
    public static MediaName Describe(string fileName, IReadOnlyList<string> folders, bool isInLibrary, string? customTitle)
    {
        EpisodeInfo episode = EpisodeInfoParser.Parse(fileName, folders.Count > 0 ? folders[0] : null);
        int seriesIndex = FindSeriesFolder(folders);

        // "Kestrel Road Season 2" names the series "Kestrel Road". A custom title is the user's own word, kept whole.
        string? folderSeries = seriesIndex < 0 ? null
            : isInLibrary ? NonEmpty(customTitle) ?? NonEmpty(SeriesNameNormalizer.Normalize(folders[seriesIndex]))
            : NonEmpty(SeriesNameNormalizer.Normalize(folders[seriesIndex]));
        string clean = EpisodeInfoParser.CleanTitle(fileName);

        // An opening in Show\NCOP & NCED\Season 1 is an extra even though its own folder is a season folder.
        bool inExtrasFolder = false;
        for (int i = 0; i < (seriesIndex < 0 ? folders.Count : seriesIndex); i++)
        {
            inExtrasFolder |= SeriesNameNormalizer.IsNonSeriesFolder(folders[i]);
        }

        // An extra is never numbered as an episode of its series: "Mini - S01E01" in Extras is not episode 1.
        // An OVA numbered in a folder of its own, such as Show OVA\Show OVA - 01, is an episode of that folder.
        // A file numbered S00E02 is a numbered special of the series, wherever it sits, so it keeps its number.
        bool isNumberedSpecial = episode.Season == 0 && episode.Episode is not null;
        if (!isNumberedSpecial && (inExtrasFolder || (episode.IsSpecial && episode.Episode is null)))
        {
            string? series = isInLibrary ? folderSeries : null;
            string label = series is null ? clean : WithoutSeriesName(clean, series);
            string line = series is null ? label : label.Length == 0 ? series : $"{series}, {label}";
            return new MediaName(MediaNameKind.Extra, line, series ?? label, null);
        }

        if (episode.Episode is not { } number)
        {
            // A custom title wins. A film alone in a folder directly inside a library folder takes that folder's name,
            // which the owner chose: a file title is often romaji or a release name. Deeper folders, such as
            // Show\Movies, hold several films, so those keep their file titles.
            string? ownFolder = isInLibrary && folders.Count == 1 && seriesIndex == 0 ? folderSeries : null;
            // A title from the file keeps its year, which the cleaning removed, so remakes stay apart.
            string film = (isInLibrary ? NonEmpty(customTitle) : null) ?? ownFolder
                ?? (EpisodeInfoParser.ParseReleaseYear(fileName) is { } year && clean.Length > 0 ? $"{clean} ({year})" : clean);
            return new MediaName(MediaNameKind.Film, film, film, null);
        }

        // A file with no name of its own, such as Show\Season 2\Episode 4.mkv, takes its season from its folder, and so
        // does one named for its season, such as Show\Season 2\Show 2nd Season - 01.mkv, which starts again at 1. A file
        // named for the series keeps its own numbering, which is often counted across seasons: Season 2\Show - 25.mkv.
        string? fileSeries = NonEmpty(EpisodeInfoParser.ParseShowName(fileName));
        string? seriesFolderName = seriesIndex < 0 ? null : NonEmpty(SeriesNameNormalizer.Normalize(folders[seriesIndex]));
        int? seasonNumber = episode.Season;
        if (seasonNumber is null && folders.Count > 0
            && (fileSeries is null || (seriesFolderName is not null && Key(fileSeries) != Key(seriesFolderName))))
        {
            seasonNumber = SeasonOf(folders[0]);
        }

        string figure = seasonNumber is { } season
            ? string.Create(CultureInfo.InvariantCulture, $"S{season} E{number}")
            : string.Create(CultureInfo.InvariantCulture, $"E{number}");

        // Outside the library the file names the series, and the folder only when the file does not: "Episode 4.mkv".
        string? name = isInLibrary ? folderSeries ?? fileSeries : fileSeries ?? folderSeries;
        return new MediaName(MediaNameKind.Episode, name is null ? figure : $"{name}, {figure}", name, NonEmpty(episode.Title));
    }

    /// <summary>
    /// Finds the folder that names the series: the nearest one that is not a season or extras folder, so a file in
    /// <c>Show\Season 1\Extras</c> belongs to <c>Show</c>.
    /// </summary>
    /// <param name="folders">The folders above the file, nearest first.</param>
    /// <returns>The folder's index, or -1 when every folder is a season or extras folder.</returns>
    public static int FindSeriesFolder(IReadOnlyList<string> folders)
    {
        for (int i = 0; i < folders.Count; i++)
        {
            if (!HomeHeroChooser.IsSeasonOrSpecialsFolder(folders[i])) return i;
        }

        return -1;
    }

    /// <summary>
    /// Drops the series' own name from the front of an extra's title, so "Show - NCED 01" under Show reads "NCED 01".
    /// Only a name the series contains is dropped: "Show Mini - S01E01" keeps "Show Mini", which is a show of its own.
    /// </summary>
    private static string WithoutSeriesName(string title, string series)
    {
        int separator = title.IndexOf(" - ", StringComparison.Ordinal);
        string first = separator < 0 ? title : title[..separator];
        string key = Key(SeriesNameNormalizer.Normalize(first));
        if (key.Length == 0 || !Key(series).Contains(key, StringComparison.Ordinal)) return title;
        string rest = separator < 0 ? string.Empty : title[(separator + 3)..];

        // "Show 2nd Season - NCED" keeps its season, or it reads the same as the first season's NCED.
        return SeasonOf(first) is { } season && rest.Length > 0 ? string.Create(CultureInfo.InvariantCulture, $"S{season} {rest}") : rest;
    }

    // Letters and digits only, lower case, so "Harbourlights" and "Harbour Lights" are the same name.
    private static string Key(string name)
    {
        StringBuilder key = new(name.Length);
        foreach (char c in name)
        {
            if (char.IsLetterOrDigit(c)) key.Append(char.ToLowerInvariant(c));
        }

        return key.ToString();
    }

    private static string? NonEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static int? SeasonOf(string folder) =>
        SeasonFolderRegex().Match(folder) is { Success: true } match
            ? int.Parse(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value, CultureInfo.InvariantCulture)
            : null;
}
