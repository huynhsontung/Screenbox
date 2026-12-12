using System;
using System.Collections.Generic;
using System.Threading;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Models;

/// <summary>
/// A snapshot of the user's music library containing all songs, albums, artists, and genres.
/// Replace the entire instance when the library is updated rather than modifying individual collections.
/// </summary>
public sealed class MusicLibrary
{
    public static readonly MusicLibrary Empty = new MusicLibrary(
        [],
        new Dictionary<string, AlbumViewModel>(),
        new Dictionary<string, ArtistViewModel>(),
        [],
        new AlbumViewModel(),
        new ArtistViewModel());

    private Dictionary<string, MediaViewModel>? _songsByLocation;

    public MusicLibrary(
        IReadOnlyList<MediaViewModel> songs,
        IReadOnlyDictionary<string, AlbumViewModel> albums,
        IReadOnlyDictionary<string, ArtistViewModel> artists,
        IReadOnlyList<string> genres,
        AlbumViewModel unknownAlbum,
        ArtistViewModel unknownArtist)
    {
        Songs = songs;
        Albums = albums;
        Artists = artists;
        Genres = genres;
        UnknownAlbum = unknownAlbum;
        UnknownArtist = unknownArtist;
    }

    public IReadOnlyList<MediaViewModel> Songs { get; }
    public IReadOnlyDictionary<string, AlbumViewModel> Albums { get; }
    public IReadOnlyDictionary<string, ArtistViewModel> Artists { get; }
    public IReadOnlyList<string> Genres { get; }
    public AlbumViewModel UnknownAlbum { get; }
    public ArtistViewModel UnknownArtist { get; }

    /// <summary>
    /// Finds the first song matching <paramref name="location"/> (case-insensitive) in O(1) amortized time.
    /// </summary>
    public MediaViewModel? FindSongByLocation(string location)
    {
        if (Songs.Count == 0)
        {
            return null;
        }

        Dictionary<string, MediaViewModel> lookup = Volatile.Read(ref _songsByLocation) ?? InitializeLocationLookup();
        return lookup.TryGetValue(location, out MediaViewModel? media) ? media : null;
    }

    private Dictionary<string, MediaViewModel> InitializeLocationLookup()
    {
        var lookup = new Dictionary<string, MediaViewModel>(Songs.Count, StringComparer.OrdinalIgnoreCase);
        foreach (MediaViewModel song in Songs)
        {
            lookup.TryAdd(song.Location, song);
        }

        return Interlocked.CompareExchange(ref _songsByLocation, lookup, null) ?? lookup;
    }
}
