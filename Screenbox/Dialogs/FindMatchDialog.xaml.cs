using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace Screenbox.Dialogs;

/// <summary>Lets the user choose a folder's match from the metadata sources and pin it.</summary>
public sealed partial class FindMatchDialog : ContentDialog
{
    private readonly string _folderPath;
    private readonly ILogger<FindMatchDialog> _logger;

    internal FindMatchViewModel ViewModel { get; }

    private string FolderName { get; }

    private bool IsMetadataOn => !ViewModel.IsMetadataOff;

    private string OffHeader => ViewModel.HasNoSources ? Strings.Resources.FindMatchNoSourcesHeader : Strings.Resources.FindMatchMetadataOffHeader;

    private string SourceNames => JoinNames(ViewModel.Sources.Select(ProviderName).ToList());

    private string SourcesText => Strings.Resources.FindMatchSources(SourceNames);

    private string SearchingText => Strings.Resources.FindMatchSearching(SourceNames);

    public FindMatchDialog(string folderPath, string folderName)
    {
        _folderPath = folderPath;
        FolderName = folderName;
        _logger = DefaultLogging.CreateLogger<FindMatchDialog>();
        ViewModel = Ioc.Default.GetRequiredService<FindMatchViewModel>();
        InitializeComponent();
    }

    /// <summary>Shows the dialog. True when the folder's match changed, so its poster may have too.</summary>
    public async Task<bool> ShowAndApplyAsync()
    {
        await ShowAsync();
        ViewModel.CancelSearch();
        return ViewModel.Changed;
    }

    /// <summary>The line under a result's title: format, year, episodes and source, leaving out what is unknown.</summary>
    public static string Details(MetadataMatch match, string provider)
    {
        List<string> parts = [];
        if (FormatName(match.Format) is { } format) parts.Add(format);
        if (match.Year is { } year) parts.Add(year.ToString());
        if (match.Episodes is { } episodes && match.Format is not MediaFormat.Film) parts.Add(Strings.Resources.EpisodesCount(episodes));
        parts.Add(ProviderName(provider));
        return string.Join(" · ", parts);
    }

    /// <summary>What Narrator reads for a result.</summary>
    public static string Describe(MetadataMatch match, string provider, bool isCurrent) =>
        string.Join(", ", new[] { match.Title, Details(match, provider).Replace(" · ", ", "), isCurrent ? Strings.Resources.FindMatchCurrent : null }
            .Where(part => !string.IsNullOrEmpty(part)));

    /// <summary>A result's poster, decoded at the size it is shown.</summary>
    public static ImageSource? Poster(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps
            ? new BitmapImage(uri) { DecodePixelWidth = 96, DecodePixelType = DecodePixelType.Logical }
            : null;

    private static string? FormatName(MediaFormat format) => format switch
    {
        MediaFormat.TvSeries => Strings.Resources.MediaFormatTvSeries,
        MediaFormat.Film => Strings.Resources.MediaFormatFilm,
        MediaFormat.Ova => Strings.Resources.MediaFormatOva,
        MediaFormat.Ona => Strings.Resources.MediaFormatOna,
        MediaFormat.Special => Strings.Resources.MediaFormatSpecial,
        MediaFormat.Short => Strings.Resources.MediaFormatShort,
        _ => null
    };

    // Brand names, the same in every language.
    private static string ProviderName(string id) => id switch
    {
        "anilist" => "AniList",
        "jikan" => "Jikan",
        "tmdb" => "TMDB",
        _ => id
    };

    private static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        0 => string.Empty,
        1 => names[0],
        _ => Strings.Resources.ListOfTwo(string.Join(", ", names.Take(names.Count - 1)), names[^1])
    };

    // An exception escaping an async void handler ends the app with no crash record.
    private async void FindMatchDialog_OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        try
        {
            await ViewModel.LoadAsync(_folderPath, FolderName);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to load Find match.");
        }
    }

    private async void FindMatchDialog_OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        try
        {
            await ViewModel.UseSelectedAsync();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to pin the chosen match.");
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void MatchList_OnSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.Selected = MatchList.SelectedItem as FoundMatch;

    private void QueryTextBox_OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        e.Handled = true;
        ViewModel.SearchCommand.Execute(null);
    }

    private void OpenSettings_OnClick(object sender, RoutedEventArgs e)
    {
        Hide();
        Ioc.Default.GetRequiredService<INavigationService>().Navigate(typeof(SettingsPageViewModel));
    }
}
