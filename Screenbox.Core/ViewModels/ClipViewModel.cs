using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Windows.Media.Core;
using Windows.Storage;
using AudioTrack = Screenbox.Core.Playback.AudioTrack;

namespace Screenbox.Core.ViewModels;

/// <summary>Marks a stretch of the playing video and saves it as a copy, without re-encoding.</summary>
public sealed partial class ClipViewModel : ObservableRecipient
{
    // Files the writers can copy without re-encoding: Matroska, and MP4.
    private static readonly string[] ClipFileTypes = [".mkv", ".webm", ".mp4", ".m4v"];
    private static readonly string[] Mp4FileTypes = [".mp4", ".m4v"];

    private const int ReadBufferSize = 128 * 1024;

    private readonly PlayerContext _playerContext;
    private readonly PlayQueueContext _playQueue;
    private readonly IFilesService _filesService;
    private StorageFile? _source;
    private ISingleSelectMediaTrackList<AudioTrack>? _audioTracks;
    private ISubtitleTrackList? _subtitleTracks;
    private CancellationTokenSource? _saving;

    public ClipViewModel(PlayerContext playerContext, PlayQueueContext playQueue, IFilesService filesService)
    {
        _playerContext = playerContext;
        _playQueue = playQueue;
        _filesService = filesService;
        _playQueue.PropertyChanged += PlayQueueOnPropertyChanged;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMark), nameof(CanSave))]
    public partial bool IsClipping { get; set; }

    /// <summary>Where the clip starts: the keyframe at or before where Mark in was pressed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave), nameof(HasMarkIn))]
    public partial TimeSpan? MarkIn { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    public partial TimeSpan? MarkOut { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMark), nameof(CanSave))]
    public partial bool IsSaving { get; set; }

    /// <summary>Why this file cannot be clipped, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMark), nameof(CanSave))]
    public partial ClipOutcome? Problem { get; set; }

    /// <summary>"Dolby" or "DTS" when the playing audio is silent in many other apps, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLimitedAudio))]
    public partial string? LimitedAudio { get; set; }

    /// <summary>Whether to re-encode the audio as stereo AAC so the clip plays everywhere. Kept for the session.</summary>
    [ObservableProperty] public partial bool ConvertAudio { get; set; }

    public bool HasLimitedAudio => LimitedAudio is not null;

    /// <summary>Whether the chosen subtitles come from a file of their own, which the clip cannot include.</summary>
    [ObservableProperty] public partial bool HasSeparateSubtitles { get; set; }

    /// <summary>The name of the file being saved.</summary>
    [ObservableProperty] public partial string SavingName { get; set; } = string.Empty;

    // For the view: x:Bind does not pass on a nullable value that becomes null.
    public bool HasMarkIn => MarkIn is not null;

    public bool CanMark => IsClipping && Problem is null && !IsSaving;

    public bool CanSave => CanMark && MarkIn is { } start && MarkOut is { } end && end > start;

    private IMediaPlayer? MediaPlayer => _playerContext.MediaPlayer;

    /// <summary>Starts clipping with Mark in at the playhead.</summary>
    [RelayCommand]
    private async Task StartAsync()
    {
        if (IsClipping) return;
        IsClipping = true;
        StorageFile? source = await ResolveSourceAsync();

        // Cancelled, or the video changed, while the file was being found.
        if (!IsClipping) return;
        _source = source;
        if (source is null)
        {
            Problem = ClipOutcome.NotSupported;
            return;
        }

        WatchAudioTracks(MediaPlayer?.PlaybackItem?.AudioTracks);
        WatchSubtitleTracks(MediaPlayer?.PlaybackItem?.SubtitleTracks);
        await UpdateLimitedAudioAsync();

        // Cancelled, or the video changed, while the file was being read. Marking now would start clipping again.
        if (!ReferenceEquals(source, _source)) return;
        await SetMarkInAsync();
    }

    /// <summary>Follows the audio tracks of the video being clipped, or of none when <paramref name="tracks"/> is null.</summary>
    private void WatchAudioTracks(ISingleSelectMediaTrackList<AudioTrack>? tracks)
    {
        if (_audioTracks is not null) _audioTracks.SelectedIndexChanged -= AudioTracksOnSelectedIndexChanged;
        _audioTracks = tracks;
        if (_audioTracks is not null) _audioTracks.SelectedIndexChanged += AudioTracksOnSelectedIndexChanged;
    }

    /// <summary>Follows the subtitle tracks of the video being clipped, or of none when <paramref name="tracks"/> is null.</summary>
    private void WatchSubtitleTracks(ISubtitleTrackList? tracks)
    {
        if (_subtitleTracks is not null) _subtitleTracks.SelectedIndexChanged -= SubtitleTracksOnSelectedIndexChanged;
        _subtitleTracks = tracks;
        if (_subtitleTracks is not null) _subtitleTracks.SelectedIndexChanged += SubtitleTracksOnSelectedIndexChanged;
        UpdateSeparateSubtitles();
    }

    private void SubtitleTracksOnSelectedIndexChanged(ISingleSelectMediaTrackList sender, object? args) => UpdateSeparateSubtitles();

    private void UpdateSeparateSubtitles() =>
        HasSeparateSubtitles = _subtitleTracks is { SelectedIndex: >= 0 and var index } tracks && index < tracks.Count
            && tracks[index].EmbeddedInfo is null;

    private async void AudioTracksOnSelectedIndexChanged(ISingleSelectMediaTrackList sender, object? args)
    {
        try
        {
            await UpdateLimitedAudioAsync();
        }
        catch (Exception)
        {
            // async void: an exception escaping here ends the process. Saving reads the same file and reports it.
        }
    }

    private async Task UpdateLimitedAudioAsync()
    {
        if (_source is not { } file) return;
        int? selected = _audioTracks?.SelectedIndex;
        var (audioOf, _, audioPosition) = SelectedTracks();
        string? limited = await Task.Run(async () =>
        {
            using Stream stream = await OpenAsync(file);
            if (IsMp4(file)) return ClipTracks.LimitedAudioName(audioPosition is { } p ? Mp4ClipWriter.AudioCodec(stream, p) : null);
            MatroskaHeader? header = MatroskaSubtitleReader.ReadHeader(stream);
            ulong? number = header is null ? null : audioOf(header);
            return ClipTracks.LimitedAudioName(header?.Tracks.FirstOrDefault(t => t.Number == number)?.CodecId);
        });

        // Another video or track may have been chosen while this one was read.
        if (ReferenceEquals(file, _source) && _audioTracks?.SelectedIndex == selected) LimitedAudio = limited;
    }

    /// <summary>Moves Mark in to the playhead, or starts clipping.</summary>
    [RelayCommand]
    private async Task SetMarkInAsync()
    {
        if (!IsClipping)
        {
            await StartAsync();
            return;
        }

        if (!CanMark || _source is not { } source || MediaPlayer is not { } player) return;
        TimeSpan at = player.Position;
        TimeSpan? start = await Task.Run(async () =>
        {
            using Stream stream = await OpenAsync(source);
            return IsMp4(source) ? Mp4ClipWriter.FindStart(stream, at) : MatroskaClipWriter.FindStart(stream, at);
        });

        if (!ReferenceEquals(source, _source)) return;
        if (start is null)
        {
            Problem = ClipOutcome.CannotCut;
            return;
        }

        MarkIn = start;
        if (MarkOut <= start) MarkOut = null;
    }

    [RelayCommand]
    private void SetMarkOut()
    {
        if (CanMark && MediaPlayer is { } player) MarkOut = player.Position;
    }

    /// <summary>Asks where to save the clip, then copies the marked stretch there.</summary>
    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!CanSave || _source is not { } source || MarkIn is not { } start || MarkOut is not { } end) return;

        string type = source.FileType.ToLowerInvariant();
        bool fromMp4 = IsMp4(source);
        bool convert = ConvertAudio && HasLimitedAudio;
        string name = SafeFileName($"{_playQueue.CurrentItem?.Media.Name ?? source.DisplayName}, {(int)start.TotalMinutes}m{start.Seconds:00}s");

        // The source's own format comes first, so it is the default; a Matroska clip can also go into an MP4.
        Dictionary<string, IList<string>> types = new() { [type.TrimStart('.').ToUpperInvariant()] = [type] };
        if (convert) types = new() { ["MP4"] = [".mp4"] };
        else if (!fromMp4) types["MP4"] = [".mp4"];
        StorageFile? target = await _filesService.PickSaveFileAsync(name, types);
        if (target is null) return;

        bool toMp4 = IsMp4(target);
        var (audio, subtitle, audioPosition) = SelectedTracks();
        using CancellationTokenSource saving = new();
        _saving = saving;
        SavingName = target.Name;
        IsSaving = true;
        ClipOutcome outcome;
        try
        {
            outcome = await Task.Run(async () =>
            {
                using Stream input = await OpenAsync(source);
                using Stream output = await target.OpenStreamForWriteAsync();
                output.SetLength(0);
                MatroskaHeader? header = null;
                if (!fromMp4)
                {
                    header = MatroskaSubtitleReader.ReadHeader(input, saving.Token);
                    if (header is null) return ClipOutcome.NotSupported;
                    input.Position = 0;
                }

                Mp4Track? aac = null;
                if (convert)
                {
                    (ClipOutcome made, aac) = await ConvertAudioAsync(input, fromMp4, start, end, header is null ? null : audio(header), audioPosition, saving.Token);
                    if (aac is null) return made;
                    input.Position = 0;
                }

                if (fromMp4) return Mp4ClipWriter.Write(input, output, start, end, audioPosition, aac, saving.Token);
                return toMp4
                    ? MatroskaClipWriter.WriteMp4(input, output, start, end, aac is null ? audio(header!) : null, subtitle(header!), aac, saving.Token)
                    : MatroskaClipWriter.Write(input, output, start, end, audio(header!), subtitle(header!), saving.Token);
            }, saving.Token);
        }
        catch (OperationCanceledException)
        {
            await TryDeleteAsync(target);
            IsSaving = false;
            return;
        }
        catch (Exception e)
        {
            await TryDeleteAsync(target);
            IsSaving = false;
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.ClipSaveFailed, message: e.Message));
            return;
        }
        finally
        {
            _saving = null;
        }

        IsSaving = false;
        if (outcome is ClipOutcome.CannotConvert)
        {
            // Only this format is out; the marks stay so the clip can be saved as MKV instead.
            await TryDeleteAsync(target);
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.ClipCannotConvert));
            return;
        }

        if (outcome is not ClipOutcome.Saved)
        {
            await TryDeleteAsync(target);
            Problem = outcome;
            return;
        }

        Messenger.Send(new NotificationMessage(
            NotificationLevel.Success,
            NotificationKind.ClipSaved,
            numericValue: (end - start).TotalSeconds,
            actionContent: target.Name,
            actionCommand: new RelayCommand(() => _filesService.OpenFileLocationAsync(target))));
        Reset();
    }

    /// <summary>Stops a save in progress, or leaves clipping.</summary>
    [RelayCommand]
    private void Cancel()
    {
        if (_saving is { } saving)
        {
            saving.Cancel();
            return;
        }

        Reset();
    }

    private void Reset()
    {
        _saving?.Cancel();
        WatchAudioTracks(null);
        WatchSubtitleTracks(null);
        _source = null;
        IsClipping = false;
        MarkIn = null;
        MarkOut = null;
        Problem = null;
        LimitedAudio = null;
    }

    /// <summary>
    /// The clip's audio as stereo AAC. The lossless clip is written to the temporary folder first and LibVLC re-encodes its
    /// audio from the start, so the AAC lines up with the clip exactly.
    /// </summary>
    private async Task<(ClipOutcome Outcome, Mp4Track? Audio)> ConvertAudioAsync(Stream input, bool fromMp4, TimeSpan start,
        TimeSpan end, ulong? audioTrack, int? audioPosition, CancellationToken token)
    {
        if (MediaPlayer is not VlcMediaPlayer player) throw new InvalidOperationException("The player can't convert audio.");
        string folder = ApplicationData.Current.TemporaryFolder.Path, name = Guid.NewGuid().ToString("N");
        string clipPath = Path.Combine(folder, name + (fromMp4 ? ".mp4" : ".mkv")), aacPath = Path.Combine(folder, name + ".m4a");
        try
        {
            TimeSpan? audioStart;
            using (FileStream clip = new(clipPath, FileMode.Create, FileAccess.ReadWrite))
            {
                ClipOutcome outcome = fromMp4
                    ? Mp4ClipWriter.Write(input, clip, start, end, audioPosition, token)
                    : MatroskaClipWriter.Write(input, clip, start, end, audioTrack, null, token);
                if (outcome is not ClipOutcome.Saved) return (outcome, null);
                clip.Position = 0;
                audioStart = fromMp4
                    ? Mp4ClipWriter.AudioStart(clip)
                    : audioTrack is { } number && MatroskaSubtitleReader.ReadTrack(clip, number, token)?.Blocks is [var first, ..]
                        ? TimeSpan.FromTicks(first.StartNs / 100)
                        : null;
            }

            if (audioStart is null) throw new InvalidOperationException("The clip has no audio to convert.");
            if (!await ClipAudioConverter.ToAacAsync(player.LibVlc, clipPath, aacPath, token)) throw new InvalidOperationException("The audio couldn't be converted.");
            using FileStream aac = File.OpenRead(aacPath);
            return (ClipOutcome.Saved, Mp4ClipWriter.ReadAac(aac, audioStart.Value, end - start) ?? throw new InvalidOperationException("The converted audio is empty."));
        }
        finally
        {
            File.Delete(clipPath);
            File.Delete(aacPath);
        }
    }

    private void PlayQueueOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The marks belong to the video they were made on.
        if (e.PropertyName == nameof(PlayQueueContext.CurrentItem) && IsClipping) Reset();
    }

    /// <summary>
    /// The audio and subtitle tracks playing now, as functions of a Matroska file's tracks, and the audio's position
    /// among the audio tracks for an MP4.
    /// </summary>
    private (Func<MatroskaHeader, ulong?> Audio, Func<MatroskaHeader, ulong?> Subtitle, int? AudioPosition) SelectedTracks()
    {
        IPlaybackItem? item = MediaPlayer?.PlaybackItem;
        int[] audioIds = item?.AudioTracks.Select(track => int.TryParse(track.Id, out int id) ? id : -1).ToArray() ?? [];
        int audioIndex = item?.AudioTracks.SelectedIndex ?? -1;
        SubtitleTrackInfo[] embedded = item?.SubtitleTracks.Select(track => track.EmbeddedInfo).OfType<SubtitleTrackInfo>().ToArray() ?? [];
        int subtitleIndex = item?.SubtitleTracks.SelectedIndex ?? -1;

        // shortcut: a subtitle added from a side file has no Matroska track, so the clip is saved without it and HasSeparateSubtitles says so.
        SubtitleTrackInfo? subtitle = subtitleIndex >= 0 && subtitleIndex < item!.SubtitleTracks.Count ? item.SubtitleTracks[subtitleIndex].EmbeddedInfo : null;
        bool hasAudio = audioIndex >= 0 && audioIndex < audioIds.Length;

        // shortcut: an MP4 clip keeps no subtitles; add tx3g copying if MP4 sources with subtitles turn up.
        return (
            header => hasAudio ? ClipTracks.Audio(audioIds, audioIds[audioIndex], header.Tracks) : null,
            header => subtitle is null ? null : MatroskaSubtitleTrackMapper.Map(embedded, subtitle, header.Tracks)?.Number,
            hasAudio ? ClipTracks.AudioPosition(audioIds, audioIds[audioIndex]) : null);
    }

    private async Task<StorageFile?> ResolveSourceAsync()
    {
        if (MediaPlayer?.PlaybackItem?.Source is not IFileMediaSource fileSource) return null;
        StorageFile? file = await _filesService.ResolveFileAsync(fileSource);
        return file is not null && ClipFileTypes.Contains(file.FileType, StringComparer.OrdinalIgnoreCase) ? file : null;
    }

    private static bool IsMp4(StorageFile file) => Mp4FileTypes.Contains(file.FileType, StringComparer.OrdinalIgnoreCase);

    private static async Task<Stream> OpenAsync(StorageFile file) =>
        (await file.OpenReadAsync()).AsStreamForRead(ReadBufferSize);

    private static async Task TryDeleteAsync(StorageFile file)
    {
        try
        {
            await file.DeleteAsync(StorageDeleteOption.PermanentDelete);
        }
        catch (Exception)
        {
            // The part-written file stays; nothing more can be done here.
        }
    }

    private static string SafeFileName(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
}
