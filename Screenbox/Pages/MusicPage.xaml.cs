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
using Windows.UI.Xaml.Shapes;
using Windows.UI.Xaml.Navigation;
using NavigationView = Microsoft.UI.Xaml.Controls.NavigationView;
using NavigationViewSelectionChangedEventArgs = Microsoft.UI.Xaml.Controls.NavigationViewSelectionChangedEventArgs;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace Screenbox.Pages;

/// <summary>
/// An empty page that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class MusicPage : Page, IContentFrame
{
    public object? FrameContent => ContentFrame.Content;
    public Type ContentSourcePageType => ContentFrame.SourcePageType;
    public bool CanGoBack => ContentFrame.CanGoBack;

    internal MusicPageViewModel ViewModel => (MusicPageViewModel)DataContext;

    internal CommonViewModel Common { get; }

    private static readonly FontWeight TabWeight = new() { Weight = 400 };
    private static readonly FontWeight SelectedTabWeight = new() { Weight = 800 };

    private readonly Dictionary<string, Type> _pages;
    private readonly LibraryFolderHeader _header;

    public MusicPage()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<MusicPageViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        _header = new LibraryFolderHeader(ContentFrame, FolderCountText, FolderCountShortText, FolderCountHost,
            HeaderNewCategoryButton, () => ViewModel.HasContent);

        _pages = new Dictionary<string, Type>
        {
            { "songs", typeof(SongsPage) },
            { "artists", typeof(ArtistsPage) },
            { "albums", typeof(AlbumsPage) },
            { "folders", typeof(FolderViewPage) }
        };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (Common.NavigationStates.TryGetValue(typeof(MusicPage), out string? navigationState))
        {
            ContentFrame.SetNavigationState(navigationState);
            UpdateSelectedNavItem(ContentSourcePageType);
            _header.Observe();
        }
        else
        {
            LibraryNavView.SelectedItem = LibraryNavView.MenuItems[0];
        }

        ViewModel.UpdateSongs();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        Common.NavigationStates[typeof(MusicPage)] = ContentFrame.GetNavigationState();
        if (ContentFrame.Content is FolderViewPage page)
        {
            page.ViewModel.OnNavigatedFrom();
        }

        _header.Stop();
    }

    public void GoBack()
    {
        ContentFrame.GoBack();
    }

    /// <summary>Scrolls the open tab back to its top.</summary>
    public void ReturnToTop() => ScrollHelper.ScrollToTop(ContentFrame);

    public void NavigateContent(Type pageType, object? parameter)
    {
        ContentFrame.Navigate(pageType, parameter);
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
        UpdateTab(SongsTabText, SongsTabUnderline, selectedTag == (string)SongsMenuItem.Tag);
        UpdateTab(AlbumsTabText, AlbumsTabUnderline, selectedTag == (string)AlbumsMenuItem.Tag);
        UpdateTab(ArtistsTabText, ArtistsTabUnderline, selectedTag == (string)ArtistsMenuItem.Tag);
        UpdateTab(FoldersTabText, FoldersTabUnderline, selectedTag == (string)FoldersMenuItem.Tag);

        static void UpdateTab(TextBlock text, Rectangle underline, bool selected)
        {
            text.FontWeight = selected ? SelectedTabWeight : TabWeight;
            underline.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void NavView_Navigate(string navItemTag)
    {
        Type? pageType = _pages.GetValueOrDefault(navItemTag);
        // Get the page type before navigation so you can prevent duplicate
        // entries in the backstack.
        Type? preNavPageType = ContentFrame.CurrentSourcePageType;

        // Only navigate if the selected page isn't currently loaded.
        if (!(pageType is null) && !Type.Equals(preNavPageType, pageType))
        {
            // The folder page reads the library from a string so the frame can still save its navigation state.
            ContentFrame.Navigate(pageType, pageType == typeof(FolderViewPage) ? "MusicLibrary" : null,
                new SuppressNavigationTransitionInfo());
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
