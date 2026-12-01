using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace Screenbox.Pages;

/// <summary>
/// An empty page that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class SearchResultPage : Page, IRecipient<TenFootModeChangedMessage>
{
    internal SearchResultPageViewModel ViewModel => (SearchResultPageViewModel)DataContext;

    internal CommonViewModel Common { get; }

    private double _lastPanelWidth;

    public SearchResultPage()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<SearchResultPageViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public void Receive(TenFootModeChangedMessage message)
    {
        UpdateGridItemsLayout();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is SearchResult result)
        {
            ViewModel.Load(result);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!WeakReferenceMessenger.Default.IsRegistered<TenFootModeChangedMessage>(this))
        {
            WeakReferenceMessenger.Default.Register(this);
        }

        UpdateGridItemsLayout();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        WeakReferenceMessenger.Default.UnregisterAll(this);
    }

    private void GridView_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _lastPanelWidth = e.NewSize.Width;
        UpdateGridItemsLayout();
    }

    private void UpdateGridItemsLayout()
    {
        double width = _lastPanelWidth > 0 ? _lastPanelWidth : ResultsPanel.ActualWidth;
        if (width <= 0)
        {
            return;
        }

        string widthKey = Common.IsTenFootEnabled ? "TenFootCommonGridViewItemWidth" : "CommonGridViewItemWidth";
        double itemWidth = (double)App.Current.Resources[widthKey];
        double spacing = Common.IsTenFootEnabled ? 16 : 10;
        int desiredCount = (int)(width / (itemWidth + spacing));
        ViewModel.UpdateGridItems(desiredCount);
    }
}
