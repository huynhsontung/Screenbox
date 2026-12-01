using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Media.Core;
using Windows.System;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class SeekBarViewModelTests
{
    private static (SeekBarViewModel ViewModel, TestMediaPlayer MediaPlayer, PlayerContext PlayerContext) CreateViewModel(bool withPlayer = true)
    {
        var playbackSettings = new PlaybackSettingsContext(new MemorySettingsStorage());
        var tracker = new StubPlaybackProgressTracker();
        var mediaPlayer = new TestMediaPlayer();
        var playerContext = new PlayerContext { MediaPlayer = withPlayer ? mediaPlayer : null };
        var vm = new SeekBarViewModel(playbackSettings, tracker, playerContext);
        return (vm, mediaPlayer, playerContext);
    }

    [Test]
    public async Task ChangeTimeRequestMessage_ClampsWithinZeroAndNaturalDuration_IncludingZeroDuration()
    {
        (SeekBarViewModel vm, TestMediaPlayer mediaPlayer, _) = CreateViewModel();

        try
        {
            vm.IsSeekable = true;
            vm.Length = TimeSpan.FromMinutes(2).TotalMilliseconds;
            vm.Time = TimeSpan.FromSeconds(30).TotalMilliseconds;

            PositionChangedResult forward = WeakReferenceMessenger.Default.Send(
                new ChangeTimeRequestMessage(TimeSpan.FromSeconds(15), isOffset: true, debounce: false));
            await Assert.That(forward.OriginalPosition).IsEqualTo(TimeSpan.FromSeconds(30));
            await Assert.That(forward.NewPosition).IsEqualTo(TimeSpan.FromSeconds(45));
            await Assert.That(mediaPlayer.Position).IsEqualTo(TimeSpan.FromSeconds(45));

            PositionChangedResult clampedEnd = WeakReferenceMessenger.Default.Send(
                new ChangeTimeRequestMessage(TimeSpan.FromMinutes(5), isOffset: true, debounce: false));
            await Assert.That(clampedEnd.NewPosition).IsEqualTo(TimeSpan.FromMinutes(2));

            PositionChangedResult clampedStart = WeakReferenceMessenger.Default.Send(
                new ChangeTimeRequestMessage(TimeSpan.FromMinutes(-10), isOffset: true, debounce: false));
            await Assert.That(clampedStart.NewPosition).IsEqualTo(TimeSpan.Zero);

            vm.Length = 0;
            vm.Time = 0;
            PositionChangedResult liveZero = WeakReferenceMessenger.Default.Send(
                new ChangeTimeRequestMessage(TimeSpan.FromSeconds(10), isOffset: true, debounce: false));
            await Assert.That(liveZero.NewPosition).IsEqualTo(TimeSpan.Zero);
            await Assert.That(liveZero.NaturalDuration).IsEqualTo(TimeSpan.Zero);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task OnSeekBarPointerWheelChanged_GuardsAndModifierSteps_WorkAsSpecified()
    {
        (SeekBarViewModel vm, _, PlayerContext playerContext) = CreateViewModel();
        List<PlayerOsdUpdateMessage> osdMessages = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<PlayerOsdUpdateMessage>(recipient, (_, msg) => osdMessages.Add(msg));

        try
        {
            vm.Length = TimeSpan.FromMinutes(5).TotalMilliseconds;
            vm.Time = TimeSpan.FromSeconds(60).TotalMilliseconds;

            vm.IsSeekable = false;
            vm.OnSeekBarPointerWheelChanged(120, VirtualKeyModifiers.None, isTouchpad: false);
            await Assert.That(vm.Time).IsEqualTo(TimeSpan.FromSeconds(60).TotalMilliseconds);
            await Assert.That(osdMessages).IsEmpty();

            vm.IsSeekable = true;
            playerContext.MediaPlayer = null;
            vm.OnSeekBarPointerWheelChanged(120, VirtualKeyModifiers.None, isTouchpad: false);
            await Assert.That(osdMessages).IsEmpty();

            playerContext.MediaPlayer = new TestMediaPlayer();
            vm.OnSeekBarPointerWheelChanged(120, VirtualKeyModifiers.None, isTouchpad: false);
            await Assert.That(vm.Time).IsEqualTo(TimeSpan.FromSeconds(65).TotalMilliseconds);
            await Assert.That(osdMessages[^1].Kind).IsEqualTo(PlaybackCommandKind.FastForward);

            vm.OnSeekBarPointerWheelChanged(-120, VirtualKeyModifiers.Control, isTouchpad: false);
            await Assert.That(vm.Time).IsEqualTo(TimeSpan.FromSeconds(55).TotalMilliseconds);
            await Assert.That(osdMessages[^1].Kind).IsEqualTo(PlaybackCommandKind.Rewind);

            vm.OnSeekBarPointerWheelChanged(120, VirtualKeyModifiers.Shift, isTouchpad: false);
            await Assert.That(vm.Time).IsEqualTo(TimeSpan.FromSeconds(57).TotalMilliseconds);

            vm.OnSeekBarPointerWheelChanged(12, VirtualKeyModifiers.None, isTouchpad: true);
            await Assert.That(vm.Time).IsEqualTo(TimeSpan.FromSeconds(52).TotalMilliseconds);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task UpdatePreviewTime_ClampsNormalizedPositionBetweenZeroAndOne()
    {
        (SeekBarViewModel vm, _, _) = CreateViewModel();

        try
        {
            vm.Length = 10_000;

            vm.UpdatePreviewTime(-0.5);
            await Assert.That(vm.PreviewTime).IsEqualTo(0);

            vm.UpdatePreviewTime(0.25);
            await Assert.That(vm.PreviewTime).IsEqualTo(2_500);

            vm.UpdatePreviewTime(1.8);
            await Assert.That(vm.PreviewTime).IsEqualTo(10_000);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task SeekToChapterCommand_UpdatesPositionToChapterStartTime()
    {
        (SeekBarViewModel vm, TestMediaPlayer mediaPlayer, _) = CreateViewModel();

        try
        {
            vm.IsSeekable = true;
            vm.Length = TimeSpan.FromMinutes(10).TotalMilliseconds;
            var chapter = new ChapterCue
            {
                Title = "Chapter 2",
                StartTime = TimeSpan.FromMinutes(3),
                Duration = TimeSpan.FromMinutes(2)
            };

            vm.SeekToChapterCommand.Execute(chapter);

            await Assert.That(vm.Time).IsEqualTo(TimeSpan.FromMinutes(3).TotalMilliseconds);
            await Assert.That(mediaPlayer.Position).IsEqualTo(TimeSpan.FromMinutes(3));
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }
}
