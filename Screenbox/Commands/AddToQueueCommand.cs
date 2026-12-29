using System;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;

namespace Screenbox.Commands;

/// <summary>
/// Represents a command that appends a media item or collection to the end of the play queue.
/// </summary>
internal sealed partial class AddToQueueCommand : IRelayCommand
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
                WeakReferenceMessenger.Default.SendAddToQueue(media);
                break;
            case IMediaContainer container:
                WeakReferenceMessenger.Default.SendAddToQueue(container.Media);
                break;
            case StorageItemViewModel { Media: { } media }:
                WeakReferenceMessenger.Default.SendAddToQueue(media);
                break;
            case AlbumViewModel { HasSongs: true } album:
                WeakReferenceMessenger.Default.SendAddToQueue(album.OrderedSongs, QueueOrigin.ForAlbum(album));
                break;
            case ArtistViewModel { HasSongs: true } artist:
                WeakReferenceMessenger.Default.SendAddToQueue(artist.OrderedSongs, QueueOrigin.ForArtist(artist));
                break;
            case PlaylistViewModel { HasItems: true } playlist:
                WeakReferenceMessenger.Default.SendAddToQueue(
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
