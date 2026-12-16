using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Screenbox.Core.Models;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Extracts season, episode, title and specials classification from a media filename.
/// Pure logic with no I/O so the rules can be verified against a real corpus without a host.
/// </summary>
public static partial class EpisodeInfoParser
{
    private static readonly string[] SpecialMarkers =
        ["ncop", "nced", "oad", "ova", "special", "creditless", "trailer"];

    // Openings and endings named "OP", "ED2" or "NCOP1". Capitals only, so a title such as "Ed" is not one.
    [GeneratedRegex(@"\b(?:NC)?(?:OP|ED)\d{0,2}\b", RegexOptions.CultureInvariant)]
    private static partial Regex OpeningOrEndingRegex();

    // "Show - Season 1 (3)" numbers its episodes in brackets, which StripTrailingTags would remove.
    [GeneratedRegex(@"\bSeason\s*(\d{1,2})\s*\((\d{1,4})\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonBracketEpisodeRegex();

    // "Episode 3" and "Episode (3)" become "- 3", which the separated-number rule below reads.
    [GeneratedRegex(@"\bEpisode\s*\(?(\d{1,4})\)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EpisodeWordRegex();

    [GeneratedRegex(@"[Ss](\d{1,2})[Ee](\d{1,4})", RegexOptions.CultureInvariant)]
    private static partial Regex SeasonEpisodeRegex();

    [GeneratedRegex(@"(\d{1,2})[xX](\d{1,4})", RegexOptions.CultureInvariant)]
    private static partial Regex SeasonXEpisodeRegex();

    // A bare number only counts when a hyphen separator precedes it. Without this rule,
    // "Mob Psycho 100" parses as episode 100 and "Jujutsu Kaisen 0" as episode zero.
    // Do NOT relax this to match trailing digits generally - two tests hold this rule in place.
    [GeneratedRegex(@"-\s*(\d{1,4})(?:[vV](\d+))?(?:\s|$|\.)", RegexOptions.CultureInvariant)]
    private static partial Regex SeparatedEpisodeRegex();

    /// <summary>
    /// Parses a filename into structured episode information.
    /// </summary>
    /// <param name="fileName">File name, with or without extension.</param>
    /// <param name="parentFolderName">
    /// Immediate parent folder name. A file inside a specials folder is a special regardless
    /// of its own name.
    /// </param>
    public static EpisodeInfo Parse(string fileName, string? parentFolderName = null)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return new EpisodeInfo(null, null, null, null, false, false);
        }

        string name = StripExtension(fileName);
        name = StripGroupPrefix(name);
        string normalized = Normalize(name);

        bool isSpecial = IsSpecialFolder(parentFolderName) || HasSpecialMarker(normalized);

        // Episode-bearing text is evaluated against the tag-stripped form, but the hyphen
        // separator rule below means a bracketed CRC (which is never preceded by a bare
        // hyphen) can never be misread as an episode number regardless of strip order.
        string withoutTags = StripTrailingTags(normalized);

        int? season = null;
        int? episode = null;
        int? version = null;
        int markerEnd = -1;

        Match sxe = SeasonEpisodeRegex().Match(withoutTags);
        Match sxxe = SeasonXEpisodeRegex().Match(withoutTags);
        Match sep = SeparatedEpisodeRegex().Match(withoutTags);

        if (sxe.Success)
        {
            season = int.Parse(sxe.Groups[1].Value);
            episode = int.Parse(sxe.Groups[2].Value);
            markerEnd = sxe.Index + sxe.Length;
        }
        else if (sxxe.Success)
        {
            season = int.Parse(sxxe.Groups[1].Value);
            episode = int.Parse(sxxe.Groups[2].Value);
            markerEnd = sxxe.Index + sxxe.Length;
        }
        else if (sep.Success)
        {
            episode = int.Parse(sep.Groups[1].Value);
            if (sep.Groups[2].Success) version = int.Parse(sep.Groups[2].Value);
            markerEnd = sep.Index + sep.Length;
        }

        string? title = markerEnd < 0 ? null : ExtractTitle(withoutTags[markerEnd..]);
        bool isMovie = episode is null && !isSpecial;

        return new EpisodeInfo(season, episode, title, version, isSpecial, isMovie);
    }

    /// <summary>
    /// Cleans a file name into a title a person would write: no extension, release group, bracketed tags, resolution,
    /// source or codec, and spaces where a scene-style name has dots. <c>Your.Name.2016.1080p.BluRay.x264-[YTS].mkv</c>
    /// becomes <c>Your Name</c>.
    /// </summary>
    /// <param name="fileName">File name, with or without extension.</param>
    public static string CleanTitle(string fileName)
    {
        string name = PrepareTitle(fileName);
        Match tags = ReleaseTagsRegex().Match(name);
        if (tags.Success && tags.Index > 0)
        {
            // A year only counts as a tag when release tags follow it, so "Blade Runner 2049" keeps its number.
            name = TrailingYearRegex().Replace(name[..tags.Index].TrimEnd(), string.Empty);
        }

        return TrimSeparators(name);
    }

    /// <summary>
    /// The release year a file name gives, as <c>Title (1981)</c> or <c>Title.1981.1080p</c>, which
    /// <see cref="CleanTitle"/> removes. Null for <c>Orbit 2049</c>, where the number is part of the title.
    /// </summary>
    /// <param name="fileName">File name, with or without extension.</param>
    public static int? ParseReleaseYear(string fileName)
    {
        string name = Normalize(StripGroupPrefix(StripExtension(fileName)));
        if (!name.Contains(' ')) name = name.Replace('.', ' ');
        Match year = BracketedYearRegex().Match(name);
        if (!year.Success)
        {
            name = StripTrailingTags(name);
            Match tags = ReleaseTagsRegex().Match(name);
            if (tags.Success && tags.Index > 0) year = TrailingYearRegex().Match(name[..tags.Index].TrimEnd());
        }

        return year.Success ? int.Parse(year.Value.Trim(' ', '(', ')'), CultureInfo.InvariantCulture) : null;
    }

    /// <summary>
    /// Reads the show's name from a file name: the clean title up to the episode marker, so
    /// <c>[Group] Show - S01E01 (1080p).mkv</c> gives <c>Show</c>. Empty when the name starts with the marker.
    /// </summary>
    /// <param name="fileName">File name, with or without extension.</param>
    public static string ParseShowName(string fileName)
    {
        string name = PrepareTitle(fileName);
        int marker = name.Length;
        foreach (Match match in (ReadOnlySpan<Match>)[SeasonEpisodeRegex().Match(name), SeasonXEpisodeRegex().Match(name), SeparatedEpisodeRegex().Match(name)])
        {
            if (match.Success && match.Index < marker) marker = match.Index;
        }

        return marker == name.Length ? CleanTitle(fileName) : TrimSeparators(name[..marker]);
    }

    private static string PrepareTitle(string fileName)
    {
        string name = Normalize(StripGroupPrefix(StripExtension(fileName)));

        // A name with no spaces at all is scene style, where dots stand in for them.
        if (!name.Contains(' ')) name = name.Replace('.', ' ');
        return StripTrailingTags(name);
    }

    private static string TrimSeparators(string name) =>
        Regex.Replace(name, @"\s+", " ", RegexOptions.CultureInvariant).Trim(' ', '-', '.', '_', ',');

    [GeneratedRegex(@"\b(?:2160p|1080p|720p|576p|480p|4k|uhd|blu-?ray|bdrip|brrip|web-?dl|web-?rip|hdtv|dvdrip|remux|x264|x265|h\.?264|h\.?265|hevc|10bit|merged)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReleaseTagsRegex();

    [GeneratedRegex(@"\s(?:19|20)\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingYearRegex();

    [GeneratedRegex(@"\((?:19|20)\d{2}\)", RegexOptions.CultureInvariant)]
    private static partial Regex BracketedYearRegex();

    private static string StripExtension(string fileName)
    {
        int dot = fileName.LastIndexOf('.');
        return dot > 0 ? fileName[..dot] : fileName;
    }

    private static string StripGroupPrefix(string name)
    {
        // "[sam] Chainsaw Man - 02" and "[DB]Kimi no Na wa." both start with a release group.
        name = name.TrimStart();
        if (!name.StartsWith('[')) return name;
        int close = name.IndexOf(']');
        return close < 0 ? name : name[(close + 1)..].TrimStart();
    }

    private static string Normalize(string name)
    {
        name = name.Replace('_', ' ')
            .Replace('–', '-')   // en-dash
            .Replace('—', '-')   // em-dash
            .Trim();
        name = SeasonBracketEpisodeRegex().Replace(name, "S$1E$2");
        return EpisodeWordRegex().Replace(name, "- $1");
    }

    private static string StripTrailingTags(string name)
    {
        // Remove bracketed and parenthesised tag groups: resolutions, codecs, CRC hashes.
        string stripped = Regex.Replace(name, @"\[[^\]]*\]", " ", RegexOptions.CultureInvariant);
        stripped = Regex.Replace(stripped, @"\([^\)]*\)", " ", RegexOptions.CultureInvariant);
        return Regex.Replace(stripped, @"\s+", " ", RegexOptions.CultureInvariant).Trim();
    }

    // The list of specials folders lives in one place: SeriesNameNormalizer, which also decides
    // that such a folder is never scraped. Keeping a second copy here invited the two to drift.
    private static bool IsSpecialFolder(string? folderName) =>
        SeriesNameNormalizer.IsNonSeriesFolder(folderName);

    private static bool HasSpecialMarker(string name)
    {
        if (OpeningOrEndingRegex().IsMatch(name)) return true;
        string lower = name.ToLowerInvariant();
        return SpecialMarkers.Any(marker =>
            Regex.IsMatch(lower, $@"\b{Regex.Escape(marker)}\b", RegexOptions.CultureInvariant));
    }

    private static string? ExtractTitle(string afterMarker)
    {
        // The title is whatever follows the episode marker.
        // "Jujutsu Kaisen - 001 - Ryoumen Sukuna" gives "Ryoumen Sukuna"
        // "Jujutsu Kaisen - 011 - Narrow-minded" gives "Narrow-minded" (not "minded")
        // "Jujutsu Kaisen - 005 - Curse Womb Must Die -II-" gives "Curse Womb Must Die -II-"
        // "Show - S01E02 - Cruelty" gives "Cruelty"
        // The leading separator goes, and so does a scene name's dot.
        string titleCandidate = afterMarker.Trim().TrimStart('-', '.', ' ');

        // Release tags are not a title: "Show.S01E01.1080p.WEB-DL" has none, and nor has "Show - 60_Merged".
        Match tags = ReleaseTagsRegex().Match(titleCandidate);
        if (tags.Success) titleCandidate = titleCandidate[..tags.Index].TrimEnd('-', '.', ' ');
        if (!titleCandidate.Contains(' ')) titleCandidate = titleCandidate.Replace('.', ' ').Trim();

        if (titleCandidate.Length == 0)
            return null;

        // Reject if it's only digits, hyphens, and whitespace, with no actual text content.
        // This filters out pure disambiguators like "-2" while preserving real titles
        // that contain hyphens, digits, or Roman numerals.
        if (titleCandidate.All(c => char.IsDigit(c) || c == '-' || char.IsWhiteSpace(c)))
            return null;

        return titleCandidate;
    }
}
