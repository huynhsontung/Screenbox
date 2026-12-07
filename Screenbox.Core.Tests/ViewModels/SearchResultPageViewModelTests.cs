using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.ViewModels;

public class SearchResultPageViewModelTests
{
    [Test]
    public async Task Load_NothingFound_ReportsNoResults()
    {
        SearchResultPageViewModel vm = new(null!);

        vm.Load(new SearchResult("lanterns", [], [], [], [], []));

        await Assert.That(vm.HasNoResults).IsTrue();
    }

    [Test]
    public async Task Load_AnArtistFound_ReportsResults()
    {
        SearchResultPageViewModel vm = new(null!);

        vm.Load(new SearchResult("harbour", [], [], [new ArtistViewModel("Harbour Lights")], [], []));

        await Assert.That(vm.HasNoResults).IsFalse();
    }
}
