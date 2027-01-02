using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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

    // Codecs whose name is followed by separate numbers, as in "TrueHD.7.1.4", "DDP5.1", "AC-3" or "MPEG-4".
    private static readonly string[] NumberedCodecs =
        ["AAC", "AC", "Atmos", "DD", "DD+", "DDP", "DTS", "EAC", "FLAC", "LPCM", "MPEG", "Opus", "PCM", "TrueHD"];

    /// <summary>
    /// A part of a file name. Episodes, parts and years also have a <paramref name="Number"/>, and a
    /// <paramref name="Season"/> if the name tells it.
    /// </summary>
    private readonly record struct NameToken(string Text, int? Season = null, int? Number = null);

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

        List<NameToken> tokens = ParseFileName(sourceFile.Name);
        if (tokens.Count == 0)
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
        // A wildcard does not know that "05" is the same as "5", so leave out the zeros.
        string strictPattern = string.Join("*", TokenizeFileName(sourceFile.Name).Select(TrimLeadingZeros)) + "*";

        QueryOptions options = new(CommonFileQuery.DefaultQuery, FilesHelpers.SupportedSubtitleFormats)
        {
            ApplicationSearchFilter = $"System.FileName:~\"{strictPattern}\""
        };

        StorageFileQueryResult? query = await _filesService.GetNeighboringFilesQueryAsync(sourceFile, options);
        if (query is null || cancellationToken.IsCancellationRequested)
        {
            return Array.Empty<StorageFile>();
        }

        // The wildcards also find the subtitles of other episodes, so they are left out here.
        IReadOnlyList<StorageFile> subtitles = MatchSubtitleCandidates(
            sourceFile.Name, await query.GetFilesAsync(0, 50), f => f.Name, f => f.IsSupportedSubtitle());

        // STRATEGY B: Fallback (Partial Tokens Match)
        // If "Iron*Man*2008*" fails, try "Iron*Man*". "S01E05" becomes "5", to find "1x05" as well.
        if (subtitles.Count == 0 && tokens.Count > 1 && !cancellationToken.IsCancellationRequested)
        {
            string fallbackPattern = string.Join("*", tokens.Take(GetFallbackTokenCount(tokens)).Select(
                t => t.Number?.ToString(CultureInfo.InvariantCulture) ?? t.Text)) + "*";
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
        List<NameToken> sourceTokens = ParseFileName(sourceFileName);
        if (sourceTokens.Count == 0 || candidates.Count == 0)
        {
            return Array.Empty<T>();
        }

        List<(T Item, List<NameToken> Tokens)> subtitles = candidates
            .Where(isSubtitlePredicate)
            .Select(c => (Item: c, Tokens: ParseFileName(nameSelector(c))))
            .Where(c => !HaveDifferentNumbers(sourceTokens, c.Tokens))
            .ToList();

        // STRATEGY A: Strict "Skeleton" Match
        T[] matches = FindMatches(sourceTokens.Count);

        if (matches.Length == 0 && sourceTokens.Count > 1)
        {
            // STRATEGY B: Fallback (Partial Tokens Match)
            matches = FindMatches(GetFallbackTokenCount(sourceTokens));
        }

        return matches;

        T[] FindMatches(int tokenCount) => subtitles
            .Where(c => StartsWithTokens(c.Tokens, sourceTokens.Take(tokenCount)))
            .Select(c => c.Item)
            .ToArray();
    }

    private static int GetFallbackTokenCount(List<NameToken> tokens) => Math.Min(tokens.Count - 1, 3);

    /// <summary>
    /// Whether a name starts with the first of the required tokens and has the others after it in the same
    /// order. There can be more tokens in between.
    /// </summary>
    private static bool StartsWithTokens(List<NameToken> tokens, IEnumerable<NameToken> requiredTokens)
    {
        int index = 0;
        foreach (NameToken required in requiredTokens)
        {
            int match = tokens.FindIndex(index, t => IsSameToken(t, required));
            if (match < 0 || (index == 0 && match > 0))
            {
                return false;
            }

            index = match + 1;
        }

        return true;
    }

    private static bool IsSameToken(NameToken a, NameToken b)
    {
        return a.Number is null && b.Number is null
            ? a.Text.Equals(b.Text, StringComparison.OrdinalIgnoreCase)
            : a.Number == b.Number && (a.Season is null || b.Season is null || a.Season == b.Season);
    }

    /// <summary>
    /// Whether two names belong to different episodes, parts or years: each of them has a number that
    /// the other one does not have.
    /// </summary>
    private static bool HaveDifferentNumbers(List<NameToken> tokens, List<NameToken> otherTokens)
    {
        // If both names tell the season, a number in the title must not pass for the episode.
        return tokens.Exists(HasSeason) && otherTokens.Exists(HasSeason)
            ? AreDifferent(HasSeason) || AreDifferent(t => t.Number is not null && t.Season is null)
            : AreDifferent(t => t.Number is not null);

        static bool HasSeason(NameToken token) => token.Season is not null;

        bool AreDifferent(Predicate<NameToken> predicate)
        {
            List<NameToken> otherNumbers = otherTokens.FindAll(predicate);
            bool isNumberMissing = false;
            foreach (NameToken number in tokens.FindAll(predicate))
            {
                int match = otherNumbers.FindIndex(n => IsSameToken(n, number));
                if (match < 0)
                {
                    isNumberMissing = true;
                }
                else
                {
                    otherNumbers.RemoveAt(match);
                }
            }

            return isNumberMissing && otherNumbers.Count > 0;
        }
    }

    private static List<NameToken> ParseFileName(string fileName)
    {
        string[] words = TokenizeFileName(fileName);
        List<NameToken> tokens = new(words.Length);
        for (int i = 0; i < words.Length; i++)
        {
            // "S01.E05" is the same as "S01E05"
            ReadOnlySpan<char> word = words[i];
            if (TryReadNumber(ref word, "S", 2, out int season) && word.IsEmpty && i + 1 < words.Length &&
                !IsReleaseNumber(words, i + 1) && TryAddNumbers(words[i + 1], season, tokens))
            {
                i++;
            }
            else if (IsReleaseNumber(words, i) || !TryAddNumbers(words[i], null, tokens))
            {
                tokens.Add(new NameToken(words[i]));
            }
        }

        return tokens;
    }

    /// <summary>
    /// Adds the numbers of "05", "2008", "E05", "5話", "第5話", "1x05", "S01E05" or "S01E05E06".
    /// Other words with digits, such as "1080p", "x264" or "16x9", are not numbers.
    /// </summary>
    private static bool TryAddNumbers(string word, int? season, List<NameToken> tokens)
    {
        ReadOnlySpan<char> text = word;
        if (TryReadNumber(ref text, "", 2, out int first) && TryReadNumber(ref text, "x", 3, out int number) &&
            text.IsEmpty && char.IsAsciiDigit(word[^2]))
        {
            tokens.Add(new NameToken(word, first, number));
            return true;
        }

        text = word;
        if (TryReadNumber(ref text, "", 4, out number) || TryReadNumber(ref text, "第", 4, out number) ||
            TryReadNumber(ref text, "제", 4, out number))
        {
            bool isNumber = text.IsEmpty ||
                (text.Length == 1 && char.GetUnicodeCategory(text[0]) == UnicodeCategory.OtherLetter);
            if (isNumber)
            {
                tokens.Add(new NameToken(word, season, number));
            }

            return isNumber;
        }

        int count = tokens.Count;
        if (TryReadNumber(ref text, "S", 2, out number))
        {
            season = number;
        }

        while (TryReadNumber(ref text, "EP", 4, out number) || TryReadNumber(ref text, "E", 4, out number))
        {
            tokens.Add(new NameToken(word, season, number));
        }

        if (!text.IsEmpty)
        {
            tokens.RemoveRange(count, tokens.Count - count);
        }

        return tokens.Count > count;
    }

    private static bool TryReadNumber(ref ReadOnlySpan<char> text, string prefix, int maxLength, out int number)
    {
        number = 0;
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        ReadOnlySpan<char> digits = text[prefix.Length..];
        int end = digits.IndexOfAnyExceptInRange('0', '9');
        ReadOnlySpan<char> rest = end < 0 ? [] : digits[end..];
        digits = digits[..^rest.Length];
        if (digits.IsEmpty || digits.Length > maxLength)
        {
            return false;
        }

        number = int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        text = rest;
        return true;
    }

    /// <summary>
    /// Whether the word is a number that describes the release, such as the numbers in "H.264", "AC-3",
    /// "DDP5.1", "TrueHD.7.1.4", "10-bit" and "23.976fps". Only the words next to it can tell that.
    /// </summary>
    private static bool IsReleaseNumber(string[] words, int index)
    {
        string word = words[index];
        if (!word.All(char.IsAsciiDigit))
        {
            return false;
        }

        if (index + 1 < words.Length)
        {
            string next = words[index + 1];
            if (next.Equals("bit", StringComparison.OrdinalIgnoreCase) ||
                next.Equals("fps", StringComparison.OrdinalIgnoreCase) ||
                (word is "23" or "29" or "59" && next[0] == '9' && next.EndsWith("fps", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        if (word is "264" or "265" or "266")
        {
            return index > 0 && words[index - 1].Equals("H", StringComparison.OrdinalIgnoreCase);
        }

        // Go back over "7.1" and the parts of "DTS-HD.MA" and "DTS-X" to the name of the codec.
        int previous = index - 1;
        while (previous >= 0 && (IsDigit(words[previous]) || words[previous].ToUpperInvariant() is "HD" or "MA" or "X"))
        {
            previous--;
        }

        return IsDigit(word) && previous >= 0 &&
               NumberedCodecs.Contains(words[previous].TrimEnd([.. "0123456789"]), StringComparer.OrdinalIgnoreCase);

        static bool IsDigit(string word) => word.Length == 1 && char.IsAsciiDigit(word[0]);
    }

    private static string TrimLeadingZeros(string word)
    {
        return word.All(char.IsAsciiDigit) ? word.TrimStart('0').PadLeft(1, '0') : word;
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
