using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Screenbox.Controls;

public sealed partial class CastControl : UserControl
{
    internal CastControlViewModel ViewModel => (CastControlViewModel)DataContext;

    private CastControl()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<CastControlViewModel>();
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CastControlViewModel.HasNoDevices) && ViewModel.HasNoDevices)
            {
                AnnouncementHelper.Announce(this, $"{Strings.Resources.CastNoDevices}. {Strings.Resources.CastNoDevicesHelp}");
            }
        };
    }

    private Visibility GetSearchingVisibility(bool hasDevices, bool hasNoDevices) =>
        hasDevices || hasNoDevices ? Visibility.Collapsed : Visibility.Visible;

    private void SearchAgainButton_OnClick(object sender, RoutedEventArgs e)
    {
        // The button goes as the search starts, and the focus has to stay inside the flyout.
        Focus(FocusState.Programmatic);
        ViewModel.SearchAgainCommand.Execute(null);
    }

    public static Flyout GetFlyout()
    {
        Flyout flyout = new();
        CastControl control = new();
        flyout.Content = control;
        flyout.Opened += (_, _) => control.ViewModel.StartDiscovering();
        flyout.Closed += (_, _) => control.ViewModel.StopDiscovering();
        return flyout;
    }
}
