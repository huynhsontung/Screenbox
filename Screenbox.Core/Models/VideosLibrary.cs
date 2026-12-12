using System;
using System.Collections.Generic;
using System.Threading;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Models;

/// <summary>
/// A snapshot of the user's videos library.
/// Replace the entire instance when the library is updated rather than modifying the collection.
/// </summary>
public sealed class VideosLibrary
{
    public static readonly VideosLibrary Empty = new VideosLibrary(new List<MediaViewModel>());

    private Dictionary<string, MediaViewModel>? _videosByLocation;

    public VideosLibrary(IReadOnlyList<MediaViewModel> videos)
    {
        Videos = videos;
    }

    public IReadOnlyList<MediaViewModel> Videos { get; }

    /// <summary>
    /// Finds the first video matching <paramref name="location"/> (case-insensitive) in O(1) amortized time.
    /// </summary>
    public MediaViewModel? FindVideoByLocation(string location)
    {
        if (Videos.Count == 0)
        {
            return null;
        }

        Dictionary<string, MediaViewModel> lookup = Volatile.Read(ref _videosByLocation) ?? InitializeLocationLookup();
        return lookup.TryGetValue(location, out MediaViewModel? media) ? media : null;
    }

    private Dictionary<string, MediaViewModel> InitializeLocationLookup()
    {
        var lookup = new Dictionary<string, MediaViewModel>(Videos.Count, StringComparer.OrdinalIgnoreCase);
        foreach (MediaViewModel video in Videos)
        {
            lookup.TryAdd(video.Location, video);
        }

        return Interlocked.CompareExchange(ref _videosByLocation, lookup, null) ?? lookup;
    }
}
