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
    /// <param name="scale">The Bar size setting's scale: larger buttons need a wider bar.</param>
    public static PlayBarLayout Get(PlayBarStyle style, bool isSmallPlayer, double width, double scale = 1) =>
        style != PlayBarStyle.Expressive || isSmallPlayer ? PlayBarLayout.Standard : (width / scale) switch
        {
            >= WideMinWidth => PlayBarLayout.Wide,
            >= MediumMinWidth => PlayBarLayout.Medium,
            >= NarrowMinWidth => PlayBarLayout.Narrow,
            >= SmallMinWidth => PlayBarLayout.Small,
            _ => PlayBarLayout.Tiny
        };

    /// <summary>Gets how much the Bar size setting scales the play bar's buttons.</summary>
    public static double GetScale(PlayBarSizeOption size) => size switch
    {
        PlayBarSizeOption.Smallest => 0.75,
        PlayBarSizeOption.Small => 0.9,
        PlayBarSizeOption.Large => 1.25,
        _ => 1
    };

    /// <summary>Gets the size the bar has room for: a bar larger than 100% goes back to 100% where even its fewest buttons would not fit.</summary>
    public static PlayBarSizeOption GetSize(PlayBarSizeOption size, double width) =>
        width / GetScale(size) < SmallMinWidth && GetScale(size) > 1 ? PlayBarSizeOption.Default : size;

    /// <summary>Gets the size of the bar's icons. They change less than the buttons, so a smaller button has less space round its icon.</summary>
    /// <param name="size">The Bar size setting.</param>
    /// <param name="isExpressive">Whether the bar is the Expressive one, whose icons are 18 px rather than 20.</param>
    public static double GetIconSize(PlayBarSizeOption size, bool isExpressive) => size switch
    {
        PlayBarSizeOption.Smallest => isExpressive ? 16 : 18,
        PlayBarSizeOption.Small => 18,
        PlayBarSizeOption.Large => isExpressive ? 22 : 24,
        _ => isExpressive ? 18 : 20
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
