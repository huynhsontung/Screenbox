using System;
using CommunityToolkit.WinUI.Animations;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media.Animation;

namespace Screenbox.Helpers;

internal static class MotionHelper
{
    /// <summary>
    /// Gets a value that indicates whether the app may animate: Windows' Animation effects setting, or the app's own
    /// Reduce motion once the user stops following Windows. It is read each time, because both can change while the app
    /// is open.
    /// </summary>
    public static bool IsMotionAllowed => AppearanceResources.IsMotionAllowed;

    /// <summary>Runs an action whenever <see cref="IsMotionAllowed"/> may have changed, and each time the element loads.</summary>
    public static void FollowMotion(FrameworkElement element, Action update)
    {
        element.Loaded += (_, _) =>
        {
            // Loaded can be raised twice in a row.
            AppearanceResources.MotionChanged -= update;
            AppearanceResources.MotionChanged += update;
            update();
        };
        element.Unloaded += (_, _) => AppearanceResources.MotionChanged -= update;
    }

    /// <summary>
    /// Takes an element's show and hide animations away while motion is off, so it appears and goes at once.
    /// </summary>
    public static void GateImplicitAnimations(FrameworkElement element)
    {
        ImplicitAnimationSet show = Implicit.GetShowAnimations(element);
        ImplicitAnimationSet hide = Implicit.GetHideAnimations(element);

        void Update()
        {
            // An empty set rather than null, which leaves the last animations on the element.
            Implicit.SetShowAnimations(element, IsMotionAllowed ? show : new ImplicitAnimationSet());
            Implicit.SetHideAnimations(element, IsMotionAllowed ? hide : new ImplicitAnimationSet());
        }

        Update();
        FollowMotion(element, Update);
    }

    /// <summary>
    /// Jumps to the end of a visual state's own storyboard while motion is off. Skipping transitions does not stop it.
    /// </summary>
    public static void SkipIfStill(Storyboard storyboard)
    {
        if (!IsMotionAllowed && storyboard.GetCurrentState() != ClockState.Stopped) storyboard.SkipToFill();
    }
}
