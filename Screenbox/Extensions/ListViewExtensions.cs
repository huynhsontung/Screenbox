using System;
using CommunityToolkit.WinUI;
using Windows.Foundation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;

namespace Screenbox.Extensions;

/// <summary>
/// Provides attached dependency properties for the <see cref="ListViewBase"/> control.
/// </summary>
public static class ListViewExtensions
{
    /// <summary>
    /// Identifies the ListViewExtensions.ItemCornerRadius XAML attached property.
    /// </summary>
    public static readonly DependencyProperty ItemCornerRadiusProperty = DependencyProperty.RegisterAttached(
        "ItemCornerRadius",
        typeof(CornerRadius?),
        typeof(ListViewExtensions),
        new PropertyMetadata(null, OnItemCornerRadiusPropertyChanged));

    /// <summary>
    /// Gets the value of the ListViewExtensions.ItemCornerRadius attached property
    /// for a <see cref="ListViewBase"/>.
    /// </summary>
    /// <param name="element">The <see cref="ListViewBase"/> from which the property value is read.</param>
    /// <returns>The radius for the corners of the item container.</returns>
    public static CornerRadius? GetItemCornerRadius(ListViewBase element)
    {
        return (CornerRadius?)element.GetValue(ItemCornerRadiusProperty);
    }

    /// <summary>
    /// Sets the value of the ListViewExtensions.ItemCornerRadius attached property
    /// for the specified <see cref="ListViewBase"/>.
    /// </summary>
    /// <param name="element">The <see cref="ListViewBase"/> for which to set the property.</param>
    /// <param name="value">The radius for the corners of the item container.</param>
    public static void SetItemCornerRadius(ListViewBase element, CornerRadius? value)
    {
        element.SetValue(ItemCornerRadiusProperty, value);
    }

    [DynamicWindowsRuntimeCast(typeof(ListViewBase))]
    private static void ListViewBase_OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ListViewBase listViewBase)
        {
            listViewBase.ContainerContentChanging -= ItemCornerRadius_OnContainerContentChanging;
            listViewBase.Unloaded -= ListViewBase_OnUnloaded;
        }
    }

    [DynamicWindowsRuntimeCast(typeof(ListViewBase))]
    private static void OnItemCornerRadiusPropertyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is ListViewBase listViewBase)
        {
            listViewBase.ContainerContentChanging -= ItemCornerRadius_OnContainerContentChanging;
            listViewBase.Unloaded -= ListViewBase_OnUnloaded;

            if (GetItemCornerRadius(listViewBase) is not null)
            {
                listViewBase.ContainerContentChanging += ItemCornerRadius_OnContainerContentChanging;
                listViewBase.Unloaded += ListViewBase_OnUnloaded;
            }
        }
    }

    private static void ItemCornerRadius_OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.Phase > 0 || args.InRecycleQueue)
            return;

        var presenter = args.ItemContainer.FindDescendant<ListViewItemPresenter>();
        if (presenter is not null && GetItemCornerRadius(sender) is { } cornerRadius)
        {
            presenter.CornerRadius = cornerRadius;
        }
    }

    /// <summary>
    /// Get index of the item where the cursor is over when a drag event occurs.
    /// </summary>
    /// Reference: https://stackoverflow.com/a/74604730/10934913
    [DynamicWindowsRuntimeCast(typeof(ListViewItem))]
    public static int GetDropIndex(this ListViewBase listView, DragEventArgs e)
    {
        var position = e.GetPosition(listView);

        foreach (var item in listView.ItemsPanelRoot.Children)
        {
            var container = item as ListViewItem;
            if (container != null)
            {
                var bounds = container.TransformToVisual(listView).TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));

                // Check to see if the bounds of the item's container intersects the drop point
                if (bounds.Contains(position))
                {
                    // Get the list view to tell us the index of the hit container
                    int dropIndex = listView.IndexFromContainer(container);

                    // If the drop point is in the lower 40% of the container, we want to insert after it
                    // The ratio is derived from WinUI 3 source code for ListViewBase drag and drop
                    double threshold = bounds.Top + (bounds.Height * 0.6);
                    return position.Y < threshold ? dropIndex : Math.Min(dropIndex + 1, listView.Items.Count);
                }
            }
        }

        // The drop occurred after the last item in the list
        return listView.Items.Count;
    }
}
