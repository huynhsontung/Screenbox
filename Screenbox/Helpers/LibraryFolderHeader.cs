using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Screenbox.Core.ViewModels;
using Screenbox.Pages;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Helpers;

/// <summary>
/// Keeps a library page's header in step with the folder page in its frame: the folder count and the New category
/// button. The folder page is what knows how many folders the library has. The other tabs have no folders to count, so
/// the figure goes away with them.
/// </summary>
internal sealed class LibraryFolderHeader
{
    private readonly Frame _contentFrame;
    private readonly TextBlock _countText;
    private readonly TextBlock _countShortText;
    private readonly FrameworkElement _countHost;
    private readonly Button _newCategoryButton;
    private readonly Func<bool> _hasContent;
    private FolderViewPageViewModel? _observedFolders;

    /// <summary>Creates a header helper for the given page parts.</summary>
    /// <param name="contentFrame">The frame that hosts the library's tabs.</param>
    /// <param name="countText">The full folder count label.</param>
    /// <param name="countShortText">The short folder count shown in narrow windows.</param>
    /// <param name="countHost">The element that holds both count labels.</param>
    /// <param name="newCategoryButton">The header's New category button.</param>
    /// <param name="hasContent">Whether the library has anything in it, read on every update.</param>
    public LibraryFolderHeader(Frame contentFrame, TextBlock countText, TextBlock countShortText,
        FrameworkElement countHost, Button newCategoryButton, Func<bool> hasContent)
    {
        _contentFrame = contentFrame;
        _countText = countText;
        _countShortText = countShortText;
        _countHost = countHost;
        _newCategoryButton = newCategoryButton;
        _hasContent = hasContent;
    }

    /// <summary>Follows the folder page now in the frame, if any, and refreshes the header.</summary>
    public void Observe()
    {
        FolderViewPageViewModel? folders = (_contentFrame.Content as FolderViewPage)?.ViewModel;
        if (!ReferenceEquals(folders, _observedFolders))
        {
            Stop();
            _observedFolders = folders;
            if (folders is not null)
            {
                folders.PropertyChanged += ObservedFolders_OnPropertyChanged;
            }
        }

        UpdateFolderCount();
        UpdateNewCategoryButton();
    }

    /// <summary>Stops following the folder page.</summary>
    public void Stop()
    {
        if (_observedFolders is not null)
        {
            _observedFolders.PropertyChanged -= ObservedFolders_OnPropertyChanged;
            _observedFolders = null;
        }
    }

    /// <summary>Opens the folder page's New category dialog, if the folder page is showing.</summary>
    public Task ShowNewCategoryDialogAsync() =>
        _contentFrame.Content is FolderViewPage page ? page.ShowNewCategoryDialogAsync() : Task.CompletedTask;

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
        _newCategoryButton.Visibility = _observedFolders?.IsCategoryRoot == true && _hasContent()
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void UpdateFolderCount()
    {
        if (_observedFolders?.FolderCount is { } count and > 0)
        {
            string label = Strings.Resources.FoldersCount(count);
            _countText.Text = label;
            _countShortText.Text = ItemLabelHelper.FormatCount(count);
            AutomationProperties.SetName(_countShortText, label);
            _countHost.Visibility = Visibility.Visible;
        }
        else
        {
            _countHost.Visibility = Visibility.Collapsed;
        }
    }
}
