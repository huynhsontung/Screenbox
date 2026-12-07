using System;
using System.Linq;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Navigation;

using ColorChangedEventArgs = Microsoft.UI.Xaml.Controls.ColorChangedEventArgs;
using ColorPicker = Microsoft.UI.Xaml.Controls.ColorPicker;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace Screenbox.Pages;

/// <summary>
/// An empty page that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class SettingsPage : Page
{
    internal SettingsPageViewModel ViewModel => (SettingsPageViewModel)DataContext;

    internal CommonViewModel Common { get; }

    private string[] VlcCommandLineHelpTextParts { get; }

    public SettingsPage()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<SettingsPageViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();

        var helpText = Strings.Resources.VlcCommandLineHelpText;
        VlcCommandLineHelpTextParts = helpText.Contains("{0}")
            ? helpText.Split("{0}").Select(s => s.Trim()).Take(2).ToArray()
            : new[] { helpText, string.Empty };

        // Set the "System default" language option string
        var systemLanguageOption = ViewModel.AvailableLanguages[0];
        systemLanguageOption.NativeName = Strings.Resources.LanguageSystemDefault;

        ActualThemeChanged += (_, _) => UpdateAccentPreview();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        AppearanceResources.AccentChanged += UpdateAccentPreview;
        UpdateAccentPreview();
        await ViewModel.LoadLibraryLocations();
        await ViewModel.LoadFrameCaptureFolderAsync();
        await AudioVisualSelector.ViewModel.InitializeVisualizers();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        AppearanceResources.AccentChanged -= UpdateAccentPreview;
        ViewModel.OnNavigatedFrom();
    }

    private async void ManageSystemIndexingCard_Click(object sender, Windows.UI.Xaml.RoutedEventArgs e)
    {
        await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:search"));
    }

    private bool IsOption(int value, int option) => value == option;

    private Visibility DiscordStatusVisibility(bool isEnabled, DiscordStatus status) =>
        isEnabled && status != DiscordStatus.None ? Visibility.Visible : Visibility.Collapsed;

    private Visibility DiscordConnectedVisibility(DiscordStatus status) =>
        status == DiscordStatus.Connected ? Visibility.Visible : Visibility.Collapsed;

    private string DiscordStatusText(DiscordStatus status) => status switch
    {
        DiscordStatus.Connected => Strings.Resources.SettingsDiscordStatusConnected,
        DiscordStatus.DiscordNotRunning => Strings.Resources.SettingsDiscordStatusNotRunning,
        DiscordStatus.HelperFailed => Strings.Resources.SettingsDiscordStatusHelperFailed,
        _ => string.Empty
    };

    /// <summary>
    /// Shows the colours and figures for the accent in use and this page's theme: the swatches, the note when
    /// <see cref="AccentPalette"/> had to change the colour, and the two measured contrast ratios.
    /// </summary>
    private void UpdateAccentPreview()
    {
        bool isDarkTheme = ActualTheme != ElementTheme.Light;
        AccentPalette palette = AccentPalette.Create(AppearanceResources.RequestedAccent, isDarkTheme);

        EmberSwatchBrush.Color = AccentPalette.Create(AccentPalette.Ember, isDarkTheme).Accent;
        WindowsSwatchBrush.Color = AppearanceResources.WindowsAccent;
        CustomSwatchBrush.Color = AccentPalette.Resolve(AccentOption.Custom, ViewModel.CustomAccent, default);

        bool wasAdjusted = AccentAdjustedNote.Visibility == Visibility.Visible;
        AccentAdjustedText.Text = isDarkTheme ? Strings.Resources.AccentColourLightened : Strings.Resources.AccentColourDarkened;
        AccentAdjustedNote.Visibility = palette.IsAdjusted ? Visibility.Visible : Visibility.Collapsed;
        if (palette.IsAdjusted && !wasAdjusted)
        {
            // The note is a live region, which screen readers only announce when told it changed.
            FrameworkElementAutomationPeer.CreatePeerForElement(AccentAdjustedText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        LabelContrastRun.Text = Strings.Resources.ContrastRatio(palette.LabelContrast);
        PageContrastRun.Text = Strings.Resources.ContrastRatio(palette.PageContrast);
    }

    private void EmberAccentButton_Checked(object sender, RoutedEventArgs e) => ViewModel.AccentMode = (int)AccentOption.Ember;

    private void WindowsAccentButton_Checked(object sender, RoutedEventArgs e) => ViewModel.AccentMode = (int)AccentOption.Windows;

    private void CustomAccentButton_Checked(object sender, RoutedEventArgs e) => ViewModel.AccentMode = (int)AccentOption.Custom;

    private void CustomAccentButton_Click(object sender, RoutedEventArgs e)
    {
        CustomAccentPicker.Color = AccentPalette.Resolve(AccentOption.Custom, ViewModel.CustomAccent, default);
        FlyoutBase.ShowAttachedFlyout(CustomAccentButton);
    }

    private void CustomAccentPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        ViewModel.CustomAccent = AccentPalette.ToHex(args.NewColor);
    }

    private void PreviewTile_Loaded(object sender, RoutedEventArgs e)
    {
        PreviewTile.ShowAsPreview();
    }

    private void ChangeFrameCaptureLocationHyperlink_OnClick(Hyperlink sender, HyperlinkClickEventArgs args)
    {
        ViewModel.ChangeFrameCaptureLocationCommand.Execute(null);
    }
}
