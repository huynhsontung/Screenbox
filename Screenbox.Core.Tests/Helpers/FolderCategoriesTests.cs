using Screenbox.Core.Helpers;
using Screenbox.Core.Models;

namespace Screenbox.Core.Tests.Helpers;

public sealed class FolderCategoriesTests
{
    private static readonly string[] Library = [@"D:\Media\Lantern Hours", @"D:\Media\Northline", @"D:\Media\Clips", @"D:\Media\Glass Orchard"];

    private static string Describe(IReadOnlyList<FolderCategoryGrouping<string>> groups) =>
        string.Join(" | ", groups.Select(g => (g.Category?.Name ?? "Other") + ": " + string.Join(", ", g.Folders.Select(Path.GetFileName))));

    [Test]
    public async Task Group_OrdersCategoriesThenOther()
    {
        FolderCategoryDto[] categories =
        [
            new("f", "Films", 0, false, [@"D:\Media\Northline"]),
            new("a", "Anime", 1, false, [@"D:\Media\Lantern Hours"])
        ];

        await Assert.That(Describe(FolderCategories.Group(Library, p => p, categories)))
            .IsEqualTo("Films: Northline | Anime: Lantern Hours | Other: Clips, Glass Orchard");
    }

    [Test]
    public async Task Group_KeepsLibraryOrderInsideASection()
    {
        FolderCategoryDto[] categories = [new("a", "Anime", 0, false, [@"D:\Media\Glass Orchard", @"D:\Media\Lantern Hours"])];

        await Assert.That(Describe(FolderCategories.Group(Library, p => p, categories)))
            .IsEqualTo("Anime: Lantern Hours, Glass Orchard | Other: Northline, Clips");
    }

    [Test]
    public async Task Group_LeavesOutOtherWhenEmpty()
    {
        FolderCategoryDto[] categories = [new("a", "All", 0, false, Library)];

        await Assert.That(Describe(FolderCategories.Group(Library, p => p, categories)))
            .IsEqualTo("All: Lantern Hours, Northline, Clips, Glass Orchard");
    }

    [Test]
    public async Task Group_KeepsEmptyCategories()
    {
        FolderCategoryDto[] categories = [new("s", "Shows", 0, false, [])];

        await Assert.That(Describe(FolderCategories.Group(Library, p => p, categories)))
            .IsEqualTo("Shows:  | Other: Lantern Hours, Northline, Clips, Glass Orchard");
    }

    [Test]
    public async Task Group_IgnoresMembersNotInTheLibrary()
    {
        FolderCategoryDto[] categories = [new("a", "Anime", 0, false, [@"E:\Unplugged\Kestrel Road", @"D:\Media\Clips"])];

        IReadOnlyList<FolderCategoryGrouping<string>> groups = FolderCategories.Group(Library, p => p, categories);

        await Assert.That(groups[0].Folders.Count).IsEqualTo(1);
        await Assert.That(Describe(groups)).IsEqualTo("Anime: Clips | Other: Lantern Hours, Northline, Glass Orchard");
    }

    [Test]
    public async Task Group_MatchesPathsWithoutRegardToCapitals()
    {
        FolderCategoryDto[] categories = [new("a", "Anime", 0, false, [@"d:\media\lantern hours"])];

        await Assert.That(Describe(FolderCategories.Group(Library, p => p, categories)))
            .IsEqualTo("Anime: Lantern Hours | Other: Northline, Clips, Glass Orchard");
    }

    [Test]
    public async Task Group_WithNoCategories_IsOneOtherSectionInLibraryOrder()
    {
        await Assert.That(Describe(FolderCategories.Group(Library, p => p, [])))
            .IsEqualTo("Other: Lantern Hours, Northline, Clips, Glass Orchard");
    }

    [Test]
    public async Task IsNameInUse_IgnoresCapitalsAndSpaces()
    {
        FolderCategoryDto[] categories = [new("f", "Films", 0, false, [])];

        await Assert.That(FolderCategories.FindNameInUse("  films ", categories, null) is not null).IsTrue();
        await Assert.That(FolderCategories.FindNameInUse("FILMS", categories, null)?.Name).IsEqualTo("Films");
        await Assert.That(FolderCategories.FindNameInUse("Film", categories, null) is not null).IsFalse();
        await Assert.That(FolderCategories.CleanName("  Late   night  films ")).IsEqualTo("Late night films");
    }

    [Test]
    public async Task IsNameInUse_AllowsTheSameCategory()
    {
        FolderCategoryDto[] categories = [new("f", "Films", 0, false, []), new("s", "Shows", 1, false, [])];

        await Assert.That(FolderCategories.FindNameInUse("FILMS", categories, "f") is not null).IsFalse();
        await Assert.That(FolderCategories.FindNameInUse("Shows", categories, "f") is not null).IsTrue();
    }
}
