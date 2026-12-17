using Screenbox.Core.Enums;

namespace Screenbox.Core.Helpers;

/// <summary>Chooses what the Expressive play bar has room for.</summary>
/// <remarks>
/// Each width is what the bar's parts add up to with a time past an hour, plus some room for the chapter's name. The
/// Standard bar changes at 720 px, but its buttons are smaller.
/// </remarks>
public static class PlayBarLayouts
{
    /// <summary>The width below which Audio and subtitles, Picture in picture and Full screen leave the bar.</summary>
    public const double MediumMinWidth = 930;

    private const double WideMinWidth = 1080;
    private const double NarrowMinWidth = 780;
    private const double SmallMinWidth = 600;

    /// <summary>Gets the layout for a bar of a given width.</summary>
    /// <param name="style">The Play bar setting.</param>
    /// <param name="isSmallPlayer">Whether the player is picture in picture or the mini player, which keep the Standard bar.</param>
    /// <param name="width">The width of the player's controls.</param>
    public static PlayBarLayout Get(PlayBarStyle style, bool isSmallPlayer, double width) =>
        style != PlayBarStyle.Expressive || isSmallPlayer ? PlayBarLayout.Standard : width switch
        {
            >= WideMinWidth => PlayBarLayout.Wide,
            >= MediumMinWidth => PlayBarLayout.Medium,
            >= NarrowMinWidth => PlayBarLayout.Narrow,
            >= SmallMinWidth => PlayBarLayout.Small,
            _ => PlayBarLayout.Tiny
        };

    /// <summary>Gets whether Mark in, Mark out, Save and Cancel have room for words rather than icons.</summary>
    /// <param name="width">The width of the player's controls.</param>
    /// <param name="hasLimitedAudio">Whether the choice to convert the audio sits beside them.</param>
    public static bool ShowsClipWords(double width, bool hasLimitedAudio) => width >= (hasLimitedAudio ? 1400 : 1120);

    /// <summary>Gets whether the choice to convert the audio has room for words.</summary>
    public static bool ShowsConvertWords(double width) => width >= 1130;

    /// <summary>Gets whether the sentence about the audio fits beside the choice to convert it.</summary>
    public static bool ShowsLimitedAudioWords(double width) => width >= 1760;
}
