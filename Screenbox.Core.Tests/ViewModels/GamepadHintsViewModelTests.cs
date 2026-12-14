using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class GamepadHintsViewModelTests
{
    private static async Task AssertHintsEqualAsync(IReadOnlyList<GamepadHintItem> actual, params GamepadHintItem[] expected)
    {
        await Assert.That(actual.Count).IsEqualTo(expected.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            await Assert.That(actual[i]).IsEqualTo(expected[i]);
        }
    }

    private static QueueItemViewModel CreateQueueItem(string name = "Sample")
    {
        var media = new MediaViewModel(new UriMediaSource(new Uri($"https://example.com/{name}.mp4")))
        {
            Name = name
        };
        return new QueueItemViewModel(media);
    }

    private static (GamepadHintsViewModel ViewModel, GeneralSettingsContext GeneralSettings, PlayQueueContext PlayQueue) CreateViewModel(bool isXbox = false)
    {
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), new StubPlatformInfoService(isXbox));
        var playQueue = new PlayQueueContext();
        var vm = new GamepadHintsViewModel(generalSettings, playQueue);
        return (vm, generalSettings, playQueue);
    }

    [Test]
    public async Task Visibility_TracksTenFootSettingAndGamepadPointerHysteresis()
    {
        (GamepadHintsViewModel vm, GeneralSettingsContext generalSettings, _) = CreateViewModel(isXbox: false);

        try
        {
            await Assert.That(vm.ShouldShowHints).IsFalse();
            await Assert.That(vm.ShouldShowBrowseHints).IsFalse();

            vm.NotifyGamepadInput(1000);
            await Assert.That(vm.IsGamepadInputActive).IsTrue();
            await Assert.That(vm.ShouldShowHints).IsTrue();
            await Assert.That(vm.ShouldShowBrowseHints).IsTrue();

            vm.NotifyPointerInput(1500);
            vm.NotifyPointerInput(2000);
            await Assert.That(vm.ShouldShowHints).IsTrue();

            vm.NotifyPointerInput(2600);
            vm.NotifyPointerInput(2900);
            vm.NotifyPointerInput(3250);
            await Assert.That(vm.IsGamepadInputActive).IsFalse();
            await Assert.That(vm.ShouldShowHints).IsFalse();

            generalSettings.UseTenFootUi = true;
            await Assert.That(vm.ShouldShowHints).IsTrue();
            await Assert.That(vm.ShouldShowBrowseHints).IsTrue();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task BrowseHints_OmitsPlayWhenQueueEmpty_AndIncludesPlayWhenActive()
    {
        (GamepadHintsViewModel vm, _, PlayQueueContext playQueue) = CreateViewModel(isXbox: true);

        try
        {
            await Assert.That(vm.HasActivePlayback).IsFalse();
            await AssertHintsEqualAsync(
                vm.Hints,
                new(GamepadHintButton.A, GamepadHintAction.Select),
                new(GamepadHintButton.Y, GamepadHintAction.Search),
                new(GamepadHintButton.Menu, GamepadHintAction.Options));

            QueueItemViewModel item = CreateQueueItem("Movie");
            playQueue.Items.Add(item);
            playQueue.CurrentItem = item;
            vm.CanGoBack = true;

            await Assert.That(vm.HasActivePlayback).IsTrue();
            await AssertHintsEqualAsync(
                vm.Hints,
                new(GamepadHintButton.A, GamepadHintAction.Select),
                new(GamepadHintButton.X, GamepadHintAction.Play),
                new(GamepadHintButton.Y, GamepadHintAction.Search),
                new(GamepadHintButton.Menu, GamepadHintAction.Options),
                new(GamepadHintButton.B, GamepadHintAction.Back));
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task ModalDialogMessages_SuppressSearchAndPlaybackHintsWithRefCount()
    {
        (GamepadHintsViewModel vm, _, PlayQueueContext playQueue) = CreateViewModel(isXbox: true);
        playQueue.CurrentItem = CreateQueueItem("Track");

        try
        {
            WeakReferenceMessenger.Default.Send(new ModalDialogVisibilityChangedMessage(true));
            WeakReferenceMessenger.Default.Send(new ModalDialogVisibilityChangedMessage(true));
            await Assert.That(vm.ModalDialogDepth).IsEqualTo(2);
            await Assert.That(vm.ActiveMode).IsEqualTo(GamepadHintMode.Dialog);
            await AssertHintsEqualAsync(
                vm.Hints,
                new(GamepadHintButton.A, GamepadHintAction.Confirm),
                new(GamepadHintButton.B, GamepadHintAction.Cancel));

            WeakReferenceMessenger.Default.Send(new ModalDialogVisibilityChangedMessage(false));
            await Assert.That(vm.ModalDialogDepth).IsEqualTo(1);
            await Assert.That(vm.ActiveMode).IsEqualTo(GamepadHintMode.Dialog);

            WeakReferenceMessenger.Default.Send(new ModalDialogVisibilityChangedMessage(false));
            await Assert.That(vm.ModalDialogDepth).IsEqualTo(0);
            await Assert.That(vm.ActiveMode).IsEqualTo(GamepadHintMode.Browse);
            await Assert.That(vm.Hints).Contains(new GamepadHintItem(GamepadHintButton.Y, GamepadHintAction.Search));
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task PlayerOsdAndQuickOptions_SwitchHintsAndTrackOsdVisibility()
    {
        (GamepadHintsViewModel vm, _, PlayQueueContext playQueue) = CreateViewModel(isXbox: true);
        playQueue.CurrentItem = CreateQueueItem("Episode");

        try
        {
            WeakReferenceMessenger.Default.Send(new PropertyChangedMessage<PlayerVisibilityState>(
                this,
                "PlayerVisibility",
                PlayerVisibilityState.Hidden,
                PlayerVisibilityState.Visible));

            await Assert.That(vm.IsPlayerVisible).IsTrue();
            await Assert.That(vm.ShouldShowBrowseHints).IsFalse();
            await Assert.That(vm.ShouldShowPlayerOsdHints).IsTrue();
            await Assert.That(vm.ActiveMode).IsEqualTo(GamepadHintMode.PlayerOsd);
            await AssertHintsEqualAsync(
                vm.Hints,
                new(GamepadHintButton.A, GamepadHintAction.PlayPause),
                new(GamepadHintButton.LeftRightShoulder, GamepadHintAction.Skip),
                new(GamepadHintButton.Y, GamepadHintAction.Queue),
                new(GamepadHintButton.Menu, GamepadHintAction.Options),
                new(GamepadHintButton.B, GamepadHintAction.HideOsd));

            WeakReferenceMessenger.Default.Send(new PlayerControlsVisibilityChangedMessage(false));
            await Assert.That(vm.IsPlayerControlsVisible).IsFalse();
            await Assert.That(vm.ShouldShowPlayerOsdHints).IsFalse();

            WeakReferenceMessenger.Default.Send(new PlayerControlsVisibilityChangedMessage(true));
            await Assert.That(vm.ShouldShowPlayerOsdHints).IsTrue();

            WeakReferenceMessenger.Default.Send(new PlayerQuickOptionsVisibilityChangedMessage(true));
            await Assert.That(vm.ActiveMode).IsEqualTo(GamepadHintMode.QuickOptions);
            await Assert.That(vm.ShouldShowPlayerOsdHints).IsTrue();
            await AssertHintsEqualAsync(
                vm.Hints,
                new(GamepadHintButton.A, GamepadHintAction.Select),
                new(GamepadHintButton.B, GamepadHintAction.Back));

            WeakReferenceMessenger.Default.Send(new ModalDialogVisibilityChangedMessage(true));
            await Assert.That(vm.ActiveMode).IsEqualTo(GamepadHintMode.Dialog);
            await Assert.That(vm.ShouldShowPlayerOsdHints).IsTrue();
            await AssertHintsEqualAsync(
                vm.Hints,
                new(GamepadHintButton.A, GamepadHintAction.Confirm),
                new(GamepadHintButton.B, GamepadHintAction.Cancel));

            WeakReferenceMessenger.Default.Send(new ModalDialogVisibilityChangedMessage(false));
            await Assert.That(vm.ActiveMode).IsEqualTo(GamepadHintMode.QuickOptions);

            WeakReferenceMessenger.Default.Send(new PlayerQuickOptionsVisibilityChangedMessage(false));
            await Assert.That(vm.ActiveMode).IsEqualTo(GamepadHintMode.PlayerOsd);
            await AssertHintsEqualAsync(
                vm.Hints,
                new(GamepadHintButton.A, GamepadHintAction.PlayPause),
                new(GamepadHintButton.LeftRightShoulder, GamepadHintAction.Skip),
                new(GamepadHintButton.Y, GamepadHintAction.Queue),
                new(GamepadHintButton.Menu, GamepadHintAction.Options),
                new(GamepadHintButton.B, GamepadHintAction.HideOsd));
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }
}
