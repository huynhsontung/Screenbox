using System;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;

namespace Screenbox.Commands;

/// <summary>
/// Represents a command that inserts a media item or collection immediately after the current queue item.
/// </summary>
internal sealed partial class PlayNextCommand : IRelayCommand
{
    public event EventHandler? CanExecuteChanged;

    /// <inheritdoc/>
    public bool CanExecute(object? parameter)
    {
        return parameter switch
        {
            MediaViewModel => true,
            IMediaContainer => true,
            StorageItemViewModel storageItem => storageItem.Media is not null,
            AlbumViewModel album => album.HasSongs,
            ArtistViewModel artist => artist.HasSongs,
            PlaylistViewModel playlist => playlist.HasItems,
            _ => false
        };
    }

    /// <inheritdoc/>
    public void Execute(object? parameter)
    {
        switch (parameter)
        {
            case MediaViewModel media:
                WeakReferenceMessenger.Default.SendPlayNext(media);
                break;
            case IMediaContainer container:
                WeakReferenceMessenger.Default.SendPlayNext(container.Media);
                break;
            case StorageItemViewModel { Media: { } media }:
                WeakReferenceMessenger.Default.SendPlayNext(media);
                break;
            case AlbumViewModel { HasSongs: true } album:
                WeakReferenceMessenger.Default.SendPlayNext(album.OrderedSongs, QueueOrigin.ForAlbum(album));
                break;
            case ArtistViewModel { HasSongs: true } artist:
                WeakReferenceMessenger.Default.SendPlayNext(artist.OrderedSongs, QueueOrigin.ForArtist(artist));
                break;
            case PlaylistViewModel { HasItems: true } playlist:
                WeakReferenceMessenger.Default.SendPlayNext(
                    playlist.Items.Select(static item => item.Media).ToList(),
                    QueueOrigin.ForPlaylist(playlist));
                break;
        }
    }

    /// <inheritdoc/>
    public void NotifyCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
