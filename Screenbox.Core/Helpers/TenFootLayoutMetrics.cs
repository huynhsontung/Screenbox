using Windows.UI.Xaml;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Provides layout spacing and sizing metrics for Desktop and TV / Ten-Foot UI modes.
/// </summary>
public static class TenFootLayoutMetrics
{
    public static readonly Thickness DesktopPagePadding = new(56, 0, 56, 0);
    public static readonly Thickness DesktopPageMinimalPadding = new(16, 0, 16, 0);
    public static readonly Thickness DesktopGridViewPagePadding = new(52, 0, 52, 0);
    public static readonly Thickness DesktopGridViewPageMinimalPadding = new(14, 0, 14, 0);
    public static readonly Thickness DesktopScrollBarMargin = new(0, 0, 0, 100);
    public static readonly Thickness DesktopBottomMargin = new(0, 0, 0, 106);
    public const double DesktopBottomPaddingHeight = 106;
    public static readonly Thickness DesktopMainContentGridPadding = new(0, 48, 0, 0);

    public static readonly Thickness TvSafePagePadding = new(48, 28, 48, 28);
    public static readonly Thickness TvSafePageMinimalPadding = new(32, 24, 32, 24);
    public static readonly Thickness TvSafeGridViewPagePadding = new(40, 24, 40, 24);
    public static readonly Thickness TvSafeGridViewPageMinimalPadding = new(32, 24, 32, 24);
    public static readonly Thickness TvSafeScrollBarMargin = new(0, 0, 0, 108);
    public static readonly Thickness TvSafeBottomMargin = new(0, 0, 0, 116);
    public const double TvSafeBottomPaddingHeight = 116;
    public static readonly Thickness TvSafeMainContentGridPadding = new(0, 24, 0, 0);

    public static Thickness GetContentPagePadding(bool isTenFootEnabled, bool isMinimal) => (isTenFootEnabled, isMinimal) switch
    {
        (true, true) => TvSafePageMinimalPadding,
        (true, false) => TvSafePagePadding,
        (false, true) => DesktopPageMinimalPadding,
        (false, false) => DesktopPagePadding
    };

    public static Thickness GetGridViewPagePadding(bool isTenFootEnabled, bool isMinimal) => (isTenFootEnabled, isMinimal) switch
    {
        (true, true) => TvSafeGridViewPageMinimalPadding,
        (true, false) => TvSafeGridViewPagePadding,
        (false, true) => DesktopGridViewPageMinimalPadding,
        (false, false) => DesktopGridViewPagePadding
    };

    public static Thickness GetMainContentGridPadding(bool isTenFootEnabled) =>
        isTenFootEnabled ? TvSafeMainContentGridPadding : DesktopMainContentGridPadding;

    public static Thickness GetHeaderNavViewMargin(bool isTenFootEnabled, bool isMinimal) => (isTenFootEnabled, isMinimal) switch
    {
        (true, true) => new Thickness(32, 24, 16, 24),
        (true, false) => new Thickness(48, 28, 16, 28),
        (false, true) => new Thickness(16, 0, 16, 0),
        (false, false) => new Thickness(56, 0, 16, 0)
    };
}
