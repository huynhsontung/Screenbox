using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Helpers;
using Screenbox.Core.Playback;
using Windows.Storage;
using Windows.Storage.Search;

namespace Screenbox.Core.Services;

/// <summary>
/// Stateless service for external subtitle file discovery and subtitle track language matching.
/// </summary>
public sealed class SubtitleService : ISubtitleService
{
    private static readonly char[] TokenSeparators =
        [' ', '.', '_', '-', '[', ']', '(', ')', '{', '}', ',', ';', '"', '\''];

    // "S01E05", "1x05", "E05", "05", "2008" or "5話", but not "1080p", "x264" or "10bit".
    private static readonly Regex NumberTokenRegex = new(
        @"^(?:s?(?<season>[0-9]{1,2})(?:ep?|x)|ep?)?(?<number>[0-9]{1,4})\p{Lo}?$",
        RegexOptions.IgnoreCase);

    // Numbers that describe the release: "DDP5.1", "TrueHD.7.1.4", "AC-3", "H.264", "10-bit" or "23.976fps".
    private static readonly Regex ReleaseNumberRegex = new(
        @"(?<![0-9])(?:[125]\.0|[2567]\.1(?:\.[24])?)(?![0-9])|AC-?3|H\.?26[456]|MPEG-?[24]|[0-9]+-?bit|[0-9.]+fps",
        RegexOptions.IgnoreCase);

    private readonly IFilesService _filesService;
    private readonly ILogger<SubtitleService> _logger;

    public SubtitleService(IFilesService filesService, ILogger<SubtitleService> logger)
    {
        _filesService = filesService;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<StorageFile>> FindSubtitlesForFileAsync(
        StorageFile sourceFile,
        StorageFileQueryResult? neighboringFilesQuery = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Array.Empty<StorageFile>();
        }

        string[] tokens = TokenizeFileName(sourceFile.Name);
        if (tokens.Length == 0)
        {
            return Array.Empty<StorageFile>();
        }

        if (neighboringFilesQuery is not null)
        {
            try
            {
                IReadOnlyList<StorageFile> files = await neighboringFilesQuery.GetFilesAsync(0, 50);
                if (cancellationToken.IsCancellationRequested)
                {
                    return Array.Empty<StorageFile>();
                }

                return MatchSubtitleCandidates(sourceFile.Name, files, f => f.Name, f => f.IsSupportedSubtitle());
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to enumerate matching subtitle files for file type '{FileType}'.", sourceFile.FileType);
                return Array.Empty<StorageFile>();
            }
        }

        // Fallback to creating a new query with subtitle filter
        // STRATEGY A: Strict "Skeleton" Match ("Iron.Man.2008" -> "Iron*Man*2008*")
        string strictPattern = string.Join("*", tokens) + "*";

        QueryOptions options = new(CommonFileQuery.DefaultQuery, FilesHelpers.SupportedSubtitleFormats)
        {
            ApplicationSearchFilter = $"System.FileName:~\"{strictPattern}\""
        };

        StorageFileQueryResult? query = await _filesService.GetNeighboringFilesQueryAsync(sourceFile, options);
        if (query is null || cancellationToken.IsCancellationRequested)
        {
            return Array.Empty<StorageFile>();
        }

        // The search filter only knows wildcards, so leave out the subtitles of other episodes here.
        IReadOnlyList<StorageFile> subtitles = MatchSubtitleCandidates(
            sourceFile.Name, await query.GetFilesAsync(0, 50), f => f.Name, f => f.IsSupportedSubtitle());

        // STRATEGY B: Fallback (Partial Tokens Match)
        // If "Iron*Man*2008*" fails, try "Iron*Man*"
        if (subtitles.Count == 0 && tokens.Length > 1 && !cancellationToken.IsCancellationRequested)
        {
            string fallbackPattern = string.Join("*", tokens.Take(Math.Min(tokens.Length - 1, 3))) + "*";
            options.ApplicationSearchFilter = $"System.FileName:~\"{fallbackPattern}\"";
            query.ApplyNewQueryOptions(options);
            subtitles = MatchSubtitleCandidates(
                sourceFile.Name, await query.GetFilesAsync(0, 50), f => f.Name, f => f.IsSupportedSubtitle());
        }

        return subtitles;
    }

    /// <inheritdoc/>
    public int FindPreferredSubtitleIndex(IReadOnlyList<SubtitleTrack> subtitleTracks, string preferredLanguages)
    {
        if (subtitleTracks.Count == 0 || string.IsNullOrEmpty(preferredLanguages))
        {
            return -1;
        }

        // If there is only one subtitle and user has a persistent language preference, select it
        if (subtitleTracks.Count == 1)
        {
            return 0;
        }

        string[] langPreferences = preferredLanguages.Split(',', StringSplitOptions.RemoveEmptyEntries);
        foreach (string language in langPreferences)
        {
            for (int i = 0; i < subtitleTracks.Count; i++)
            {
                SubtitleTrack subtitleTrack = subtitleTracks[i];
                // Try to match language tag first, then language name
                if (language == subtitleTrack.LanguageTag ||
                    language.Equals(subtitleTrack.Language, StringComparison.CurrentCultureIgnoreCase))
                {
                    return i;
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// Filters candidate file names to supported subtitle files matching <paramref name="sourceFileName"/>
    /// using a strict token skeleton match followed by a partial-token fallback match.
    /// </summary>
    /// <param name="sourceFileName">The video file name (with or without extension).</param>
    /// <param name="candidateFileNames">Candidate file names from the same directory.</param>
    /// <returns>The matching subtitle file names.</returns>
    public static IReadOnlyList<string> MatchSubtitleFileNames(
        string sourceFileName,
        IReadOnlyList<string> candidateFileNames)
    {
        return MatchSubtitleCandidates(
            sourceFileName,
            candidateFileNames,
            static name => name,
            static name => FilesHelpers.IsSupportedSubtitle(Path.GetExtension(name)));
    }

    private static IReadOnlyList<T> MatchSubtitleCandidates<T>(
        string sourceFileName,
        IReadOnlyList<T> candidates,
        Func<T, string> nameSelector,
        Func<T, bool> isSubtitlePredicate)
    {
        string[] tokens = TokenizeFileName(sourceFileName);
        if (tokens.Length == 0 || candidates.Count == 0)
        {
            return Array.Empty<T>();
        }

        T[] subtitles = candidates
            .Where(c => isSubtitlePredicate(c) && !HaveDifferentNumbers(sourceFileName, nameSelector(c)))
            .ToArray();

        // A number has to match as a whole: "2" is not part of "12" or "20", but the same as "02".
        List<string> escapedTokens = tokens
            .Select(t => (char.IsAsciiDigit(t[0]) ? "(?<![0-9])0*" : string.Empty) +
                         Regex.Escape(Regex.Replace(t, "^0+(?=[0-9])", string.Empty)) +
                         (char.IsAsciiDigit(t[^1]) ? "(?![0-9])" : string.Empty))
            .ToList();

        // STRATEGY A: Strict "Skeleton" Match
        string strictRegexPattern = "^" + string.Join(".*", escapedTokens) + ".*$";
        T[] matches = subtitles
            .Where(c => Regex.IsMatch(nameSelector(c), strictRegexPattern, RegexOptions.IgnoreCase))
            .ToArray();

        if (matches.Length == 0 && tokens.Length > 1)
        {
            // STRATEGY B: Fallback (Partial Tokens Match)
            string fallbackPattern = "^" + string.Join(".*", escapedTokens.Take(Math.Min(escapedTokens.Count - 1, 3))) + ".*$";
            matches = subtitles
                .Where(c => Regex.IsMatch(nameSelector(c), fallbackPattern, RegexOptions.IgnoreCase))
                .ToArray();
        }

        return matches;
    }

    /// <summary>
    /// Whether two names belong to different episodes, parts or years: each of them has a number that
    /// the other one does not have. "S01E05", "1x05", "E05" and "05" are the same number.
    /// </summary>
    private static bool HaveDifferentNumbers(string fileName, string otherFileName)
    {
        List<(int? Season, int Number)> numbers = GetNumbers(fileName);
        List<(int? Season, int Number)> otherNumbers = GetNumbers(otherFileName);
        return numbers.Any(a => !otherNumbers.Any(b => IsSame(a, b))) &&
               otherNumbers.Any(a => !numbers.Any(b => IsSame(a, b)));

        static bool IsSame((int? Season, int Number) a, (int? Season, int Number) b) =>
            a.Number == b.Number && (a.Season is null || b.Season is null || a.Season == b.Season);
    }

    private static List<(int? Season, int Number)> GetNumbers(string fileName)
    {
        return TokenizeFileName(ReleaseNumberRegex.Replace(fileName, string.Empty))
            .Select(t => NumberTokenRegex.Match(t))
            .Where(m => m.Success)
            .Select(m => (
                m.Groups["season"].Success ? int.Parse(m.Groups["season"].Value) : (int?)null,
                int.Parse(m.Groups["number"].Value)))
            .ToList();
    }

    private static string[] TokenizeFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return Array.Empty<string>();
        }

        string rawName = Path.GetFileNameWithoutExtension(fileName);
        return rawName.Split(TokenSeparators, StringSplitOptions.RemoveEmptyEntries);
    }
}
