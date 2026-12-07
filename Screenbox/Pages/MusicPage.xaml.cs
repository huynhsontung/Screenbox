using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Core;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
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
    private FolderViewPageViewModel? _observedFolders;

    public MusicPage()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<MusicPageViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();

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
            ObserveFolderCount();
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

        StopObservingFolderCount();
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

        ObserveFolderCount();
    }

    /// <summary>
    /// Follows the folder page in the frame, which is what knows how many folders the library has. The other tabs have
    /// no folders to count, so the figure goes away with them.
    /// </summary>
    private void ObserveFolderCount()
    {
        FolderViewPageViewModel? folders = (ContentFrame.Content as FolderViewPage)?.ViewModel;
        if (!ReferenceEquals(folders, _observedFolders))
        {
            StopObservingFolderCount();
            _observedFolders = folders;
            if (folders is not null)
            {
                folders.PropertyChanged += ObservedFolders_OnPropertyChanged;
            }
        }

        UpdateFolderCount();
        UpdateNewCategoryButton();
    }

    private void StopObservingFolderCount()
    {
        if (_observedFolders is not null)
        {
            _observedFolders.PropertyChanged -= ObservedFolders_OnPropertyChanged;
            _observedFolders = null;
        }
    }

    private void ObservedFolders_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FolderViewPageViewModel.FolderCount))
        {
            UpdateFolderCount();
        }
        else if (e.PropertyName == nameof(FolderViewPageViewModel.IsCategoryRoot))
        {
            UpdateNewCategoryButton();
        }
    }

    /// <summary>Categories only sort the library's own folders, so the button shows only on that list.</summary>
    private void UpdateNewCategoryButton()
    {
        HeaderNewCategoryButton.Visibility = _observedFolders?.IsCategoryRoot == true && ViewModel.HasContent
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private async void HeaderNewCategoryButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (ContentFrame.Content is FolderViewPage page)
        {
            await page.ShowNewCategoryDialogAsync();
        }
    }

    private void UpdateFolderCount()
    {
        if (_observedFolders?.FolderCount is { } count and > 0)
        {
            string label = Strings.Resources.FoldersCount(count);
            FolderCountText.Text = label;
            FolderCountShortText.Text = ItemLabelHelper.FormatCount(count);
            AutomationProperties.SetName(FolderCountShortText, label);
            FolderCountHost.Visibility = Visibility.Visible;
        }
        else
        {
            FolderCountHost.Visibility = Visibility.Collapsed;
        }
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
