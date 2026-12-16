using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Screenbox.Core.Common;
using Screenbox.Core.Models;

namespace Screenbox.Core.Helpers;

/// <summary>The words Discord shows that come from the app's strings. The view layer supplies them.</summary>
/// <param name="Film">The second line for a film.</param>
/// <param name="Extra">The second line for an opening, ending, trailer or other extra.</param>
/// <param name="Playing">The small image's text while playing.</param>
/// <param name="Paused">The small image's text while paused.</param>
/// <param name="PausedAt">Turns a position such as 11:20 into the second line while paused.</param>
/// <param name="Music">The second line while music plays.</param>
/// <param name="Browsing">The first line while nothing is playing.</param>
public sealed record DiscordActivityLabels(
    string Film, string Extra, string Playing, string Paused, Func<string, string> PausedAt, string Music, string Browsing);

/// <summary>Where a file sits, and what the user has said about its folders.</summary>
/// <param name="FileName">The file's name, with its extension.</param>
/// <param name="Folders">The folders above the file, nearest first, up to but not including the library folder.</param>
/// <param name="IsInLibrary">True when the file is inside a library folder.</param>
/// <param name="CustomTitle">The series folder's custom title, if it has one.</param>
/// <param name="PosterUrl">The web address of the poster, when it came from the web.</param>
/// <param name="IsMusic">True for music, which is described by its file name alone.</param>
/// <param name="TitleTag">A song's title tag, used only when its file name is a dash name.</param>
public sealed record DiscordMediaSource(
    string FileName, IReadOnlyList<string> Folders, bool IsInLibrary, string? CustomTitle, string? PosterUrl, bool IsMusic = false,
    string? TitleTag = null);

/// <summary>What is playing.</summary>
/// <param name="IsPlaying">True while playing, false while paused.</param>
/// <param name="Position">Where playback is.</param>
/// <param name="Length">How long the file is, or zero while that is not known.</param>
public readonly record struct DiscordPlayback(bool IsPlaying, TimeSpan Position, TimeSpan Length);

/// <summary>One activity, as Discord shows it.</summary>
/// <param name="Details">The first line.</param>
/// <param name="State">The second line, if any.</param>
/// <param name="Start">When playback started, in Unix milliseconds, while playing.</param>
/// <param name="End">When playback will end, in Unix milliseconds, while playing and the length is known.</param>
/// <param name="LargeImage">The poster's web address, or the Discord application's own image key.</param>
/// <param name="LargeText">The large image's text.</param>
/// <param name="SmallImage">The play or pause image key, or none while browsing.</param>
/// <param name="SmallText">The small image's text.</param>
/// <param name="Type">Discord's activity type: 3 Watching, 2 Listening, 0 Playing.</param>
public sealed record DiscordActivity(
    string Details, string? State, long? Start, long? End, string LargeImage, string? LargeText, string? SmallImage, string? SmallText,
    int Type = DiscordActivityBuilder.WatchingType);

/// <summary>
/// Decides what Discord shows for a file. Pure logic with no I/O, so every rule can be checked without Discord.
/// </summary>
public static partial class DiscordActivityBuilder
{
    /// <summary>The most characters Discord takes in any text.</summary>
    public const int MaxTextLength = 128;

    /// <summary>The Discord application's own image, shown when no poster has a web address.</summary>
    public const string FallbackImage = "screenbox";

    // Discord refuses an image address longer than this.
    private const int MaxImageLength = 256;

    // Discord refuses a text shorter than 2 characters. A blank Braille cell pads one without showing.
    private const char Padding = '⠀';

    /// <summary>Discord's Watching activity type.</summary>
    public const int WatchingType = 3;

    /// <summary>Discord's Listening activity type.</summary>
    public const int ListeningType = 2;

    /// <summary>Discord's general activity type, shown as Playing, used while browsing.</summary>
    public const int PlayingType = 0;

    // Bracketed tags, and parentheses holding only a year or a release note. "(feat. ...)" and the like stay.
    [GeneratedRegex(@"\[[^\]]*\]|\{[^}]*\}|\(\s*(?:\d{4}|official(?:\s+music)?\s+(?:audio|video)|lyrics?(?:\s+video)?|audio|visuali[sz]er|hd|hq)\s*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TrackTagRegex();

    // Formats in capitals only, so a title word such as "Web" stays; bitrates, bit depths and sample rates in any case.
    [GeneratedRegex(@"\b(?:FLAC|MP3|AAC|ALAC|OPUS|OGG|WAV|WEB|CD|V0|Hi-Res)\b|(?i:\b\d{2,4}\s?kbps\b|\b\d{2}[\s-]?bit\b|\b\d{2,3}(?:\.\d)?\s?khz\b)", RegexOptions.CultureInvariant)]
    private static partial Regex TrackFormatRegex();

    // Parentheses or brackets left empty once the formats inside them are gone.
    [GeneratedRegex(@"\(\s*\)|\[\s*\]", RegexOptions.CultureInvariant)]
    private static partial Regex EmptyBracketsRegex();

    // Three or more words joined by dashes with no spaces: a download's address rather than a title. "Ada-Vale" is not one.
    [GeneratedRegex(@"^[\p{L}\p{N}']+(?:-[\p{L}\p{N}']+){2,}$", RegexOptions.CultureInvariant)]
    private static partial Regex DashSlugRegex();

    // Effects added to a recording. Remix and acoustic are other recordings, so they are not here.
    private const string Effects = @"slowed(?:\s*(?:\+|&|and)?\s*reverb(?:ed)?)?|reverb(?:ed)?|sped\s+up|speed\s+up|nightcore|bass\s*boosted|8d(?:\s+audio)?";

    // An effect in brackets anywhere, or a run of them at the end after a space or a dash. "Speed Up" alone stays.
    [GeneratedRegex(@"[(\[]\s*(?:" + Effects + @")\s*[)\]]|(?:\s*-\s*|\s+)(?:" + Effects + @")(?:\s+(?:" + Effects + @"))*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TrackEffectRegex();

    // A track number: zero-padded ("03 "), dotted or dashed ("3. ", "3 - "), or disc-track ("1-07 "). "99 Luftballons" keeps its number.
    [GeneratedRegex(@"^\s*(?:\d{1,2}-\d{1,3}\s+|0\d{1,2}\s*(?:[.\-]\s*)?|\d{1,3}\s*(?:\.|\s-)\s*)", RegexOptions.CultureInvariant)]
    private static partial Regex TrackNumberRegex();

    /// <summary>Builds the activity for a file.</summary>
    /// <param name="source">The file and its folders.</param>
    /// <param name="playback">Whether it is playing, and where.</param>
    /// <param name="showArtwork">Whether the poster's web address may be sent.</param>
    /// <param name="showEpisodeTitle">Whether the episode's own title may be sent.</param>
    /// <param name="labels">The app's words.</param>
    /// <param name="now">The time now, which the timestamps count from.</param>
    public static DiscordActivity Build(
        DiscordMediaSource source, DiscordPlayback playback, bool showArtwork, bool showEpisodeTitle,
        DiscordActivityLabels labels, DateTimeOffset now)
    {
        MediaName description = MediaNames.Describe(source.FileName, source.Folders, source.IsInLibrary, source.CustomTitle);

        string? state = playback.IsPlaying
            ? description.Kind switch
            {
                MediaNameKind.Film => labels.Film,
                MediaNameKind.Extra => labels.Extra,
                _ => showEpisodeTitle ? description.EpisodeTitle : null
            }
            : labels.PausedAt(Humanizer.ToDuration(playback.Position));

        (long? start, long? end) = Timestamps(playback, now);
        string largeImage = showArtwork && IsUsableImage(source.PosterUrl) ? source.PosterUrl! : FallbackImage;

        return new DiscordActivity(
            FitText(description.Line) ?? new string(Padding, 2),
            FitText(state),
            start,
            end,
            largeImage,
            FitText(description.Series),
            playback.IsPlaying ? "play" : "pause",
            FitText(playback.IsPlaying ? labels.Playing : labels.Paused) ?? string.Empty);
    }

    /// <summary>Builds the Listening activity for a music file, named by its cleaned file name.</summary>
    public static DiscordActivity BuildMusic(string fileName, DiscordPlayback playback, DiscordActivityLabels labels, DateTimeOffset now,
        string? titleTag = null)
    {
        (long? start, long? end) = Timestamps(playback, now);
        return new DiscordActivity(
            FitText(CleanTrackName(fileName, titleTag)) ?? new string(Padding, 2),
            FitText(playback.IsPlaying ? labels.Music : labels.PausedAt(Humanizer.ToDuration(playback.Position))),
            start,
            end,
            FallbackImage,
            null,
            playback.IsPlaying ? "play" : "pause",
            FitText(playback.IsPlaying ? labels.Playing : labels.Paused),
            ListeningType);
    }

    /// <summary>Builds the resting activity shown while nothing is playing or paused.</summary>
    /// <param name="labels">The app's words.</param>
    /// <param name="since">When browsing began, which Discord counts the time from.</param>
    public static DiscordActivity BuildBrowsing(DiscordActivityLabels labels, DateTimeOffset since) => new(
        FitText(labels.Browsing) ?? new string(Padding, 2),
        null,
        since.ToUnixTimeSeconds() * 1000,
        null,
        FallbackImage,
        null,
        null,
        null,
        PlayingType);

    /// <summary>
    /// A music file's name without its track number, bracketed tags, release notes such as (Official Audio), years,
    /// formats, bitrates or effects such as (Slowed + Reverb). An artist written in the name stays. A dash name such as
    /// <c>glass-weather-northfold</c> gives way to the title tag, or else becomes words. Falls back to the plain name if
    /// nothing is left.
    /// </summary>
    /// <param name="fileName">The file's name.</param>
    /// <param name="titleTag">The song's title tag, used only for a dash name.</param>
    public static string CleanTrackName(string fileName, string? titleTag = null)
    {
        string name = System.IO.Path.GetFileNameWithoutExtension(fileName).Replace('_', ' ');
        if (DashSlugRegex().IsMatch(name))
        {
            // A tag that repeats the dash name says nothing new.
            string tag = titleTag?.Trim() ?? string.Empty;
            if (tag.Length > 0 && !string.Equals(tag, name, StringComparison.OrdinalIgnoreCase)) return CleanName(tag);

            name = string.Join(' ', name.Split('-').Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
        }

        return CleanName(name);
    }

    private static string CleanName(string name)
    {
        string clean = TrackNumberRegex().Replace(name, string.Empty);
        clean = TrackTagRegex().Replace(clean, " ");
        clean = TrackEffectRegex().Replace(clean, " ");
        clean = TrackFormatRegex().Replace(clean, " ");
        clean = EmptyBracketsRegex().Replace(clean, " ");
        clean = string.Join(' ', clean.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '-', '–');
        return clean.Length > 0 ? clean : name.Trim();
    }

    /// <summary>Writes the activity as Discord's activity object, on one line.</summary>
    public static string ToJson(DiscordActivity activity) => Write(writer => WriteActivity(writer, activity));

    /// <summary>Writes the SET_ACTIVITY command that shows an activity, or clears it when there is none.</summary>
    /// <param name="activityJson">The activity, as <see cref="ToJson"/> wrote it, or null to clear it.</param>
    /// <param name="processId">The app's process, which Discord ties the activity to.</param>
    /// <param name="nonce">A value unique to this command.</param>
    public static string ToCommand(string? activityJson, int processId, string nonce) => Write(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("cmd", "SET_ACTIVITY");
        writer.WriteStartObject("args");
        writer.WriteNumber("pid", processId);
        if (activityJson is not null)
        {
            writer.WritePropertyName("activity");
            writer.WriteRawValue(activityJson, skipInputValidation: true);
        }

        writer.WriteEndObject();
        writer.WriteString("nonce", nonce);
        writer.WriteEndObject();
    });

    private static bool IsUsableImage(string? url) =>
        url is { Length: > 0 and <= MaxImageLength }
        && Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
        && uri.Scheme == Uri.UriSchemeHttps;

    /// <summary>Trims a text to Discord's limit, pads one that is a single character, and drops an empty one.</summary>
    private static string? FitText(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Length == 1) return text + Padding;
        if (text.Length <= MaxTextLength) return text;

        // Never cut between the two halves of a character outside the Basic Multilingual Plane.
        int cut = char.IsHighSurrogate(text[MaxTextLength - 1]) ? MaxTextLength - 1 : MaxTextLength;
        return text[..cut].TrimEnd();
    }

    /// <summary>Start and end in Unix milliseconds while playing; none while paused.</summary>
    private static (long? Start, long? End) Timestamps(DiscordPlayback playback, DateTimeOffset now)
    {
        if (!playback.IsPlaying) return (null, null);

        // Whole seconds, so the same moment described twice compares equal and is not sent again.
        long startSeconds = (now - playback.Position).ToUnixTimeSeconds();
        long? end = playback.Length > TimeSpan.Zero ? (startSeconds + (long)playback.Length.TotalSeconds) * 1000 : null;
        return (startSeconds * 1000, end);
    }

    private static void WriteActivity(Utf8JsonWriter writer, DiscordActivity activity)
    {
        writer.WriteStartObject();
        writer.WriteNumber("type", activity.Type);
        writer.WriteString("details", activity.Details);
        if (activity.State is not null) writer.WriteString("state", activity.State);
        if (activity.Start is { } start)
        {
            writer.WriteStartObject("timestamps");
            writer.WriteNumber("start", start);
            if (activity.End is { } end) writer.WriteNumber("end", end);
            writer.WriteEndObject();
        }

        writer.WriteStartObject("assets");
        writer.WriteString("large_image", activity.LargeImage);
        if (activity.LargeText is not null) writer.WriteString("large_text", activity.LargeText);
        if (activity.SmallImage is not null) writer.WriteString("small_image", activity.SmallImage);
        if (activity.SmallText is not null) writer.WriteString("small_text", activity.SmallText);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static string Write(Action<Utf8JsonWriter> write)
    {
        ArrayBufferWriter<byte> buffer = new();

        // Only control characters and quotes are escaped, so Japanese titles stay readable in the helper's log.
        using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
