using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.WinUI;
using Screenbox.Commands;
using Screenbox.Core;
using Screenbox.Core.ViewModels;
using Screenbox.Extensions;
using Screenbox.Helpers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class PlayQueueControl : UserControl
{
    public static readonly DependencyProperty IsFlyoutProperty = DependencyProperty.Register(
        "IsFlyout",
        typeof(bool),
        typeof(PlayQueueControl),
        new PropertyMetadata(false));

    public bool IsFlyout
    {
        get => (bool)GetValue(IsFlyoutProperty);
        set => SetValue(IsFlyoutProperty, value);
    }

    /// <summary>
    /// Identifies the <see cref="QueueItemsPadding"/> dependency property.
    /// </summary>
    public static readonly DependencyProperty QueueItemsPaddingProperty = DependencyProperty.Register(
        nameof(QueueItemsPadding),
        typeof(Thickness),
        typeof(PlayQueueControl),
        new PropertyMetadata(default(Thickness)));

    /// <summary>
    /// Gets or sets the amount of space around the play queue items.
    /// </summary>
    /// <value>
    /// The amount of space around the play queue items as a <see cref="Thickness"/> value.
    /// <see cref="Thickness"/> is a structure that stores dimension values using pixel measures.
    /// The default is a uniform <see cref="Thickness"/> of 0.
    /// </value>
    public Thickness QueueItemsPadding
    {
        get => (Thickness)GetValue(QueueItemsPaddingProperty);
        set => SetValue(QueueItemsPaddingProperty, value);
    }

    internal PlayQueuePanelViewModel ViewModel => (PlayQueuePanelViewModel)DataContext;

    internal CommonViewModel Common { get; }

    private readonly SelectDeselectAllCommand _selectionCommand;

    public PlayQueueControl()
    {
        this.InitializeComponent();
        MotionHelper.GateImplicitAnimations(SelectionBar);
        DataContext = Ioc.Default.GetRequiredService<PlayQueuePanelViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        _selectionCommand = new SelectDeselectAllCommand();
    }

    public async Task SmoothScrollActiveItemIntoViewAsync()
    {
        if (ViewModel.Queue.CurrentItem is null || !ViewModel.HasItems) return;
        await PlaylistListView.SmoothScrollIntoViewWithItemAsync(ViewModel.Queue.CurrentItem, ScrollItemPlacement.Center);
    }

    internal async void PlaylistListView_OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.Handled = true;
        IReadOnlyList<IStorageItem>? items = await e.DataView.GetStorageItemsAsync();
        if (items?.Count > 0)
        {
            int insertIndex = PlaylistListView.GetDropIndex(e);
            await ViewModel.EnqueueDroppedItemsAsync(items, insertIndex);
        }
    }

    internal void PlaylistListView_OnDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.AcceptedOperation = e.DataView.Contains(StandardDataFormats.StorageItems)
            ? DataPackageOperation.Copy
            : DataPackageOperation.None;
        if (e.DragUIOverride != null)
        {
            e.DragUIOverride.Caption = Strings.Resources.AddToQueue;
        }
    }

    // Intentionally only recalculate the runtime when the collection is updated,
    // without listening to duration changes on each media item for simplicity.
    private string GetSubtext(IReadOnlyCollection<QueueItemViewModel> items)
    {
        int itemsCount = items.Count;
        TimeSpan duration = GetTotalDuration(items);

        string itemsCountText = Strings.Resources.ItemsCount(itemsCount);
        string runTime = Strings.Resources.RunTime(Humanizer.ToDuration(duration));
        return $"{itemsCountText} • {runTime}";
    }

    private static TimeSpan GetTotalDuration(IReadOnlyCollection<QueueItemViewModel> items)
    {
        TimeSpan duration = TimeSpan.Zero;
        foreach (QueueItemViewModel item in items)
        {
            duration += item.Media.Duration;
        }

        return duration;
    }

    [DynamicWindowsRuntimeCast(typeof(Control))]
    private void GoToCurrentItem()
    {
        if (ViewModel.Queue.CurrentItem is not null)
        {
            PlaylistListView.SmoothScrollIntoViewWithItemAsync(ViewModel.Queue.CurrentItem, ScrollItemPlacement.Center);
            (PlaylistListView.ContainerFromItem(ViewModel.Queue.CurrentItem) as Control)?.Focus(FocusState.Programmatic);
        }
    }

    private void PlayQueue_OnLoaded(object sender, RoutedEventArgs e)
    {
        GoToCurrentItem();
    }

    private void SelectDeselectAllKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.HasItems)
        {
            ViewModel.Selection.IsSelectionModeActive = true;
            _selectionCommand.ToggleSelection(PlaylistListView);
            args.Handled = true;
        }
    }

    private bool ShouldUseMinimalState(NavigationViewDisplayMode displayMode, bool isFlyout)
    {
        return (displayMode == NavigationViewDisplayMode.Minimal) && !isFlyout;
    }
}
