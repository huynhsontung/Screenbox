using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;

namespace Screenbox.Helpers;

internal static class AnnouncementHelper
{
    /// <summary>Has a screen reader say something that only shows on screen, without moving the focus.</summary>
    public static void Announce(FrameworkElement element, string text)
    {
        if ((FrameworkElementAutomationPeer.FromElement(element) ?? FrameworkElementAutomationPeer.CreatePeerForElement(element)) is { } peer)
        {
            peer.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent,
                text, element.GetType().Name);
        }
    }
}
