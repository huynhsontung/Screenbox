using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Screenbox.Core;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;
using Screenbox.Dialogs;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Navigation;

namespace Screenbox.Pages;

/// <summary>
/// Unified Network Hub page surfacing saved/pinned shares, discovered DLNA/UPnP/mDNS servers,
/// and in-app network directory browsing.
/// </summary>
public sealed partial class NetworkPage : Page, IContentFrame, IInnerFrameHost
{
    Frame IInnerFrameHost.InnerFrame => FolderViewFrame;

    public Type ContentSourcePageType => FolderViewFrame.SourcePageType;

    public object? FrameContent => FolderViewFrame.Content;

    public bool CanGoBack => ViewModel.CanGoBack || FolderViewFrame.CanGoBack;

    internal NetworkPageViewModel ViewModel => (NetworkPageViewModel)DataContext;

    internal CommonViewModel Common { get; }

    public NetworkPage()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<NetworkPageViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is IReadOnlyList<StorageFolder> or NavigationMetadata { Parameter: IReadOnlyList<StorageFolder> })
        {
            FolderViewFrame.Visibility = Visibility.Visible;
            FolderViewFrame.Navigate(typeof(FolderListViewPage), e.Parameter, new SuppressNavigationTransitionInfo());
            return;
        }

        FolderViewFrame.Visibility = Visibility.Collapsed;
        if (e.Parameter is NetworkSource or NavigationMetadata { Parameter: NetworkSource })
        {
            ViewModel.OnNavigatedTo(e.Parameter);
            return;
        }

        await ViewModel.LoadHubCommand.ExecuteAsync(null);
    }

    public void GoBack()
    {
        if (ViewModel.CanGoBack)
        {
            ViewModel.GoBackCommand.Execute(null);
            return;
        }

        if (FolderViewFrame.CanGoBack)
        {
            FolderViewFrame.GoBack(new SuppressNavigationTransitionInfo());
        }
    }

    public void NavigateContent(Type pageType, object? parameter)
    {
        FolderViewFrame.Navigate(pageType, parameter, new SuppressNavigationTransitionInfo());
    }

    private async void AddNetworkLocationButton_OnClick(object sender, RoutedEventArgs e)
    {
        await AddNetworkLocationDialog.ShowAndSaveAsync(ViewModel.AddSourceAsync);
    }

    private async void BreadcrumbBar_OnItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (FolderViewFrame.Visibility == Visibility.Visible &&
            FolderViewFrame.Content is FolderListViewPage view)
        {
            IReadOnlyList<StorageFolder> crumbs = view.ViewModel.BreadcrumbLocations.Take(args.Index + 1).ToArray();
            FolderViewFrame.Navigate(typeof(FolderListViewPage), crumbs, new SuppressNavigationTransitionInfo());
            return;
        }

        await ViewModel.GoToBreadcrumbCommand.ExecuteAsync(args.Index);
    }

    private void FolderViewFrame_OnNavigated(object sender, NavigationEventArgs e)
    {
        ViewModel.OnNavigatedTo(e.Parameter);
    }
}
