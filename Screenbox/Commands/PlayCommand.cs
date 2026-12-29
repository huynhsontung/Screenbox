using System;
using CommunityToolkit.Mvvm.Input;
using Screenbox.Core.ViewModels;

namespace Screenbox.Commands;

/// <summary>
/// Represents a command that starts or toggles playback for a playable container item.
/// </summary>
internal sealed partial class PlayCommand : IRelayCommand
{
    public event EventHandler? CanExecuteChanged;

    /// <inheritdoc/>
    public bool CanExecute(object? parameter)
    {
        return parameter switch
        {
            AlbumViewModel album => album.PlayCommand.CanExecute(null),
            ArtistViewModel artist => artist.PlayCommand.CanExecute(null),
            PlaylistViewModel playlist => playlist.PlayCommand.CanExecute(null),
            _ => false
        };
    }

    /// <inheritdoc/>
    public void Execute(object? parameter)
    {
        switch (parameter)
        {
            case AlbumViewModel album:
                album.PlayCommand.Execute(null);
                break;
            case ArtistViewModel artist:
                artist.PlayCommand.Execute(null);
                break;
            case PlaylistViewModel playlist:
                playlist.PlayCommand.Execute(null);
                break;
        }
    }

    /// <inheritdoc/>
    public void NotifyCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
