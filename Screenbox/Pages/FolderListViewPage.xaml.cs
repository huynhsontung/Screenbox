using System;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.WinUI;
using Microsoft.Extensions.Logging;
using Screenbox.Behaviors;
using Screenbox.Core.Helpers;
using Screenbox.Core.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace Screenbox.Pages;

/// <summary>
/// An empty page that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class FolderListViewPage : Page
{
    internal FolderListViewPageViewModel ViewModel => (FolderListViewPageViewModel)DataContext;

    internal CommonViewModel Common { get; }

    private readonly ILogger<FolderListViewPage> _logger;
    private double _contentVerticalOffset;
    private ScrollViewer? _scrollViewer;

    public FolderListViewPage()
    {
        this.InitializeComponent();
        _logger = DefaultLogging.CreateLogger<FolderListViewPage>();
        DataContext = Ioc.Default.GetRequiredService<FolderListViewPageViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        ListView.ChoosingItemContainer += FolderViewOnChoosingItemContainer;
    }

    private void FolderViewOnChoosingItemContainer(ListViewBase sender, ChoosingItemContainerEventArgs args)
    {
        ListView.ChoosingItemContainer -= FolderViewOnChoosingItemContainer;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.NavigationMode == NavigationMode.Back
            && Common.TryGetPageState(nameof(FolderListViewPage), Frame.BackStackDepth, out var state)
            && state is double verticalOffset)
        {
            _contentVerticalOffset = verticalOffset;
        }

        // async void: an exception escaping here ends the process. The view model reports a folder it cannot read.
        try
        {
            await ViewModel.OnNavigatedTo(e.Parameter);
            RestoreScrollVerticalOffset();
        }
        catch (Exception ex)
        {
            _logger.LogError("Failed to load the folder list ({ExceptionType}, 0x{HResult:X8}).", ex.GetType().Name, ex.HResult);
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        ViewModel.OnNavigatedFrom();
    }

    private void RestoreScrollVerticalOffset()
    {
        if (_scrollViewer == null) return;
        if (_contentVerticalOffset > 0 && _scrollViewer.VerticalOffset == 0)
        {
            _scrollViewer.ChangeView(null, _contentVerticalOffset, null, true);
        }
    }

    private void FolderView_OnItemContextRequested(ListViewContextBehavior sender, ListViewContextRequestedEventArgs e)
    {
        if (e.Item.Content is not StorageItemViewModel content || content.Media == null)
        {
            e.Handled = true;
        }
    }

    private void ListView_OnLoaded(object sender, RoutedEventArgs e)
    {
        _scrollViewer = ListView.FindDescendant<ScrollViewer>();
        if (_scrollViewer == null) return;
        _scrollViewer.ViewChanging += ScrollViewerOnViewChanging;
    }

    private void ScrollViewerOnViewChanging(object? sender, ScrollViewerViewChangingEventArgs e)
    {
        Common.SavePageState(e.NextView.VerticalOffset, nameof(FolderListViewPage), Frame.BackStackDepth);
    }
}
