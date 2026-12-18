using System;
using System.Collections.Generic;
using System.Linq;
using Screenbox.Core.Models;

namespace Screenbox.Core.Helpers;

/// <summary>One section of the Videos library root: a category, or Other folders when <see cref="Category"/> is null.</summary>
public sealed record FolderCategoryGrouping<T>(FolderCategoryDto? Category, IReadOnlyList<T> Folders);

/// <summary>Sorts the library's folders into the owner's categories, and checks category names.</summary>
public static class FolderCategories
{
    /// <summary>
    /// Every category in the order given, empty ones included, then Other folders when anything is left. Folders keep the
    /// order of <paramref name="folders"/>. Members that are not in the library (removed, or on a drive that is not
    /// plugged in) are ignored, and members of a category that no longer exists count as Other.
    /// </summary>
    public static IReadOnlyList<FolderCategoryGrouping<T>> Group<T>(IReadOnlyList<T> folders, Func<T, string> pathOf,
        IReadOnlyList<FolderCategoryDto> categories)
    {
        // Windows paths ignore capitals, so a folder added again as d:\media\... still finds its category.
        var categoryOf = new Dictionary<string, FolderCategoryDto>(StringComparer.OrdinalIgnoreCase);
        foreach (FolderCategoryDto category in categories)
        {
            foreach (string path in category.FolderPaths) categoryOf[path] = category;
        }

        var byCategory = categories.ToDictionary(category => category, _ => new List<T>());
        var other = new List<T>();
        foreach (T folder in folders)
        {
            if (categoryOf.TryGetValue(pathOf(folder), out FolderCategoryDto? category)) byCategory[category].Add(folder);
            else other.Add(folder);
        }

        List<FolderCategoryGrouping<T>> groups = categories.Select(category => new FolderCategoryGrouping<T>(category, byCategory[category])).ToList();
        if (other.Count > 0) groups.Add(new FolderCategoryGrouping<T>(null, other));
        return groups;
    }

    /// <summary>Trims a typed name and closes up runs of spaces inside it.</summary>
    public static string CleanName(string name) => string.Join(" ", name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// The other category that already has this name, ignoring capitals and spacing, or null. The category being
    /// edited, <paramref name="exceptId"/>, does not count, so it can change the capitals of its own name.
    /// </summary>
    public static FolderCategoryDto? FindNameInUse(string name, IEnumerable<FolderCategoryDto> categories, string? exceptId)
    {
        string cleaned = CleanName(name);
        return categories.FirstOrDefault(category => category.Id != exceptId
                                                     && string.Equals(CleanName(category.Name), cleaned, StringComparison.CurrentCultureIgnoreCase));
    }
}
