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

    /// <summary>Smaller buttons fit a narrower bar, and larger ones need a wider one.</summary>
    [Test]
    [Arguments(810d, 0.75, PlayBarLayout.Wide)]
    [Arguments(809d, 0.75, PlayBarLayout.Medium)]
    [Arguments(1350d, 1.25, PlayBarLayout.Wide)]
    [Arguments(1349d, 1.25, PlayBarLayout.Medium)]
    [Arguments(1080d, 1d, PlayBarLayout.Wide)]
    public async Task Get_MovesItsStepsWithTheBarSize(double width, double scale, PlayBarLayout expected)
    {
        await Assert.That(PlayBarLayouts.Get(PlayBarStyle.Expressive, false, width, scale)).IsEqualTo(expected);
    }

    [Test]
    public async Task GetScale_AndGetIconSize_KeepTheDefaultAsItWas()
    {
        double[] scales = Enum.GetValues<PlayBarSizeOption>().Select(PlayBarLayouts.GetScale).ToArray();
        await Assert.That(scales.SequenceEqual([0.75, 0.9, 1, 1.25])).IsTrue();
        await Assert.That(PlayBarLayouts.GetIconSize(PlayBarSizeOption.Default, true)).IsEqualTo(18);
        await Assert.That(PlayBarLayouts.GetIconSize(PlayBarSizeOption.Default, false)).IsEqualTo(20);
    }

    /// <summary>The icons change less than the buttons, which is what takes the empty space out of a smaller bar.</summary>
    [Test]
    public async Task GetIconSize_ChangesLessThanTheButtons()
    {
        foreach (bool isExpressive in new[] { true, false })
        {
            double standard = PlayBarLayouts.GetIconSize(PlayBarSizeOption.Default, isExpressive);
            foreach (PlayBarSizeOption size in Enum.GetValues<PlayBarSizeOption>())
            {
                double scale = PlayBarLayouts.GetScale(size);
                double ratio = PlayBarLayouts.GetIconSize(size, isExpressive) / standard;
                await Assert.That(scale < 1 ? ratio >= scale && ratio <= 1 : ratio <= scale && ratio >= 1).IsTrue();
            }
        }
    }
}
