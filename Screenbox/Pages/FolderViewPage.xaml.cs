using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.WinUI;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using Screenbox.Behaviors;
using Screenbox.Controls;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;
using Screenbox.Core.Enums;
using Screenbox.Dialogs;
using Screenbox.Helpers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Text;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace Screenbox.Pages;

/// <summary>
/// An empty page that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class FolderViewPage : Page
{
    internal FolderViewPageViewModel ViewModel => (FolderViewPageViewModel)DataContext;

    internal CommonViewModel Common { get; }

    public Visibility HeaderVisibility { get; private set; }

    private readonly ILogger<FolderViewPage> _logger;
    private double _contentVerticalOffset;
    private ScrollViewer? _scrollViewer;
    private Windows.UI.Xaml.Controls.MenuFlyout? _folderFlyout;
    private MenuFlyoutSubItem? _moveToCategoryItem;

    // Marks a drag as a folder being moved between categories, so drops from outside the app are left alone.
    private const string FolderDragKey = "ScreenboxFolderCategoryDrag";
    private List<StorageItemViewModel> _draggedFolders = [];
    private List<GridViewItem> _draggedContainers = [];

    // A folder's artwork travels between its tile and its page. The two are different pages, so what is on its way is
    // shared. Only the last folder opened is remembered: from any other, Back shows the tile as it loads.
    private const string OpenArtKey = "ScreenboxOpenFolderArt";
    private const string CloseArtKey = "ScreenboxCloseFolderArt";
    private static BitmapImage? _travellingArt;
    private static string _travellingPath = string.Empty;

    private bool IsSelecting => FolderSelectionBar.Visibility == Visibility.Visible;

    public FolderViewPage()
    {
        this.InitializeComponent();
        _logger = DefaultLogging.CreateLogger<FolderViewPage>();
        DataContext = Ioc.Default.GetRequiredService<FolderViewPageViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        FolderView.ChoosingItemContainer += FolderViewOnChoosingItemContainer;

        // After the bindings, which this follows: a library shown from memory is grouped before they have run.
        Loading += (_, _) => UpdateItemsSource();
        ViewModel.PropertyChanged += ViewModel_OnPropertyChanged;
        ViewModel.Relisting += ViewModel_OnRelisting;
        // Ctrl+click starts choosing folders. Handled events too, because the grid handles its own presses.
        FolderView.AddHandler(PointerPressedEvent, new PointerEventHandler(FolderView_OnPointerPressed), true);
    }

    private void FolderViewOnChoosingItemContainer(ListViewBase sender, ChoosingItemContainerEventArgs args)
    {
        FolderView.ChoosingItemContainer -= FolderViewOnChoosingItemContainer;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        HeaderVisibility = e.Parameter is "VideosLibrary" or "MusicLibrary" ? Visibility.Collapsed : Visibility.Visible;
        TitleText.Visibility = HeaderVisibility;
        BreadcrumbBar.Visibility = HeaderVisibility;
        if (e.NavigationMode == NavigationMode.Back
            && Common.TryGetPageState(nameof(FolderViewPage), Frame.BackStackDepth, out var state)
            && state is double verticalOffset)
        {
            _contentVerticalOffset = verticalOffset;
        }

        // async void: an exception escaping here ends the process with no crash record. Loading a
        // folder enumerates the file system, which fails when a folder is deleted, a drive is
        // unplugged or access is revoked - that must leave an empty page, not a closed app.
        try
        {
            await ViewModel.OnNavigatedTo(e.Parameter);
            RestoreScrollVerticalOffset();

            // The folder has gone, or is further down than the grid has drawn.
            ConnectedAnimationService.GetForCurrentView().GetAnimation(CloseArtKey)?.Cancel();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load the folder view.");
        }
    }

    protected override void OnNavigatingFrom(NavigatingCancelEventArgs e)
    {
        base.OnNavigatingFrom(e);
        if (e.NavigationMode != NavigationMode.Back || !MotionHelper.IsMotionAllowed) return;
        if (GetLandedArt() is not { } art || ViewModel.BreadcrumbLocations.LastOrDefault()?.Path != _travellingPath) return;
        PrepareArt(CloseArtKey, art);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        ExitSelection();
        ViewModel.OnNavigatedFrom();
    }

    private void RestoreScrollVerticalOffset()
    {
        if (_scrollViewer == null) return;
        if (_contentVerticalOffset > 0 && _scrollViewer.VerticalOffset == 0)
        {
            _scrollViewer.ChangeView(null, _contentVerticalOffset, null, true);

            // Done once, or the end of a slow read would move a page that has since been scrolled back to its top.
            if (_scrollViewer.ScrollableHeight >= _contentVerticalOffset) _contentVerticalOffset = 0;
        }
    }

    /// <summary>Keeps the page where it is when the disk turns out to hold something new.</summary>
    private void ViewModel_OnRelisting()
    {
        if (_scrollViewer is not { VerticalOffset: > 0 }) return;
        _contentVerticalOffset = _scrollViewer.VerticalOffset;

        // Once the new tiles are in, which happens before anything queued here.
        Windows.System.DispatcherQueue.GetForCurrentThread().TryEnqueue(() =>
        {
            FolderView.UpdateLayout();
            RestoreScrollVerticalOffset();
        });
    }

    private void FolderView_OnItemClick(object sender, ItemClickEventArgs e)
    {
        // Before the command, which leaves this page at once.
        if (e.ClickedItem is StorageItemViewModel { IsFolder: true, Thumbnail: { } thumbnail } folder
            && MotionHelper.IsMotionAllowed && FindTileArt(folder) is { } art)
        {
            _travellingArt = thumbnail;
            _travellingPath = folder.Path;
            PrepareArt(OpenArtKey, art);
        }

        ViewModel.ClickCommand.Execute(e.ClickedItem);
    }

    private UIElement? FindTileArt(StorageItemViewModel item) =>
        RealisedTiles().FirstOrDefault(tile => tile.Content == item)?.FindDescendant<CommonGridViewItem>()?.Art;

    /// <summary>Gets the artwork at the top of this page, or null when neither place for it is showing.</summary>
    private UIElement? GetLandedArt()
    {
        if (ViewModel.HasPoster && PosterColumnHost.Visibility == Visibility.Visible) return PosterArt;
        return HeaderArt.Visibility == Visibility.Visible ? HeaderArt : null;
    }

    /// <summary>
    /// Takes a picture of the artwork where it is, to fly to its place on the next page: a quarter of a second that shows
    /// where the page came from, and where Back leads. It must never stop the page from opening.
    /// </summary>
    private void PrepareArt(string key, UIElement art)
    {
        try
        {
            ConnectedAnimationService service = ConnectedAnimationService.GetForCurrentView();
            service.DefaultDuration = TimeSpan.FromMilliseconds(250);
            service.DefaultEasingFunction = Window.Current.Compositor.CreateCubicBezierEasingFunction(new(0.2f, 0), new(0, 1));
            service.PrepareToAnimate(key, art).Configuration = new BasicConnectedAnimationConfiguration();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Could not prepare the folder artwork's animation.");
        }
    }

    /// <summary>Lands the pressed tile's artwork on the poster, or beside the title when the poster column is not showing.</summary>
    private void LandOpenedArt()
    {
        if (ConnectedAnimationService.GetForCurrentView().GetAnimation(OpenArtKey) is not { } animation) return;
        if (GetLandedArt() is null)
        {
            HeaderArtBrush.ImageSource = _travellingArt;
            HeaderArt.Visibility = Visibility.Visible;
        }

        UpdateLayout();
        if (GetLandedArt() is not { } art || !animation.TryStart(art)) animation.Cancel();
    }

    /// <summary>Puts the page back where it was as soon as its tiles are there, and lands the artwork of the folder just left.</summary>
    private void ShowReturn()
    {
        if (_scrollViewer is null || ViewModel.IsWaiting) return;
        FolderView.UpdateLayout();
        RestoreScrollVerticalOffset();
        if (ConnectedAnimationService.GetForCurrentView().GetAnimation(CloseArtKey) is not { } animation) return;
        if (ViewModel.Items.FirstOrDefault(item => item.IsFolder && item.Path == _travellingPath) is not { } folder) return;

        FolderView.UpdateLayout();
        if (FindTileArt(folder) is not { } art) return;

        // The tile has only just been made. Its own artwork takes over when it has been read.
        folder.Thumbnail ??= _travellingArt;
        animation.TryStart(art);
    }

    // The file menu comes out of Resources as object and is cast to a WinRT runtime class. Under
    // trimming (release builds publish with AOT) that cast can fail unless its metadata is kept.
    [DynamicWindowsRuntimeCast(typeof(Windows.UI.Xaml.Controls.MenuFlyout))]
    private void FolderView_OnItemContextRequested(ListViewContextBehavior sender, ListViewContextRequestedEventArgs e)
    {
        if (e.Item.Content is not StorageItemViewModel content)
        {
            e.Handled = true;
            return;
        }

        // Swap the flyout before the behavior shows it. Every item in ItemFlyout binds to
        // ContextItem.Media, which is null for a folder, so folders get their own menu instead
        // of the file menu with most of its entries hidden.
        sender.Flyout = content.IsFolder
            ? _folderFlyout ??= BuildFolderFlyout()
            : (Windows.UI.Xaml.Controls.MenuFlyout)Resources["ItemFlyout"];
    }

    /// <summary>
    /// Builds the folder context menu in code rather than as a XAML resource. A MenuFlyout
    /// resource that nothing in the markup references never gets its compiled bindings
    /// connected, so declaring it with x:Bind is not viable here.
    /// </summary>
    private Windows.UI.Xaml.Controls.MenuFlyout BuildFolderFlyout()
    {
        var editItem = new Windows.UI.Xaml.Controls.MenuFlyoutItem
        {
            Text = Strings.Resources.EditFolder
        };
        editItem.Click += EditFolder_OnClick;

        _findMatchItem = new Windows.UI.Xaml.Controls.MenuFlyoutItem { Text = Strings.Resources.FindMatch };
        _findMatchItem.Click += FindMatch_OnClick;

        _moveToCategoryItem = new MenuFlyoutSubItem
        {
            Text = Strings.Resources.MoveToCategory,
            Icon = new FontIcon { Glyph = "\uE8EC" }
        };

        _selectFoldersItem = MenuItem(Strings.Resources.SelectFolders, "", () =>
        {
            EnterSelection(ViewModel.ContextItem);
            return Task.CompletedTask;
        });

        var flyout = new Windows.UI.Xaml.Controls.MenuFlyout();
        flyout.Items.Add(editItem);
        flyout.Items.Add(_findMatchItem);
        flyout.Items.Add(_moveToCategoryItem);
        flyout.Items.Add(_selectFoldersItem);
        flyout.Opening += FolderFlyout_OnOpening;
        return flyout;
    }

    private Windows.UI.Xaml.Controls.MenuFlyoutItem? _selectFoldersItem;
    private Windows.UI.Xaml.Controls.MenuFlyoutItem? _findMatchItem;

    private void ViewModel_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FolderViewPageViewModel.IsGrouped))
        {
            // A new items source drops the grid's selection, so the bar would count folders it no longer holds.
            ExitSelection();
            UpdateItemsSource();
        }
        else if (e.PropertyName == nameof(FolderViewPageViewModel.IsPosterKnown) && ViewModel.IsPosterKnown)
        {
            LandOpenedArt();
        }
        else if (e.PropertyName == nameof(FolderViewPageViewModel.IsWaiting) && !ViewModel.IsWaiting)
        {
            // Not now: the view model is part way through filling the list.
            _ = Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, ShowReturn);
        }
    }

    /// <summary>Starts choosing folders at a library root, with <paramref name="first"/> already chosen.</summary>
    private void EnterSelection(StorageItemViewModel? first)
    {
        if (!ViewModel.IsCategoryRoot) return;
        FolderView.IsItemClickEnabled = false;
        // A drag started in this mode crashed the app inside Windows' own XAML (an access violation in
        // Windows.UI.Xaml, with none of this app's code on the stack), so chosen folders move with the bar's button.
        FolderView.CanDragItems = false;
        FolderView.SelectionMode = ListViewSelectionMode.Multiple;
        FolderSelectionBar.Visibility = Visibility.Visible;
        // Room after the last row for the floating bar (48 px) and its 16 px gap, so the bottom tiles can scroll clear of it.
        FolderViewFooter.Margin = new Thickness(0, 0, 0, 76);
        if (first is { IsFolder: true }) FolderView.SelectedItems.Add(first);
        UpdateSelectionBar();
    }

    private void ExitSelection()
    {
        if (!IsSelecting) return;
        FolderSelectionBar.Visibility = Visibility.Collapsed;
        FolderViewFooter.Margin = new Thickness(0);
        FolderView.SelectionMode = ListViewSelectionMode.None;
        FolderView.IsItemClickEnabled = true;
        FolderView.CanDragItems = ViewModel.IsGrouped;
    }

    private List<StorageItemViewModel> SelectedFolders() => FolderView.SelectedItems.OfType<StorageItemViewModel>().Where(item => item.IsFolder).ToList();

    /// <summary>Folders that can be chosen now: those in sections that are open.</summary>
    private List<StorageItemViewModel> SelectableFolders() =>
        (ViewModel.IsGrouped ? ViewModel.Groups.SelectMany(group => group) : ViewModel.Items).Where(item => item.IsFolder).ToList();

    private void FolderView_OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (IsSelecting || !ViewModel.IsCategoryRoot || (e.KeyModifiers & Windows.System.VirtualKeyModifiers.Control) == 0) return;
        if ((e.OriginalSource as DependencyObject)?.FindAscendantOrSelf<GridViewItem>()?.Content is not StorageItemViewModel { IsFolder: true }) return;

        // Only the mode changes here. The grid's own click, on release, then ticks the folder that was pressed.
        EnterSelection(null);
    }

    private void FolderView_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsSelecting) return;
        // Only folders have categories, so a loose file at the root is never kept in the selection.
        foreach (StorageItemViewModel file in e.AddedItems.OfType<StorageItemViewModel>().Where(item => !item.IsFolder))
        {
            FolderView.SelectedItems.Remove(file);
        }

        UpdateSelectionBar();
    }

    private void UpdateSelectionBar()
    {
        int chosen = SelectedFolders().Count;
        int all = SelectableFolders().Count;
        SelectAllFoldersBox.Content = Strings.Resources.FoldersSelected(chosen);
        SelectAllFoldersBox.IsChecked = chosen > 0 && chosen == all;
        // The count is the box's name; what it does is its help text.
        Windows.UI.Xaml.Automation.AutomationProperties.SetHelpText(SelectAllFoldersBox, Strings.Resources.SelectAll);
        MoveSelectionButton.IsEnabled = chosen > 0;
    }

    private void SelectAllFolders_OnClick(object sender, RoutedEventArgs e)
    {
        List<StorageItemViewModel> all = SelectableFolders();
        if (SelectedFolders().Count == all.Count)
        {
            FolderView.SelectedItems.Clear();
        }
        else
        {
            foreach (StorageItemViewModel folder in all.Where(folder => !FolderView.SelectedItems.Contains(folder)))
            {
                FolderView.SelectedItems.Add(folder);
            }
        }

        UpdateSelectionBar();
    }

    private void CancelSelection_OnClick(object sender, RoutedEventArgs e) => ExitSelection();

    /// <summary>Offers every category for the chosen folders, a new one made from them, and Other folders.</summary>
    private void MoveSelection_OnClick(object sender, RoutedEventArgs e)
    {
        List<StorageItemViewModel> folders = SelectedFolders();
        if (folders.Count == 0) return;

        var flyout = new Windows.UI.Xaml.Controls.MenuFlyout { Placement = Windows.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        foreach (FolderCategoryDto category in ViewModel.Categories)
        {
            string id = category.Id;
            flyout.Items.Add(MenuItem(category.Name, "", () => MoveSelectionAsync(folders, id),
                folders.Any(folder => ViewModel.GetCategoryId(folder) != id)));
        }

        if (ViewModel.Categories.Count > 0) flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(MenuItem(Strings.Resources.NewCategoryWithSelection, "", async () =>
        {
            if (await ShowCategoryDialogAsync(null, folders.Select(folder => folder.Path))) ExitSelection();
        }));
        flyout.Items.Add(MenuItem(Strings.Resources.MoveToOtherFolders, "", () => MoveSelectionAsync(folders, null),
            folders.Any(folder => ViewModel.GetCategoryId(folder) is not null)));
        flyout.ShowAt(MoveSelectionButton);
    }

    private async Task MoveSelectionAsync(IReadOnlyList<StorageItemViewModel> folders, string? categoryId)
    {
        ExitSelection();
        await ViewModel.MoveFoldersToCategoryAsync(folders, categoryId);
    }

    /// <summary>
    /// Shows sections while there are categories, and the plain list otherwise. With sections, Tab also stops at each
    /// heading's buttons, which the grid's arrow keys cannot reach.
    /// </summary>
    private void UpdateItemsSource()
    {
        FolderView.ItemsSource = ViewModel.IsGrouped ? GroupedFolders.View : ViewModel.Items;
        FolderView.TabNavigation = ViewModel.IsGrouped ? KeyboardNavigationMode.Local : KeyboardNavigationMode.Once;
        FolderView.CanDragItems = ViewModel.IsGrouped;
    }

    private void FolderView_OnDragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        // Only folders have categories; a file in Other folders stays where it is.
        List<StorageItemViewModel> folders = e.Items.OfType<StorageItemViewModel>().Where(item => item.IsFolder).ToList();
        if (!ViewModel.IsGrouped || folders.Count == 0)
        {
            e.Cancel = true;
            return;
        }

        _draggedFolders = folders;
        e.Data.Properties[FolderDragKey] = true;
        e.Data.RequestedOperation = DataPackageOperation.Move;

        // The folders stay dimmed in place until they land.
        _draggedContainers = RealisedTiles().Where(tile => tile.Content is StorageItemViewModel item && folders.Contains(item)).ToList();
        foreach (GridViewItem tile in _draggedContainers) tile.Opacity = 0.4;
    }

    // ContainerFromItem finds nothing while the grid is grouped, so tiles are found among those on screen.
    private IEnumerable<GridViewItem> RealisedTiles() =>
        FolderView.FindDescendants().OfType<GridViewItem>().Where(tile => tile.ActualHeight > 0);

    private void FolderView_OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Properties.ContainsKey(FolderDragKey) || _draggedFolders.Count == 0) return;
        e.Handled = true;

        FolderCategoryGroup? source = ViewModel.Groups.FirstOrDefault(g => g.Folders.Contains(_draggedFolders[0]));
        FolderCategoryGroup? target = FindDropGroup(e.GetPosition(FolderView));
        if (target is null || _draggedFolders.All(folder => target.Folders.Contains(folder)))
        {
            // Its own section: nothing lights up and nothing happens.
            e.AcceptedOperation = DataPackageOperation.None;
            e.DragUIOverride.IsCaptionVisible = false;
            DropHighlight.Visibility = Visibility.Collapsed;
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Move;
        e.DragUIOverride.Caption = target.IsOther
            ? Strings.Resources.TakeOutOfCategory(source?.Name ?? string.Empty)
            : Strings.Resources.MoveToCategoryCaption(target.Name);
        e.DragUIOverride.IsCaptionVisible = true;
        e.DragUIOverride.IsGlyphVisible = true;
        ShowDropHighlight(target);
    }

    private void FolderView_OnDragLeave(object sender, DragEventArgs e)
    {
        DropHighlight.Visibility = Visibility.Collapsed;
    }

    private async void FolderView_OnDrop(object sender, DragEventArgs e)
    {
        DropHighlight.Visibility = Visibility.Collapsed;
        if (!e.DataView.Properties.ContainsKey(FolderDragKey) || _draggedFolders.Count == 0) return;
        e.Handled = true;

        FolderCategoryGroup? target = FindDropGroup(e.GetPosition(FolderView));
        List<StorageItemViewModel> moving = _draggedFolders.Where(folder => target is not null && !target.Folders.Contains(folder)).ToList();
        if (target is null || moving.Count == 0) return;
        try
        {
            await ViewModel.MoveFoldersToCategoryAsync(moving, target.Id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to move a dragged folder to another category.");
        }
    }

    private void FolderView_OnDragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        DropHighlight.Visibility = Visibility.Collapsed;
        foreach (GridViewItem tile in _draggedContainers) tile.Opacity = 1;
        _draggedContainers = [];
        _draggedFolders = [];
    }

    /// <summary>
    /// The section under a point: the last heading at or above it. A section's tiles and the gaps between them all
    /// belong to the heading above, and a heading scrolled out of view belongs to the section before the first one shown.
    /// </summary>
    private FolderCategoryGroup? FindDropGroup(Point point)
    {
        List<(FolderCategoryGroup Group, double Top)> headers = RealisedHeaders();
        if (headers.Count == 0) return null;

        FolderCategoryGroup? found = null;
        foreach ((FolderCategoryGroup group, double top) in headers)
        {
            if (top <= point.Y) found = group;
        }

        if (found is not null) return found;
        int first = ViewModel.Groups.IndexOf(headers[0].Group);
        return first > 0 ? ViewModel.Groups[first - 1] : headers[0].Group;
    }

    private List<(FolderCategoryGroup Group, double Top)> RealisedHeaders() =>
        FolderView.FindDescendants().OfType<GridViewHeaderItem>()
            .Where(header => header.Content is FolderCategoryGroup && header.ActualHeight > 0)
            .Select(header => ((FolderCategoryGroup)header.Content, header.TransformToVisual(FolderView).TransformPoint(new Point(0, 0)).Y))
            .OrderBy(entry => entry.Item2)
            .ToList();

    /// <summary>Draws the outline around a section's heading and its tiles, kept inside the grid's own area.</summary>
    private void ShowDropHighlight(FolderCategoryGroup group)
    {
        GeneralTransform toCanvas = FolderView.TransformToVisual(DropHighlightCanvas);
        Rect bounds = Rect.Empty;
        foreach (GridViewHeaderItem header in FolderView.FindDescendants().OfType<GridViewHeaderItem>())
        {
            if (!ReferenceEquals(header.Content, group) || header.ActualHeight <= 0) continue;

            // The heading's own top margin is space above it, not part of the section.
            double margin = (header.ContentTemplateRoot as FrameworkElement)?.Margin.Top ?? 0;
            Rect rect = header.TransformToVisual(FolderView).TransformBounds(new Rect(0, margin, header.ActualWidth, header.ActualHeight - margin));
            bounds.Union(rect);
        }

        foreach (GridViewItem tile in RealisedTiles())
        {
            if (tile.Content is StorageItemViewModel item && group.Contains(item))
            {
                bounds.Union(tile.TransformToVisual(FolderView).TransformBounds(new Rect(0, 0, tile.ActualWidth, tile.ActualHeight)));
            }
        }

        if (bounds.IsEmpty)
        {
            DropHighlight.Visibility = Visibility.Collapsed;
            return;
        }

        double top = Math.Max(bounds.Top - 12, 0);
        double bottom = Math.Min(bounds.Bottom + 12, FolderView.ActualHeight);
        if (bottom <= top)
        {
            DropHighlight.Visibility = Visibility.Collapsed;
            return;
        }

        Point origin = toCanvas.TransformPoint(new Point(bounds.Left - 16, top));
        Canvas.SetLeft(DropHighlight, origin.X);
        Canvas.SetTop(DropHighlight, origin.Y);
        DropHighlight.Width = bounds.Width + 32;
        DropHighlight.Height = bottom - top;
        DropHighlight.Visibility = Visibility.Visible;
    }

    /// <summary>Opens the dialog for a new category. The Videos and Music pages' header buttons call this.</summary>
    public Task ShowNewCategoryDialogAsync() => ShowCategoryDialogAsync(null, SelectedFolders().Select(folder => folder.Path));

    /// <summary>Opens the category dialog. True when it saved.</summary>
    private async Task<bool> ShowCategoryDialogAsync(string? categoryId, IEnumerable<string> tickedPaths)
    {
        try
        {
            FolderCategoryDto? category = ViewModel.Categories.FirstOrDefault(c => c.Id == categoryId);
            var dialog = new FolderCategoryDialog(category?.Id, category?.Name ?? string.Empty,
                ViewModel.Items.Where(item => item.IsFolder).ToList(), ViewModel.Categories, category?.FolderPaths ?? tickedPaths);
            FolderCategoryDialogResult? result = await dialog.GetResultAsync();
            return result is not null && await ViewModel.SaveCategoryAsync(category?.Id, result.Name, result.FolderPaths);
        }
        catch (Exception ex)
        {
            // Opening a dialog while another is open throws; the categories must stay as they were.
            _logger.LogError(ex, "Failed to make or edit a folder category.");
            return false;
        }
    }

    private async void CategoryHeader_OnClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FolderCategoryGroup group) return;
        try
        {
            await ViewModel.ToggleCollapsedAsync(group);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to collapse or expand a folder category.");
        }
    }

    private void CategoryOptions_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FolderCategoryGroup { Id: { } id } group } button) return;

        var flyout = new Windows.UI.Xaml.Controls.MenuFlyout();
        flyout.Items.Add(MenuItem(Strings.Resources.EditCategory, "", () => ShowCategoryDialogAsync(id, [])));
        flyout.Items.Add(MenuItem(Strings.Resources.MoveUp, "", () => ViewModel.MoveCategoryAsync(id, -1), group.CanMoveUp));
        flyout.Items.Add(MenuItem(Strings.Resources.MoveDown, "", () => ViewModel.MoveCategoryAsync(id, 1), group.CanMoveDown));
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(MenuItem(Strings.Resources.DeleteCategory, "", () => ConfirmDeleteCategoryAsync(group)));
        flyout.ShowAt(button);
    }

    private async Task ConfirmDeleteCategoryAsync(FolderCategoryGroup group)
    {
        // Cancel is the default, so Enter cannot delete by accident.
        var dialog = new ContentDialog
        {
            Title = Strings.Resources.DeleteCategoryTitle(group.Name),
            Content = Strings.Resources.DeleteCategoryMessage(group.Folders.Count),
            PrimaryButtonText = Strings.Resources.Delete,
            CloseButtonText = Strings.Resources.Cancel,
            DefaultButton = ContentDialogButton.Close,
            Style = (Style)Application.Current.Resources["EmberContentDialogStyle"],
            Background = (Windows.UI.Xaml.Media.Brush)Application.Current.Resources["EmberSurfaceBrush"]
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && group.Id is { } id)
        {
            await ViewModel.DeleteCategoryAsync(id);
        }
    }

    /// <summary>Fills the folder menu's Move to category list for the folder it opened on.</summary>
    private void FolderFlyout_OnOpening(object? sender, object e)
    {
        // Matches come from TV and film catalogues, so only video folders have one to find.
        if (_findMatchItem is not null) _findMatchItem.Visibility = ViewModel.Library is MediaPlaybackType.Video ? Visibility.Visible : Visibility.Collapsed;
        if (_moveToCategoryItem is null) return;
        StorageItemViewModel? folder = ViewModel.ContextItem;
        _moveToCategoryItem.Items.Clear();
        _moveToCategoryItem.Visibility = ViewModel.IsCategoryRoot && folder is not null ? Visibility.Visible : Visibility.Collapsed;
        if (_selectFoldersItem is not null) _selectFoldersItem.Visibility = _moveToCategoryItem.Visibility;
        if (folder is null || !ViewModel.IsCategoryRoot) return;

        string? currentId = ViewModel.GetCategoryId(folder);
        foreach (FolderCategoryDto category in ViewModel.Categories)
        {
            bool isCurrent = category.Id == currentId;
            // Checked and heavier, so the current one is never shown by the tick alone.
            var item = new ToggleMenuFlyoutItem
            {
                Text = category.Name,
                IsChecked = isCurrent,
                FontWeight = isCurrent ? FontWeights.ExtraBold : FontWeights.Normal
            };
            string id = category.Id;
            item.Click += async (_, _) =>
            {
                if (!isCurrent) await ViewModel.MoveFolderToCategoryAsync(folder, id);
            };
            _moveToCategoryItem.Items.Add(item);
        }

        if (ViewModel.Categories.Count > 0) _moveToCategoryItem.Items.Add(new MenuFlyoutSeparator());
        _moveToCategoryItem.Items.Add(MenuItem(Strings.Resources.NewCategory, "", () => ShowCategoryDialogAsync(null, [folder.Path])));
        if (ViewModel.Categories.FirstOrDefault(c => c.Id == currentId) is { } current)
        {
            _moveToCategoryItem.Items.Add(MenuItem(Strings.Resources.TakeOutOfCategory(current.Name), "",
                () => ViewModel.MoveFolderToCategoryAsync(folder, null)));
        }
    }

    private Windows.UI.Xaml.Controls.MenuFlyoutItem MenuItem(string text, string glyph, Func<Task> action, bool isEnabled = true)
    {
        var item = new Windows.UI.Xaml.Controls.MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = isEnabled };
        item.Click += async (_, _) =>
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "A folder category menu item failed.");
            }
        };
        return item;
    }

    public static Thickness GetCategoryHeaderMargin(bool isFirst) => new(0, isFirst ? 28 : 56, 0, 20);

    public static string GetCategoryName(string name) => name.Length == 0 ? Strings.Resources.OtherFolders : name;

    /// <summary>
    /// Counts a section's folders, and any loose files beside them, such as songs saved straight into the Music library,
    /// so the number never calls a file a folder.
    /// </summary>
    public static string GetFolderCountLabel(int folders, int files) => files == 0
        ? Strings.Resources.FoldersCount(folders)
        : folders == 0
            ? Strings.Resources.FilesCount(files)
            : $"{Strings.Resources.FoldersCount(folders)}, {Strings.Resources.FilesCount(files)}";

    public static string GetCategoryHeaderName(string name, int folders, int files, bool isCollapsed) => isCollapsed
        ? Strings.Resources.CategoryHeaderCollapsed(GetCategoryName(name), GetFolderCountLabel(folders, files))
        : Strings.Resources.CategoryHeaderExpanded(GetCategoryName(name), GetFolderCountLabel(folders, files));

    public static string GetChevronGlyph(bool isCollapsed) => isCollapsed ? "" : "";

    public static string GetCategoryOptionsName(string name) => Strings.Resources.CategoryOptions(name);

    public static Visibility GetOptionsVisibility(bool isOther) => isOther ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility GetEmptyNoteVisibility(int folders, int files, bool isCollapsed) =>
        folders + files == 0 && !isCollapsed ? Visibility.Visible : Visibility.Collapsed;

    private string GetResumeLabel(string episodeNumber)
    {
        return string.IsNullOrEmpty(episodeNumber) ? Strings.Resources.Resume : Strings.Resources.ResumeEpisode(episodeNumber);
    }

    private Visibility GetResumeVisibility(bool isInProgress)
    {
        return isInProgress ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BreadcrumbBar_OnItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        ViewModel.OnBreadcrumbBarItemClicked(args.Index);
    }

    private void FolderView_OnLoaded(object sender, RoutedEventArgs e)
    {
        _scrollViewer = FolderView.FindDescendant<ScrollViewer>();
        if (_scrollViewer == null) return;
        _scrollViewer.ViewChanging += ScrollViewerOnViewChanging;
        ShowReturn();
    }

    private void ScrollViewerOnViewChanging(object? sender, ScrollViewerViewChangingEventArgs e)
    {
        Common.SavePageState(e.NextView.VerticalOffset, nameof(FolderViewPage), Frame.BackStackDepth);
    }

    // An exception escaping an async void handler terminates the app with no crash record, and
    // there is plenty here that can throw: ContentDialog.ShowAsync throws when another dialog is
    // already open, and the edit writes to the database and the artwork folder. A failed edit must
    // only leave the folder as it was.
    [DynamicWindowsRuntimeCast(typeof(StorageFolder))]
    private async void EditFolder_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            StorageItemViewModel? item = ViewModel.ContextItem;
            if (item?.StorageItem is not StorageFolder folder) return;

            // The dialog offers to remove a custom image only if there is one, so it has to be told.
            bool hasCustomImage = await ViewModel.HasManualPosterAsync(folder);
            var dialog = new EditFolderDialog(item.DisplayName, hasCustomImage);
            EditFolderResult? result = await dialog.GetResultAsync();
            if (result is null) return;

            await ViewModel.ApplyFolderEditAsync(folder, result.Title, result.Poster, result.RemovePoster);

            // The stored title and poster just changed, so bypass the per-item early-out. This also
            // re-resolves artwork after a removal, so the folder falls back to automatic artwork.
            await item.LoadArtworkAsync(force: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to edit the folder.");
        }
    }

    // The same reasons as EditFolder_OnClick above: ShowAsync throws when another dialog is open.
    [DynamicWindowsRuntimeCast(typeof(StorageFolder))]
    private async void FindMatch_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            StorageItemViewModel? item = ViewModel.ContextItem;
            if (item?.StorageItem is not StorageFolder folder) return;

            if (await new FindMatchDialog(folder.Path, folder.Name).ShowAndApplyAsync())
            {
                await item.LoadArtworkAsync(force: true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to find a match for the folder.");
        }
    }

    // The same reasons as EditFolder_OnClick above: this must leave the folder as it was if anything throws.
    private async void EditCurrentFolder_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ViewModel.CurrentFolder is not { } folder) return;

            string title = await ViewModel.GetFolderTitleAsync(folder);
            bool hasCustomImage = await ViewModel.HasManualPosterAsync(folder);
            var dialog = new EditFolderDialog(title, hasCustomImage);
            EditFolderResult? result = await dialog.GetResultAsync();
            if (result is null) return;

            await ViewModel.ApplyFolderEditAsync(folder, result.Title, result.Poster, result.RemovePoster);
            await ViewModel.LoadPosterAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to edit the current folder.");
        }
    }
}
