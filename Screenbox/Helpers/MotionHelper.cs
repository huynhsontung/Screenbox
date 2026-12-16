using Windows.UI.ViewManagement;

namespace Screenbox.Helpers;

internal static class MotionHelper
{
    /// <summary>
    /// Gets a value that indicates whether the app may animate. It is read from Windows each time, because the user can
    /// change it while the app is open.
    /// </summary>
    public static bool IsMotionAllowed => new UISettings().AnimationsEnabled;
}
