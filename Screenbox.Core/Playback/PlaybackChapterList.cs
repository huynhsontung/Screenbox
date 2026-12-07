using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using LibVLCSharp.Shared.Structures;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Helpers;
using Windows.Media.Core;

namespace Screenbox.Core.Playback;

public sealed partial class PlaybackChapterList : ReadOnlyCollection<ChapterCue>
{
    private readonly List<ChapterCue> _chapters;
    private readonly PlaybackItem _item;

    internal PlaybackChapterList(PlaybackItem item) : base(new List<ChapterCue>())
    {
        _item = item;
        _chapters = (List<ChapterCue>)Items;
    }

    public void Load(IMediaPlayer player)
    {
        if (player is not VlcMediaPlayer vlcPlayer || player.PlaybackItem != _item)
        {
            return;
        }

        if (vlcPlayer.VlcPlayer.ChapterCount > 0)
        {
            List<ChapterDescription> chapterDescriptions = new();
            for (int i = 0; i < vlcPlayer.VlcPlayer.TitleCount; i++)
            {
                ChapterDescription[]? descriptions = vlcPlayer.VlcPlayer.FullChapterDescriptions(i);
                if (descriptions is not null)
                {
                    chapterDescriptions.AddRange(descriptions);
                }
            }

            Load(chapterDescriptions, vlcPlayer.VlcPlayer.Length);
        }
        else
        {
            ChapterDescription[]? descriptions = vlcPlayer.VlcPlayer.FullChapterDescriptions();
            if (descriptions is not null)
            {
                Load(descriptions, vlcPlayer.VlcPlayer.Length);
            }
        }

        vlcPlayer.Chapter = _chapters.FirstOrDefault();
    }

    private void Load(IEnumerable<ChapterDescription> vlcChapters, long lengthMs)
    {
        ChapterTable.Chapter[] raw = vlcChapters
            .Select((c, i) => new ChapterTable.Chapter(i, c.TimeOffset, c.Duration, c.Name ?? string.Empty))
            .ToArray();
        List<ChapterTable.Chapter> chapters = ChapterTable.Normalise(raw, lengthMs);

        // The raw table is logged because files can carry any chapter table at all, and a bad one has crashed the app.
        if (raw.Length > 0)
        {
            Logger.LogInformation("Chapters from LibVLC for a {LengthMs} ms item: {Chapters}. Kept {Kept} of {Count}.",
                lengthMs, string.Join("; ", raw.Select(c => $"#{c.Index} {c.StartMs}+{c.DurationMs} ms")), chapters.Count, raw.Length);
        }

        _chapters.Clear();
        _chapters.AddRange(chapters.Select(c => new ChapterCue
        {
            // LibVLC reports the current chapter by its own index, which no longer matches a position in this list.
            Id = c.Index.ToString(CultureInfo.InvariantCulture),
            Title = c.Title,
            Duration = TimeSpan.FromMilliseconds(c.DurationMs),
            StartTime = TimeSpan.FromMilliseconds(c.StartMs)
        }));
    }

    private static readonly ILogger Logger = DefaultLogging.CreateLogger<PlaybackChapterList>();
}
