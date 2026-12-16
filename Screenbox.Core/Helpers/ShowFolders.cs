using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Screenbox.Core.Helpers;

/// <summary>Where a file's show is: the folders above the file, nearest first, ending at the show's own folder.</summary>
/// <param name="Paths">The folders from the file's own up to and including the show's.</param>
/// <param name="ShowPath">The show's folder, the one above its seasons.</param>
/// <param name="ShowName">The show's name, without a season suffix.</param>
public sealed record ShowLocation(IReadOnlyList<string> Paths, string ShowPath, string ShowName);

/// <summary>Finds the folders a file sits in, and which of them is its show.</summary>
public static class ShowFolders
{
    /// <summary>The folders above a file, nearest first, stopping below the library folder it is in, or above the drive.</summary>
    /// <param name="filePath">The file.</param>
    /// <param name="libraryRoots">The library's folders, compared without regard to case.</param>
    /// <param name="maxDepth">The most folders to return.</param>
    public static (IReadOnlyList<string> Paths, bool InLibrary) Walk(string filePath, IReadOnlySet<string> libraryRoots, int maxDepth)
    {
        List<string> paths = [];
        for (string? dir = Path.GetDirectoryName(filePath);
             dir is not null && Path.GetDirectoryName(dir) is not null && paths.Count < maxDepth;
             dir = Path.GetDirectoryName(dir))
        {
            if (libraryRoots.Contains(dir)) return (paths, true);
            paths.Add(dir);
        }

        return (paths, false);
    }

    /// <summary>The file's show: the nearest folder that is not a season or extras folder. Null for a file at a drive's root.</summary>
    public static ShowLocation? Locate(string filePath, IReadOnlySet<string> libraryRoots, int maxDepth)
    {
        (IReadOnlyList<string> walked, bool inLibrary) = Walk(filePath, libraryRoots, maxDepth);
        List<string> candidates = [.. walked];

        // A library folder can be the show itself, when a show's folder was added on its own.
        if (inLibrary && Path.GetDirectoryName(candidates.Count > 0 ? candidates[^1] : filePath) is { } root)
        {
            candidates.Add(root);
        }

        if (candidates.Count == 0) return null;

        int index = MediaNames.FindSeriesFolder(candidates.Select(path => Path.GetFileName(path)).ToList());
        if (index < 0) index = candidates.Count - 1;

        string folderName = Path.GetFileName(candidates[index]);
        string showName = TrackDefaults.CleanShowName(SeriesNameNormalizer.Normalize(folderName));
        return new ShowLocation(candidates.GetRange(0, index + 1), candidates[index], showName.Length > 0 ? showName : folderName);
    }
}
