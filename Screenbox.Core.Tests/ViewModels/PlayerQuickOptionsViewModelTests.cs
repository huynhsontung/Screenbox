using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Foundation;
using Windows.Media;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class PlayerQuickOptionsViewModelTests
{
    private static (PlayerQuickOptionsViewModel ViewModel, PlayerContext PlayerContext, PlayQueueContext PlayQueue, PlaybackSessionViewModel PlaybackSession, PlayerSettingsContext PlayerSettings, PlaylistsContext Playlists, TestMediaPlayer MediaPlayer) CreateViewModel(bool isXbox = true)
    {
        var mediaPlayer = new TestMediaPlayer();
        var playerContext = new PlayerContext { MediaPlayer = mediaPlayer };
        var playQueue = new PlayQueueContext();
        var playbackSession = new PlaybackSessionViewModel(playerContext);
        var playerSettings = new PlayerSettingsContext(new MemorySettingsStorage());
        var platformInfo = new StubPlatformInfoService(isXbox);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var playlists = new PlaylistsContext();

        var vm = new PlayerQuickOptionsViewModel(
            playerContext,
            playQueue,
            playbackSession,
            playerSettings,
            generalSettings,
            playlists,
            platformInfo);

        return (vm, playerContext, playQueue, playbackSession, playerSettings, playlists, mediaPlayer);
    }

    [Test]
    public async Task SnapshotCollectionsAndPlatformGating_AreAotSafeAndAccurate()
    {
        (PlayerQuickOptionsViewModel xboxVm, _, _, PlaybackSessionViewModel xboxSession, _, _, _) = CreateViewModel(isXbox: true);
        (PlayerQuickOptionsViewModel desktopVm, _, _, PlaybackSessionViewModel desktopSession, _, _, _) = CreateViewModel(isXbox: false);

        try
        {
            await Assert.That(xboxVm.SpeedPresets.Count).IsEqualTo(9);
            await Assert.That(xboxVm.SpeedPresets[0]).IsEqualTo(0.25);
            await Assert.That(xboxVm.SpeedPresets[^1]).IsEqualTo(4.0);
            await Assert.That(xboxVm.AspectRatioPresets).Contains("Fit");
            await Assert.That(xboxVm.AspectRatioPresets).Contains("16:9");
            await Assert.That(xboxVm.PlaylistSnapshots).IsEmpty();
            await Assert.That(xboxVm.ShowDesktopOnlyActions).IsFalse();
            await Assert.That(desktopVm.ShowDesktopOnlyActions).IsTrue();
            await Assert.That(PlayerQuickOptionsViewModel.IsSpeedClose(1.00000001, 1.0)).IsTrue();
            await Assert.That(PlayerQuickOptionsViewModel.IsSpeedClose(1.25, 1.0)).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(xboxVm);
            WeakReferenceMessenger.Default.UnregisterAll(xboxSession);
            WeakReferenceMessenger.Default.UnregisterAll(desktopVm);
            WeakReferenceMessenger.Default.UnregisterAll(desktopSession);
        }
    }

    [Test]
    public async Task OpenCloseAndSectionNavigation_BroadcastVisibilityAndWrapSections()
    {
        (PlayerQuickOptionsViewModel vm, _, _, PlaybackSessionViewModel session, _, _, _) = CreateViewModel();
        List<bool> visibilityEvents = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<PlayerQuickOptionsVisibilityChangedMessage>(
            recipient,
            (_, msg) => visibilityEvents.Add(msg.IsOpen));

        try
        {
            vm.Open(QuickOptionsSection.AspectRatio);
            await Assert.That(vm.IsOpen).IsTrue();
            await Assert.That(vm.ActiveSection).IsEqualTo(QuickOptionsSection.AspectRatio);
            await Assert.That(visibilityEvents).HasSingleItem();
            await Assert.That(visibilityEvents[0]).IsTrue();

            vm.SelectSectionCommand.Execute(QuickOptionsSection.PlaybackSpeed);
            vm.PreviousSectionCommand.Execute(null);
            await Assert.That(vm.ActiveSection).IsEqualTo(QuickOptionsSection.More);

            vm.NextSectionCommand.Execute(null);
            await Assert.That(vm.ActiveSection).IsEqualTo(QuickOptionsSection.PlaybackSpeed);

            vm.Close();
            await Assert.That(vm.IsOpen).IsFalse();
            await Assert.That(visibilityEvents.Count).IsEqualTo(2);
            await Assert.That(visibilityEvents[1]).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(session);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task SpeedAndAspectRatioCommands_UpdateStateAndEmitMessages()
    {
        (PlayerQuickOptionsViewModel vm, _, _, PlaybackSessionViewModel session, _, _, TestMediaPlayer mediaPlayer) = CreateViewModel();
        List<Size> aspectMessages = [];
        List<PlayerOsdUpdateMessage> osdMessages = [];
        object recipient = new();
        WeakReferenceMessenger.Default.Register<ChangeAspectRatioMessage>(recipient, (_, msg) => aspectMessages.Add(msg.Value));
        WeakReferenceMessenger.Default.Register<PlayerOsdUpdateMessage>(recipient, (_, msg) => osdMessages.Add(msg));

        try
        {
            vm.SelectSpeedCommand.Execute(1.25);
            await Assert.That(session.PlaybackRate).IsEqualTo(1.25);
            await Assert.That(mediaPlayer.PlaybackRate).IsEqualTo(1.25);
            await Assert.That(osdMessages[^1].Kind).IsEqualTo(PlaybackCommandKind.RateUp);

            vm.StepSpeedCommand.Execute(-0.5);
            await Assert.That(session.PlaybackRate).IsEqualTo(0.75);
            await Assert.That(osdMessages[^1].Kind).IsEqualTo(PlaybackCommandKind.RateDown);

            vm.SelectSpeedCommand.Execute(10.0);
            await Assert.That(session.PlaybackRate).IsEqualTo(4.0);

            vm.SelectSpeedCommand.Execute(0.05);
            await Assert.That(session.PlaybackRate).IsEqualTo(0.25);

            vm.SelectAspectRatioCommand.Execute("16:9");
            vm.SelectAspectRatioCommand.Execute("Fill");
            vm.SelectAspectRatioCommand.Execute("invalid");

            await Assert.That(aspectMessages.Count).IsEqualTo(2);
            await Assert.That(aspectMessages[0]).IsEqualTo(new Size(16, 9));
            await Assert.That(double.IsNaN(aspectMessages[1].Width)).IsTrue();
            await Assert.That(vm.SelectedAspectRatio).IsEqualTo("Fill");
            await Assert.That(osdMessages[^1].Kind).IsEqualTo(PlaybackCommandKind.AspectRatio);
            await Assert.That(osdMessages[^1].Value).IsEqualTo("Fill");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(session);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task TimingOffsetsRepeatAndShuffle_ClampResetAndCycleState()
    {
        (PlayerQuickOptionsViewModel vm, _, PlayQueueContext playQueue, PlaybackSessionViewModel session, _, PlaylistsContext playlists, TestMediaPlayer mediaPlayer) = CreateViewModel();

        try
        {
            vm.AdjustAudioTimingOffsetCommand.Execute(5000.0);
            await Assert.That(session.AudioTimingOffset).IsEqualTo(3000.0);
            await Assert.That(mediaPlayer.AudioDelay).IsEqualTo(3000.0);

            vm.AdjustAudioTimingOffsetCommand.Execute(-7000.0);
            await Assert.That(session.AudioTimingOffset).IsEqualTo(-3000.0);

            vm.ResetAudioTimingOffsetCommand.Execute(null);
            await Assert.That(session.AudioTimingOffset).IsEqualTo(0.0);

            vm.AdjustSubtitleTimingOffsetCommand.Execute(-4500.0);
            await Assert.That(session.SubtitleTimingOffset).IsEqualTo(-3000.0);
            await Assert.That(mediaPlayer.SubtitleDelay).IsEqualTo(-3000.0);

            vm.ResetSubtitleTimingOffsetCommand.Execute(null);
            await Assert.That(session.SubtitleTimingOffset).IsEqualTo(0.0);

            await Assert.That(playQueue.RepeatMode).IsEqualTo(MediaPlaybackAutoRepeatMode.None);
            vm.CycleRepeatModeCommand.Execute(null);
            await Assert.That(playQueue.RepeatMode).IsEqualTo(MediaPlaybackAutoRepeatMode.List);
            vm.CycleRepeatModeCommand.Execute(null);
            await Assert.That(playQueue.RepeatMode).IsEqualTo(MediaPlaybackAutoRepeatMode.Track);
            vm.CycleRepeatModeCommand.Execute(null);
            await Assert.That(playQueue.RepeatMode).IsEqualTo(MediaPlaybackAutoRepeatMode.None);

            await Assert.That(playQueue.ShuffleMode).IsFalse();
            vm.ToggleShuffleCommand.Execute(null);
            await Assert.That(playQueue.ShuffleMode).IsTrue();

            var media = new MediaViewModel(new UriMediaSource(new Uri("https://example.com/movie.mp4")));
            playQueue.CurrentItem = new QueueItemViewModel(media);
            await Assert.That(vm.HasActiveItem).IsTrue();

            var filesService = new RecordingFilesService();
            var playlist = new PlaylistViewModel(
                new StubPlaylistService(),
                new PlaylistThumbnailService(
                    new MediaThumbnailService(filesService, NullLogger<MediaThumbnailService>.Instance),
                    NullLogger<PlaylistThumbnailService>.Instance),
                new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext()),
                NullLogger<PlaylistViewModel>.Instance);
            playlist.Name = "Favorites";
            playlists.Playlists.Add(playlist);
            await Assert.That(vm.PlaylistSnapshots).HasSingleItem();
            WeakReferenceMessenger.Default.UnregisterAll(playlist);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(session);
        }
    }

    [Test]
    public async Task NonFiniteInputsAndAspectStrings_AreRejectedSafely()
    {
        (PlayerQuickOptionsViewModel vm, _, _, PlaybackSessionViewModel session, _, _, _) = CreateViewModel();

        try
        {
            vm.SelectSpeedCommand.Execute(1.25);
            vm.SelectSpeedCommand.Execute(double.NaN);
            vm.SelectSpeedCommand.Execute(double.PositiveInfinity);
            vm.SelectSpeedCommand.Execute(double.NegativeInfinity);
            vm.StepSpeedCommand.Execute(double.NaN);
            vm.StepSpeedCommand.Execute(double.PositiveInfinity);
            await Assert.That(session.PlaybackRate).IsEqualTo(1.25);

            vm.AdjustAudioTimingOffsetCommand.Execute(150.0);
            vm.AdjustAudioTimingOffsetCommand.Execute(double.NaN);
            vm.AdjustAudioTimingOffsetCommand.Execute(double.PositiveInfinity);
            await Assert.That(session.AudioTimingOffset).IsEqualTo(150.0);

            vm.AdjustSubtitleTimingOffsetCommand.Execute(-100.0);
            vm.AdjustSubtitleTimingOffsetCommand.Execute(double.NaN);
            vm.AdjustSubtitleTimingOffsetCommand.Execute(double.NegativeInfinity);
            await Assert.That(session.SubtitleTimingOffset).IsEqualTo(-100.0);

            await Assert.That(AspectRatioHelper.TryParse("NaN:9", out _)).IsFalse();
            await Assert.That(AspectRatioHelper.TryParse("Infinity:9", out _)).IsFalse();
            await Assert.That(AspectRatioHelper.TryParse("-Infinity:9", out _)).IsFalse();
            await Assert.That(AspectRatioHelper.TryParse("16:NaN", out _)).IsFalse();
            await Assert.That(AspectRatioHelper.TryParse("16:Infinity", out _)).IsFalse();

            vm.SelectAspectRatioCommand.Execute("16:9");
            vm.SelectAspectRatioCommand.Execute("NaN:9");
            vm.SelectAspectRatioCommand.Execute("Infinity:9");
            await Assert.That(vm.SelectedAspectRatio).IsEqualTo("16:9");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(session);
        }
    }

    [Test]
    public async Task SnapshotCollections_AreReadOnlyWrappersAndPreventMutation()
    {
        (PlayerQuickOptionsViewModel vm, _, _, PlaybackSessionViewModel session, _, _, _) = CreateViewModel();

        try
        {
            await Assert.That(vm.SpeedPresets is double[]).IsFalse();
            await Assert.That(vm.AspectRatioPresets is string[]).IsFalse();
            await Assert.That(vm.PlaylistSnapshots is PlaylistViewModel[]).IsFalse();

            bool speedMutated = false;
            try
            {
                ((IList<double>)vm.SpeedPresets)[0] = 99.0;
                speedMutated = true;
            }
            catch (NotSupportedException)
            {
            }

            bool aspectMutated = false;
            try
            {
                ((IList<string>)vm.AspectRatioPresets)[0] = "99:1";
                aspectMutated = true;
            }
            catch (NotSupportedException)
            {
            }

            await Assert.That(speedMutated).IsFalse();
            await Assert.That(aspectMutated).IsFalse();
            await Assert.That(vm.SpeedPresets[0]).IsEqualTo(0.25);
            await Assert.That(vm.AspectRatioPresets[0]).IsEqualTo("Fit");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(session);
        }
    }
}
