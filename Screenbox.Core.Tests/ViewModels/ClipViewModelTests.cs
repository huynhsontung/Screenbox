using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Media.Core;
using Windows.Storage;
using AudioTrack = Screenbox.Core.Playback.AudioTrack;
using IMediaSource = Screenbox.Core.MediaSources.IMediaSource;
using VideoTrack = Screenbox.Core.Playback.VideoTrack;

namespace Screenbox.Core.Tests.ViewModels;

/// <summary>Covers the Dolby and DTS warning while the audio track changes.</summary>
public sealed partial class ClipViewModelTests
{
    private sealed partial class AudioTracks : SingleSelectTrackList<AudioTrack>
    {
        public AudioTracks()
        {
            TrackList.Add(new AudioTrack("1", "Stereo"));
            TrackList.Add(new AudioTrack("2", "Surround"));
            SelectedIndex = 0;
        }
    }

    private sealed partial class NoSubtitles : SingleSelectTrackList<SubtitleTrack>, ISubtitleTrackList
    {
        public void AddExternalSubtitle(IStorageFile file, bool select = true)
        {
            TrackList.Add(new SubtitleTrack("file", "Lantern Hours.srt"));
            SelectedIndex = Count - 1;
        }
    }

    private sealed partial class FakeItem(string path) : IPlaybackItem
    {
        public IMediaSource Source { get; } = new FileMediaSource(path);
        public TimeSpan? Duration => null;
        public ISingleSelectMediaTrackList<AudioTrack> AudioTracks { get; } = new AudioTracks();
        public ISingleSelectMediaTrackList<VideoTrack> VideoTracks => throw new NotSupportedException();
        public ISubtitleTrackList SubtitleTracks { get; } = new NoSubtitles();
        public IReadOnlyList<ChapterCue> Chapters => [];
        public Task WaitForParsedAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<ExpandedMediaItem>> ExpandSubItemsAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public void Dispose() { }
    }

    private static async Task<(ClipViewModel Clip, FakeItem Item)> StartAsync(TestDirectoryFixture fixture)
    {
        string path = Path.Combine(fixture.DirectoryPath, "Kestrel Road.mkv");
        await File.WriteAllBytesAsync(path, new MatroskaTestFile()
            .AddTrack(1, "V_MPEG4/ISO/AVC", type: 1)
            .AddTrack(2, "A_AAC", type: 2)
            .AddTrack(3, "A_AC3", type: 2)
            .AddCluster(0, [MatroskaTestFile.SimpleBlock(1, 0, "v0", flags: 0x80)])
            .Build());
        var item = new FakeItem(path);
        var clip = new ClipViewModel(new PlayerContext { MediaPlayer = new TestMediaPlayer { PlaybackItem = item } },
            new PlayQueueContext(), new FilesService(NullLogger<FilesService>.Instance));

        // Nothing pumps the dispatcher queue in a test, so an await that came back to it would never finish.
        SynchronizationContext.SetSynchronizationContext(null);
        await clip.StartCommand.ExecuteAsync(null);
        return (clip, item);
    }

    private static async Task<bool> BecomesAsync(ClipViewModel clip, string? expected)
    {
        for (int i = 0; i < 100 && clip.LimitedAudio != expected; i++) await Task.Delay(50);
        return clip.LimitedAudio == expected;
    }

    [Test]
    public async Task LimitedAudio_FollowsAChangeOfAudioTrack()
    {
        using var fixture = new TestDirectoryFixture();
        (ClipViewModel clip, FakeItem item) = await StartAsync(fixture);
        await Assert.That(clip.LimitedAudio).IsNull();

        item.AudioTracks.SelectedIndex = 1;
        await Assert.That(await BecomesAsync(clip, "Dolby")).IsTrue();

        item.AudioTracks.SelectedIndex = 0;
        await Assert.That(await BecomesAsync(clip, null)).IsTrue();
    }

    [Test]
    public async Task LimitedAudio_DropsAReadForATrackNoLongerPlaying()
    {
        using var fixture = new TestDirectoryFixture();
        (ClipViewModel clip, FakeItem item) = await StartAsync(fixture);
        var shown = new List<string?>();
        clip.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ClipViewModel.LimitedAudio)) shown.Add(clip.LimitedAudio);
        };

        item.AudioTracks.SelectedIndex = 1;
        item.AudioTracks.SelectedIndex = 0;
        await Task.Delay(500);

        await Assert.That(shown).IsEmpty();
    }

    [Test]
    public async Task SeparateSubtitles_AreMentionedOnlyWhileChosenAndClipping()
    {
        using var fixture = new TestDirectoryFixture();
        (ClipViewModel clip, FakeItem item) = await StartAsync(fixture);
        await Assert.That(clip.HasSeparateSubtitles).IsFalse();

        item.SubtitleTracks.AddExternalSubtitle(null!);
        await Assert.That(clip.HasSeparateSubtitles).IsTrue();

        item.SubtitleTracks.SelectedIndex = -1;
        await Assert.That(clip.HasSeparateSubtitles).IsFalse();

        item.SubtitleTracks.SelectedIndex = 0;
        clip.CancelCommand.Execute(null);
        await Assert.That(clip.HasSeparateSubtitles).IsFalse();
    }

    [Test]
    public async Task LimitedAudio_IsLeftAloneAfterClippingIsCancelled()
    {
        using var fixture = new TestDirectoryFixture();
        (ClipViewModel clip, FakeItem item) = await StartAsync(fixture);

        clip.CancelCommand.Execute(null);
        item.AudioTracks.SelectedIndex = 1;
        await Task.Delay(500);

        await Assert.That(clip.IsClipping).IsFalse();
        await Assert.That(clip.LimitedAudio).IsNull();
    }
}
