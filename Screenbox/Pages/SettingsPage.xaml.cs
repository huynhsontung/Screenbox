using System;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Controls;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.Globalization;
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
    private const string SystemDefaultLanguage = "LanguageSystemDefault";

    internal SettingsPageViewModel ViewModel => (SettingsPageViewModel)DataContext;

    internal CommonViewModel Common { get; }

    // The view model uses an empty string for "system default". Using that value directly in the
    // ComboBox would result in a blank selected item on first launch.
    private string SelectedLanguage
    {
        get => string.IsNullOrEmpty(ViewModel.Language) ? SystemDefaultLanguage : ViewModel.Language;
        set => ViewModel.Language = value.Equals(SystemDefaultLanguage) ? string.Empty : value;
    }

    private string[] VlcCommandLineHelpTextParts { get; }

    private string[] LanguageOptions => _languageOptions;

    private static readonly string[] _languageOptions = [SystemDefaultLanguage, .. ApplicationLanguages.ManifestLanguages];

    private static readonly DependencyProperty WindowsAllowsMotionProperty = DependencyProperty.Register(
        nameof(WindowsAllowsMotion), typeof(bool), typeof(SettingsPage), new PropertyMetadata(true));

    /// <summary>Whether Windows' Animation effects setting is on, for the Follow Windows description.</summary>
    private bool WindowsAllowsMotion
    {
        get => (bool)GetValue(WindowsAllowsMotionProperty);
        set => SetValue(WindowsAllowsMotionProperty, value);
    }

    /// <summary>The drawn windows, in the order of <see cref="ColourThemeOption"/>.</summary>
    private readonly ColourThemeSwatch[] _themeSwatches;

    public SettingsPage()
    {
        this.InitializeComponent();
        DataContext = Ioc.Default.GetRequiredService<SettingsPageViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();

        var helpText = Strings.Resources.VlcCommandLineHelpText;
        VlcCommandLineHelpTextParts = helpText.Contains("{0}")
            ? helpText.Split("{0}").Select(s => s.Trim()).Take(2).ToArray()
            : new[] { helpText, string.Empty };

        _themeSwatches = [EmberThemeSwatch, MatineeThemeSwatch, SilverScreenThemeSwatch, TidepoolThemeSwatch, MosslightThemeSwatch, AfterglowThemeSwatch];
        ActualThemeChanged += (_, _) => UpdateAccentPreview();

        if (!MotionHelper.IsMotionAllowed) ContentRoot.ChildrenTransitions.Clear();
        MotionHelper.FollowMotion(this, () => WindowsAllowsMotion = AppearanceResources.WindowsAllowsMotion);
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        AppearanceResources.AccentChanged += UpdateAccentPreview;
        ViewModel.PropertyChanged += ViewModel_OnPropertyChanged;
        UpdateAccentPreview();
        await ViewModel.LoadLibraryLocations();
        await ViewModel.LoadFrameCaptureFolderAsync();
        await AudioVisualSelector.ViewModel.InitializeVisualizers();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        AppearanceResources.AccentChanged -= UpdateAccentPreview;
        ViewModel.PropertyChanged -= ViewModel_OnPropertyChanged;
        ViewModel.OnNavigatedFrom();
    }

    private string GetScanLabel(MetadataScanProgress progress) => progress.FolderCount == 0
        ? Strings.Resources.SettingsMetadataScanStarting
        : Strings.Resources.SettingsMetadataScanProgress(progress.Folder, progress.FolderCount);

    private string GetScanButtonText(bool isScanning) =>
        isScanning ? Strings.Resources.SettingsMetadataScanStop : Strings.Resources.SettingsMetadataScanNowHeader;

    private async void ManageSystemIndexingCard_Click(object sender, Windows.UI.Xaml.RoutedEventArgs e)
    {
        await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:search"));
    }

    private void ViewModel_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Moving between Dark and Ultra dark changes neither the page's theme nor the accent, but it does change the cards.
        if (e.PropertyName == nameof(SettingsPageViewModel.Theme)) UpdateThemeSwatches();
    }

    private string GetFollowMotionDescription(bool windowsAllowsMotion) =>
        windowsAllowsMotion ? Strings.Resources.SettingsFollowWindowsMotionOn : Strings.Resources.SettingsFollowWindowsMotionOff;

    private string GetReduceMotionDescription(bool followsWindows) =>
        followsWindows ? Strings.Resources.SettingsReduceMotionUnavailable : Strings.Resources.SettingsReduceMotionDescription;

    private CornerRadius GetButtonCorners(int shape) => new(ButtonShapes.GetTallControlRadius((ButtonShapeOption)shape));

    /// <summary>Draws each theme's card as the chosen app theme would show it, before the restart Ultra dark needs.</summary>
    private void UpdateThemeSwatches()
    {
        bool isDarkTheme = ActualTheme != ElementTheme.Light;
        bool isUltraDark = ThemeOptionOrder.FromIndex(ViewModel.Theme) == ThemeOption.UltraDark;
        for (int i = 0; i < _themeSwatches.Length; i++)
        {
            _themeSwatches[i].Show((ColourThemeOption)i, isDarkTheme, isUltraDark);
        }
    }

    private bool IsOption(int value, int option) => value == option;

    private double GetBarScale(int size) => PlayBarLayouts.GetScale((PlayBarSizeOption)size);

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
    /// Shows the colours and figures for the theme and accent in use: the cards, the swatches, the tile's corners, the note when
    /// <see cref="AccentPalette"/> had to change the colour, and the two measured contrast ratios.
    /// </summary>
    private void UpdateAccentPreview()
    {
        bool isDarkTheme = ActualTheme != ElementTheme.Light;
        AccentPalette palette = AppearanceResources.CreatePalette(isDarkTheme);
        var theme = (ColourThemeOption)ViewModel.ColourTheme;

        UpdateThemeSwatches();
        PreviewTile.SetPreviewCorners(ColourThemes.Get(theme).TileRadius);
        ThemeAccentSwatchBrush.Color = ColourThemes.GetColours(theme, isDarkTheme, isUltraDark: false).Accent;
        EmberSwatchBrush.Color = ColourThemes.GetColours(ColourThemeOption.Ember, isDarkTheme, isUltraDark: false).Accent;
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

    private void EmberThemeButton_Checked(object sender, RoutedEventArgs e) => ViewModel.ColourTheme = (int)ColourThemeOption.Ember;

    private void MatineeThemeButton_Checked(object sender, RoutedEventArgs e) => ViewModel.ColourTheme = (int)ColourThemeOption.Matinee;

    private void SilverScreenThemeButton_Checked(object sender, RoutedEventArgs e) => ViewModel.ColourTheme = (int)ColourThemeOption.SilverScreen;

    private void TidepoolThemeButton_Checked(object sender, RoutedEventArgs e) => ViewModel.ColourTheme = (int)ColourThemeOption.Tidepool;

    private void MosslightThemeButton_Checked(object sender, RoutedEventArgs e) => ViewModel.ColourTheme = (int)ColourThemeOption.Mosslight;

    private void AfterglowThemeButton_Checked(object sender, RoutedEventArgs e) => ViewModel.ColourTheme = (int)ColourThemeOption.Afterglow;

    private void ThemeAccentButton_Checked(object sender, RoutedEventArgs e) => ViewModel.AccentMode = (int)AccentOption.Theme;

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

    private void LanguageComboBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ApplicationLanguages.PrimaryLanguageOverride = ViewModel.Language;
    }

    private void ChangeFrameCaptureLocationHyperlink_OnClick(Hyperlink sender, HyperlinkClickEventArgs args)
    {
        ViewModel.ChangeFrameCaptureLocationCommand.Execute(null);
    }
}
