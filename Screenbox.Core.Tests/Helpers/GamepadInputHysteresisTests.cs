using System.Threading.Tasks;
using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public sealed class GamepadInputHysteresisTests
{
    [Test]
    public async Task OnGamepadInput_ActivatesImmediately_AndIgnoresAlternatingPointerInsideCooldown()
    {
        var hysteresis = new GamepadInputHysteresis(
            cooldownMs: 1500,
            requiredSustainedPointerEvents: 3,
            sustainedPointerWindowMs: 600);

        await Assert.That(hysteresis.IsGamepadInputActive).IsFalse();
        await Assert.That(hysteresis.ShouldShowHints(isTenFootEnabled: false)).IsFalse();

        bool activated = hysteresis.OnGamepadInput(1000);
        await Assert.That(activated).IsTrue();
        await Assert.That(hysteresis.IsGamepadInputActive).IsTrue();
        await Assert.That(hysteresis.ShouldShowHints(isTenFootEnabled: false)).IsTrue();

        await Assert.That(hysteresis.OnPointerInput(1200)).IsFalse();
        await Assert.That(hysteresis.OnPointerInput(1600)).IsFalse();
        await Assert.That(hysteresis.OnPointerInput(2400)).IsFalse();
        await Assert.That(hysteresis.IsGamepadInputActive).IsTrue();
    }

    [Test]
    public async Task OnPointerInput_DeactivatesOnlyAfterCooldownAndSustainedPointerSpan()
    {
        var hysteresis = new GamepadInputHysteresis(
            cooldownMs: 1500,
            requiredSustainedPointerEvents: 3,
            sustainedPointerWindowMs: 600);

        hysteresis.OnGamepadInput(1000);

        await Assert.That(hysteresis.OnPointerInput(2500)).IsFalse();
        await Assert.That(hysteresis.OnPointerInput(2800)).IsFalse();
        await Assert.That(hysteresis.OnPointerInput(3000)).IsFalse();
        await Assert.That(hysteresis.IsGamepadInputActive).IsTrue();

        bool deactivated = hysteresis.OnPointerInput(3150);
        await Assert.That(deactivated).IsTrue();
        await Assert.That(hysteresis.IsGamepadInputActive).IsFalse();
        await Assert.That(hysteresis.ShouldShowHints(isTenFootEnabled: false)).IsFalse();
    }

    [Test]
    public async Task ShouldShowHints_AlwaysTrueWhenTenFootEnabled()
    {
        var hysteresis = new GamepadInputHysteresis();

        await Assert.That(hysteresis.IsGamepadInputActive).IsFalse();
        await Assert.That(hysteresis.ShouldShowHints(isTenFootEnabled: true)).IsTrue();
    }
}
