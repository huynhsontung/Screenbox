using System.Linq;
using CommunityToolkit.WinUI;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Helpers;

internal static class ScrollHelper
{
    /// <summary>
    /// Scrolls the first list inside <paramref name="root"/> that can scroll up and down back to its start. The scroll is
    /// animated so the jump reads as a return to the top, and instant when Windows has animations turned off.
    /// </summary>
    public static void ScrollToTop(DependencyObject? root)
    {
        ScrollViewer? viewer = root?.FindDescendants().OfType<ScrollViewer>().FirstOrDefault(s => s.ScrollableHeight > 0);
        viewer?.ChangeView(null, 0, null, !new UISettings().AnimationsEnabled);
    }
}
