using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Dialogs;

/// <summary>What the owner chose in <see cref="FolderCategoryDialog"/>.</summary>
public sealed record FolderCategoryDialogResult(string Name, IReadOnlyList<string> FolderPaths);

/// <summary>One folder in the dialog's list, with the line saying which category it is in now.</summary>
public sealed partial class FolderCategoryRow : ObservableObject
{
    public StorageItemViewModel Folder { get; }

    /// <summary>Gets the name of the other category this folder is in, or null.</summary>
    public string? OtherCategory { get; }

    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    public Visibility HasNote => OtherCategory is null ? Visibility.Collapsed : Visibility.Visible;

    public FolderCategoryRow(StorageItemViewModel folder, string? otherCategory)
    {
        Folder = folder;
        OtherCategory = otherCategory;
        SetTicked(false);
    }

    /// <summary>What Narrator reads for the row: the folder, then where it is now.</summary>
    public override string ToString() => OtherCategory is null ? Folder.DisplayName : $"{Folder.DisplayName}, {Note}";

    internal void SetTicked(bool isTicked)
    {
        if (OtherCategory is null) return;
        Note = isTicked ? Strings.Resources.InCategoryMovesHere(OtherCategory) : Strings.Resources.InCategory(OtherCategory);
    }
}

/// <summary>Makes a new category, or edits one: its name and which of the library's folders are in it.</summary>
public sealed partial class FolderCategoryDialog : ContentDialog
{
    internal List<FolderCategoryRow> Rows { get; }

    private readonly string? _categoryId;
    private readonly IReadOnlyList<FolderCategoryDto> _categories;
    private readonly HashSet<string> _tickedPaths;

    /// <param name="categoryId">The category being edited, or null for a new one.</param>
    /// <param name="name">The name to start with.</param>
    /// <param name="folders">Every folder in the library, in library order.</param>
    /// <param name="categories">Every category, to name where each folder is now and to refuse a name in use.</param>
    /// <param name="tickedPaths">The folders ticked when the dialog opens.</param>
    public FolderCategoryDialog(string? categoryId, string name, IReadOnlyList<StorageItemViewModel> folders,
        IReadOnlyList<FolderCategoryDto> categories, IEnumerable<string> tickedPaths)
    {
        _categoryId = categoryId;
        _categories = categories;
        _tickedPaths = new HashSet<string>(tickedPaths, StringComparer.OrdinalIgnoreCase);

        var categoryOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (FolderCategoryDto category in categories.Where(c => c.Id != categoryId))
        {
            foreach (string path in category.FolderPaths) categoryOf[path] = category.Name;
        }

        Rows = folders.Select(folder => new FolderCategoryRow(folder, categoryOf.GetValueOrDefault(folder.Path))).ToList();
        this.InitializeComponent();
        Title = categoryId is null ? Strings.Resources.NewCategory : Strings.Resources.EditCategory;
        NameBox.Text = name;
        UpdateName();
        UpdateTickedCount();
    }

    /// <summary>Shows the dialog. Returns null when it was cancelled.</summary>
    public async Task<FolderCategoryDialogResult?> GetResultAsync()
    {
        if (await ShowAsync() != ContentDialogResult.Primary) return null;
        List<string> paths = FolderList.SelectedItems.OfType<FolderCategoryRow>().Select(row => row.Folder.Path).ToList();
        return new FolderCategoryDialogResult(FolderCategories.CleanName(NameBox.Text), paths);
    }

    private void FolderCategoryDialog_OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        // Ticks go on once the list exists; until then SelectedItems has nothing to hold them.
        foreach (FolderCategoryRow row in Rows.Where(row => _tickedPaths.Contains(row.Folder.Path)))
        {
            FolderList.SelectedItems.Add(row);
        }

        NameBox.Focus(FocusState.Programmatic);
        NameBox.SelectAll();
    }

    private void NameBox_OnTextChanged(object sender, TextChangedEventArgs e) => UpdateName();

    private void UpdateName()
    {
        string name = FolderCategories.CleanName(NameBox.Text);
        FolderCategoryDto? clash = name.Length > 0 ? FolderCategories.FindNameInUse(name, _categories, _categoryId) : null;
        bool inUse = clash is not null;
        NameErrorText.Text = clash is not null ? Strings.Resources.CategoryNameInUse(clash.Name) : string.Empty;
        NameError.Visibility = inUse ? Visibility.Visible : Visibility.Collapsed;
        IsPrimaryButtonEnabled = name.Length > 0 && !inUse;
    }

    private void FolderList_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        foreach (FolderCategoryRow row in e.AddedItems.OfType<FolderCategoryRow>()) row.SetTicked(true);
        foreach (FolderCategoryRow row in e.RemovedItems.OfType<FolderCategoryRow>()) row.SetTicked(false);
        UpdateTickedCount();
    }

    private void UpdateTickedCount() => TickedCountText.Text = Strings.Resources.CategoryTickedCount(FolderList.SelectedItems.Count);

    private async void FolderList_OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        // The grid only loads artwork for tiles it has drawn, so a folder further down may not have any yet.
        if (args.Phase != 0 || args.Item is not FolderCategoryRow row) return;
        try
        {
            await row.Folder.LoadArtworkAsync();
        }
        catch (Exception)
        {
            // The folder icon behind the picture stays visible: a missing picture must not close the dialog.
        }
    }
}
