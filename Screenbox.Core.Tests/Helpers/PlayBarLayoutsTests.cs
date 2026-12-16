using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public sealed class PlayBarLayoutsTests
{
    [Test]
    [Arguments(1626d, PlayBarLayout.Wide)]
    [Arguments(960d, PlayBarLayout.Medium)]
    [Arguments(800d, PlayBarLayout.Narrow)]
    [Arguments(640d, PlayBarLayout.Small)]
    [Arguments(500d, PlayBarLayout.Tiny)]
    [Arguments(0d, PlayBarLayout.Tiny)]
    public async Task Get_DropsPartsAsTheWindowNarrows(double width, PlayBarLayout expected)
    {
        await Assert.That(PlayBarLayouts.Get(PlayBarStyle.Expressive, false, width)).IsEqualTo(expected);
    }

    [Test]
    public async Task Get_KeepsTheStandardBarInTheSmallPlayers()
    {
        await Assert.That(PlayBarLayouts.Get(PlayBarStyle.Expressive, true, 1626)).IsEqualTo(PlayBarLayout.Standard);
        await Assert.That(PlayBarLayouts.Get(PlayBarStyle.Standard, false, 1626)).IsEqualTo(PlayBarLayout.Standard);
    }
}
