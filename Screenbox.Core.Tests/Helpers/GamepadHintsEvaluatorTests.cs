using System.Collections.Generic;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;

namespace Screenbox.Core.Tests.Helpers;

public sealed class GamepadHintsEvaluatorTests
{
    private static async Task AssertHintsEqualAsync(IReadOnlyList<GamepadHintItem> actual, params GamepadHintItem[] expected)
    {
        await Assert.That(actual.Count).IsEqualTo(expected.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            await Assert.That(actual[i]).IsEqualTo(expected[i]);
        }
    }

    [Test]
    public async Task Evaluate_BrowseWithActivePlaybackAndBack_ReturnsFullBrowseHints()
    {
        IReadOnlyList<GamepadHintItem> hints = GamepadHintsEvaluator.Evaluate(
            GamepadHintMode.Browse,
            hasActivePlayback: true,
            canGoBack: true,
            isModalDialogOpen: false);

        await AssertHintsEqualAsync(
            hints,
            new(GamepadHintButton.A, GamepadHintAction.Select),
            new(GamepadHintButton.X, GamepadHintAction.Play),
            new(GamepadHintButton.Y, GamepadHintAction.Search),
            new(GamepadHintButton.Menu, GamepadHintAction.Options),
            new(GamepadHintButton.B, GamepadHintAction.Back));
    }

    [Test]
    public async Task Evaluate_BrowseWithEmptyQueue_OmitsPlayHint()
    {
        IReadOnlyList<GamepadHintItem> hints = GamepadHintsEvaluator.Evaluate(
            GamepadHintMode.Browse,
            hasActivePlayback: false,
            canGoBack: false,
            isModalDialogOpen: false);

        await AssertHintsEqualAsync(
            hints,
            new(GamepadHintButton.A, GamepadHintAction.Select),
            new(GamepadHintButton.Y, GamepadHintAction.Search),
            new(GamepadHintButton.Menu, GamepadHintAction.Options));
    }

    [Test]
    public async Task Evaluate_ModalDialogOpen_OverridesBrowseAndOmitsSearchAndPlayback()
    {
        IReadOnlyList<GamepadHintItem> hints = GamepadHintsEvaluator.Evaluate(
            GamepadHintMode.Browse,
            hasActivePlayback: true,
            canGoBack: true,
            isModalDialogOpen: true);

        await AssertHintsEqualAsync(
            hints,
            new(GamepadHintButton.A, GamepadHintAction.Confirm),
            new(GamepadHintButton.B, GamepadHintAction.Cancel));
    }

    [Test]
    public async Task Evaluate_PlayerOsd_ReturnsPlayerOsdHints()
    {
        IReadOnlyList<GamepadHintItem> hints = GamepadHintsEvaluator.Evaluate(
            GamepadHintMode.PlayerOsd,
            hasActivePlayback: true,
            canGoBack: true,
            isModalDialogOpen: false);

        await AssertHintsEqualAsync(
            hints,
            new(GamepadHintButton.A, GamepadHintAction.PlayPause),
            new(GamepadHintButton.LeftRightShoulder, GamepadHintAction.Skip),
            new(GamepadHintButton.Y, GamepadHintAction.Queue),
            new(GamepadHintButton.Menu, GamepadHintAction.Options),
            new(GamepadHintButton.B, GamepadHintAction.HideOsd));
    }

    [Test]
    public async Task Evaluate_QuickOptions_ReturnsQuickOptionsHints()
    {
        IReadOnlyList<GamepadHintItem> hints = GamepadHintsEvaluator.Evaluate(
            GamepadHintMode.QuickOptions,
            hasActivePlayback: true,
            canGoBack: true,
            isModalDialogOpen: false);

        await AssertHintsEqualAsync(
            hints,
            new(GamepadHintButton.A, GamepadHintAction.Select),
            new(GamepadHintButton.B, GamepadHintAction.Back));
    }
}
