using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Core;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Navigation;
using NavigationView = Microsoft.UI.Xaml.Controls.NavigationView;
using NavigationViewSelectionChangedEventArgs = Microsoft.UI.Xaml.Controls.NavigationViewSelectionChangedEventArgs;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace Screenbox.Pages;

/// <summary>
/// An empty page that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class VideosPage : Page, IContentFrame
{
    public Type ContentSourcePageType => ContentFrame.SourcePageType;

    public object? FrameContent => ContentFrame.Content;

    public bool CanGoBack => ContentFrame.CanGoBack;

    internal VideosPageViewModel ViewModel => (VideosPageViewModel)DataContext;

    internal CommonViewModel Common { get; }

    private static readonly FontWeight TabWeight = new() { Weight = 400 };
    private static readonly FontWeight SelectedTabWeight = new() { Weight = 800 };

    private readonly Dictionary<string, Type> _pages;
    private readonly LibraryFolderHeader _header;

    public VideosPage()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<VideosPageViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        _header = new LibraryFolderHeader(ContentFrame, FolderCountText, FolderCountShortText, FolderCountHost,
            HeaderNewCategoryButton, () => ViewModel.HasVideos);

        _pages = new Dictionary<string, Type>
        {
            { "folders", typeof(FolderViewPage) },
            { "all", typeof(AllVideosPage) }
        };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (Common.NavigationStates.TryGetValue(typeof(VideosPage), out string? navigationState))
        {
            ContentFrame.SetNavigationState(navigationState);
            UpdateSelectedNavItem(ContentSourcePageType);
            _header.Observe();
        }
        else
        {
            LibraryNavView.SelectedItem = LibraryNavView.MenuItems[0];
        }

        ViewModel.UpdateVideos();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        Common.NavigationStates[typeof(VideosPage)] = ContentFrame.GetNavigationState();
        if (ContentFrame.Content is FolderViewPage page)
        {
            page.ViewModel.OnNavigatedFrom();
        }

        _header.Stop();
    }

    public void GoBack()
    {
        ContentFrame.GoBack(new SuppressNavigationTransitionInfo());
    }

    /// <summary>Scrolls the open tab back to its top.</summary>
    public void ReturnToTop() => ScrollHelper.ScrollToTop(ContentFrame);

    public void NavigateContent(Type pageType, object? parameter)
    {
        ContentFrame.Navigate(pageType, parameter, new SuppressNavigationTransitionInfo());
    }

    private void LibraryNavView_OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItemContainer is { Tag: { } tag } && tag.ToString() is { } navItemTag)
        {
            UpdateTabs(navItemTag);
            NavView_Navigate(navItemTag);
        }
    }

    private void UpdateTabs(string selectedTag)
    {
        bool foldersSelected = selectedTag == (string)FoldersMenuItem.Tag;
        FoldersTabText.FontWeight = foldersSelected ? SelectedTabWeight : TabWeight;
        FoldersTabUnderline.Visibility = foldersSelected ? Visibility.Visible : Visibility.Collapsed;
        AllVideosTabText.FontWeight = foldersSelected ? TabWeight : SelectedTabWeight;
        AllVideosTabUnderline.Visibility = foldersSelected ? Visibility.Collapsed : Visibility.Visible;
    }

    private void NavView_Navigate(string navItemTag)
    {
        Type? pageType = _pages.GetValueOrDefault(navItemTag);
        // Get the page type before navigation so you can prevent duplicate
        // entries in the backstack.
        Type? preNavPageType = ContentFrame.CurrentSourcePageType;

        // Only navigate if the selected page isn't currently loaded.
        if (pageType is not null && preNavPageType != pageType)
        {
            ContentFrame.Navigate(pageType, "VideosLibrary", new SuppressNavigationTransitionInfo());
        }
    }

    private void ContentFrame_OnNavigated(object sender, NavigationEventArgs e)
    {
        if (e.SourcePageType != null)
        {
            UpdateSelectedNavItem(e.SourcePageType);
        }

        _header.Observe();
    }

    private async void HeaderNewCategoryButton_OnClick(object sender, RoutedEventArgs e)
    {
        await _header.ShowNewCategoryDialogAsync();
    }

    private void UpdateSelectedNavItem(Type sourcePageType)
    {
        KeyValuePair<string, Type> item = _pages.FirstOrDefault(p => p.Value == sourcePageType);

        Microsoft.UI.Xaml.Controls.NavigationViewItem? selectedItem = LibraryNavView.MenuItems
            .OfType<Microsoft.UI.Xaml.Controls.NavigationViewItem>()
            .FirstOrDefault(n => n.Tag.Equals(item.Key));

        LibraryNavView.SelectedItem = selectedItem;
        if (item.Key is not null)
        {
            UpdateTabs(item.Key);
        }
    }
}
