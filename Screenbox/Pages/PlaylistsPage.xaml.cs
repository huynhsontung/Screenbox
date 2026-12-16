using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Screenbox.Commands;
using Screenbox.Core.ViewModels;
using Screenbox.Dialogs;
using Screenbox.Helpers;
using Screenbox.Strings;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace Screenbox.Pages;

/// <summary>
/// An empty page that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class PlaylistsPage : Page
{
    internal PlaylistsPageViewModel ViewModel => (PlaylistsPageViewModel)DataContext;

    internal CommonViewModel Common { get; }

    private readonly SelectDeselectAllCommand _selectionCommand;

    public PlaylistsPage()
    {
        this.InitializeComponent();
        MotionHelper.GateImplicitAnimations(SelectionBar);
        DataContext = Ioc.Default.GetRequiredService<PlaylistsPageViewModel>();
        Common = Ioc.Default.GetRequiredService<CommonViewModel>();

        _selectionCommand = new SelectDeselectAllCommand();
        ViewModel.DeleteSelectedCommand.CanExecuteChanged += (_, _) => DeleteSelectedPlaylistsCommand.NotifyCanExecuteChanged();
    }

    private void SelectDeselectAllKeyboardAccelerator_OnInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ViewModel.Playlists.Count > 0)
        {
            ViewModel.Selection.IsSelectionModeActive = true;
            _selectionCommand.ToggleSelection(PlaylistsGridView);
            args.Handled = true;
        }
    }

    [RelayCommand]
    private async Task CreatePlaylistAsync()
    {
        string? playlistName = await CreatePlaylistDialog.GetPlaylistNameAsync();
        if (!string.IsNullOrWhiteSpace(playlistName))
        {
            await ViewModel.CreatePlaylistAsync(playlistName!);
        }
    }

    [RelayCommand]
    private async Task RenamePlaylistAsync(PlaylistViewModel playlist)
    {
        RenamePlaylistDialog dialog = new(playlist.Name);
        string? newName = await dialog.GetPlaylistNameAsync();
        if (!string.IsNullOrWhiteSpace(newName) && newName != playlist.Name)
        {
            await ViewModel.RenamePlaylistAsync(playlist, newName!);
        }
    }

    [RelayCommand]
    private async Task DeletePlaylistAsync(PlaylistViewModel playlist)
    {
        var deleteConfirmation = new DeletePlaylistDialog(playlist.Name);
        var result = await deleteConfirmation.ShowAsync();
        if (result == ContentDialogResult.Primary)
            await ViewModel.DeletePlaylistAsync(playlist);
    }

    private bool CanDeleteSelectedPlaylists() => ViewModel.DeleteSelectedCommand.CanExecute(null);

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedPlaylists))]
    private async Task DeleteSelectedPlaylistsAsync()
    {
        var playlists = ViewModel.Selection.GetSelectedItems<PlaylistViewModel>();
        if (playlists.Count == 0) return;

        var deleteConfirmation = new DeletePlaylistDialog(playlists[0].Name, playlists.Count);
        var result = await deleteConfirmation.ShowAsync();
        if (result == ContentDialogResult.Primary)
            ViewModel.DeleteSelectedCommand.Execute(playlists);
    }

    [RelayCommand]
    private async Task ExportPlaylistAsync(PlaylistViewModel playlist)
    {
        await ViewModel.ExportPlaylistAsync(playlist, ManifestResources.FileDisplayNameM3U8);
    }
}
