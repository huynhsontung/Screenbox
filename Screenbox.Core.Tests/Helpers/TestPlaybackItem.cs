using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Playback;
using Windows.Media.Core;
using Windows.Storage;
using AudioTrack = Screenbox.Core.Playback.AudioTrack;
using IMediaSource = Screenbox.Core.MediaSources.IMediaSource;
using VideoTrack = Screenbox.Core.Playback.VideoTrack;

namespace Screenbox.Core.Tests.Helpers;

public sealed partial class TestSingleSelectTrackList<T> : SingleSelectTrackList<T> where T : IMediaTrack
{
    public void AddTrack(T track) => TrackList.Add(track);
}

public sealed partial class TestSubtitleTrackList : SingleSelectTrackList<SubtitleTrack>, ISubtitleTrackList
{
    public List<(IStorageFile File, bool Select)> AddExternalSubtitleCalls { get; } = [];
    public List<(Uri Uri, string? DisplayName, bool Select)> AddExternalSubtitleUriCalls { get; } = [];

    public void AddTrack(SubtitleTrack track) => TrackList.Add(track);

    public void AddExternalSubtitle(IStorageFile file, bool select = true)
    {
        AddExternalSubtitleCalls.Add((file, select));
        TrackList.Add(new SubtitleTrack(file.Name, file.Name));
        if (select)
        {
            SelectedIndex = TrackList.Count - 1;
        }
    }

    public void AddExternalSubtitle(Uri uri, string? displayName = null, bool select = true)
    {
        AddExternalSubtitleUriCalls.Add((uri, displayName, select));
        string label = displayName ?? uri.OriginalString;
        TrackList.Add(new SubtitleTrack(label, label));
        if (select)
        {
            SelectedIndex = TrackList.Count - 1;
        }
    }
}

public sealed partial class TestPlaybackItem : IPlaybackItem
{
    public TestPlaybackItem(IMediaSource source)
    {
        Source = source;
    }

    public IMediaSource Source { get; }
    public TimeSpan? Duration { get; set; }
    public TestSingleSelectTrackList<AudioTrack> AudioTrackList { get; } = new();
    public TestSingleSelectTrackList<VideoTrack> VideoTrackList { get; } = new();
    public TestSubtitleTrackList SubtitleTrackList { get; } = new();

    ISingleSelectMediaTrackList<AudioTrack> IPlaybackItem.AudioTracks => AudioTrackList;
    ISingleSelectMediaTrackList<VideoTrack> IPlaybackItem.VideoTracks => VideoTrackList;
    ISubtitleTrackList IPlaybackItem.SubtitleTracks => SubtitleTrackList;

    public IReadOnlyList<ChapterCue> Chapters { get; set; } = Array.Empty<ChapterCue>();
    public bool IsDisposed { get; private set; }

    public Task WaitForParsedAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<ExpandedMediaItem>> ExpandSubItemsAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ExpandedMediaItem>>(Array.Empty<ExpandedMediaItem>());

    public void Dispose() => IsDisposed = true;
}
