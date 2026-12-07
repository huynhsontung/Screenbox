using Microsoft.Xaml.Interactivity;
using Windows.UI.Core;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Behaviors;

public sealed partial class OverflowTextToolTipBehavior : Behavior<TextBlock>
{
    protected override void OnAttached()
    {
        base.OnAttached();
        AssociatedObject.IsTextTrimmedChanged += OnIsTextTrimmedChanged;
    }

    protected override void OnDetaching()
    {
        base.OnDetaching();
        AssociatedObject.IsTextTrimmedChanged -= OnIsTextTrimmedChanged;
    }

    private static void OnIsTextTrimmedChanged(TextBlock sender, IsTextTrimmedChangedEventArgs args)
    {
        if (string.IsNullOrEmpty(sender.Text))
        {
            return;
        }

        string? desiredToolTip = sender.IsTextTrimmed ? sender.Text : null;
        if (Equals(ToolTipService.GetToolTip(sender), desiredToolTip))
        {
            return;
        }

        // Defer tooltip updates off the arrange pass to avoid re-entrant layout invalidation.
        _ = sender.Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
        {
            if (!sender.IsLoaded)
            {
                return;
            }

            string? latestToolTip = sender.IsTextTrimmed && !string.IsNullOrEmpty(sender.Text) ? sender.Text : null;
            if (!Equals(ToolTipService.GetToolTip(sender), latestToolTip))
            {
                ToolTipService.SetToolTip(sender, latestToolTip);
            }
        });
    }
}
