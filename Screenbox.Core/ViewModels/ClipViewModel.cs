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
using Windows.Storage;

namespace Screenbox.Core.ViewModels;

/// <summary>Marks a stretch of the playing video and saves it as a copy, without re-encoding.</summary>
public sealed partial class ClipViewModel : ObservableRecipient
{
    // Matroska files the writer can copy into the same format.
    private static readonly string[] ClipFileTypes = [".mkv", ".webm"];

    private const int ReadBufferSize = 128 * 1024;

    private readonly PlayerContext _playerContext;
    private readonly PlayQueueContext _playQueue;
    private readonly IFilesService _filesService;
    private StorageFile? _source;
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
        _source = await ResolveSourceAsync();
        if (_source is null)
        {
            Problem = ClipOutcome.NotMatroska;
            return;
        }

        await SetMarkInAsync();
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
            return MatroskaClipWriter.FindStart(stream, at);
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
        string name = SafeFileName($"{_playQueue.CurrentItem?.Media.Name ?? source.DisplayName}, {(int)start.TotalMinutes}m{start.Seconds:00}s");
        StorageFile? target = await _filesService.PickSaveFileAsync(name,
            new Dictionary<string, IList<string>> { [type.TrimStart('.').ToUpperInvariant()] = [type] });
        if (target is null) return;

        var (audio, subtitle) = SelectedTracks();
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
                MatroskaHeader? header = MatroskaSubtitleReader.ReadHeader(input, saving.Token);
                if (header is null) return ClipOutcome.NotMatroska;
                input.Position = 0;
                using Stream output = await target.OpenStreamForWriteAsync();
                output.SetLength(0);
                return MatroskaClipWriter.Write(input, output, start, end, audio(header), subtitle(header), saving.Token);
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
        _source = null;
        IsClipping = false;
        MarkIn = null;
        MarkOut = null;
        Problem = null;
    }

    private void PlayQueueOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The marks belong to the video they were made on.
        if (e.PropertyName == nameof(PlayQueueContext.CurrentItem) && IsClipping) Reset();
    }

    /// <summary>The audio and subtitle tracks playing now, as functions of the file's tracks.</summary>
    private (Func<MatroskaHeader, ulong?> Audio, Func<MatroskaHeader, ulong?> Subtitle) SelectedTracks()
    {
        IPlaybackItem? item = MediaPlayer?.PlaybackItem;
        int[] audioIds = item?.AudioTracks.Select(track => int.TryParse(track.Id, out int id) ? id : -1).ToArray() ?? [];
        int audioIndex = item?.AudioTracks.SelectedIndex ?? -1;
        SubtitleTrackInfo[] embedded = item?.SubtitleTracks.Select(track => track.EmbeddedInfo).OfType<SubtitleTrackInfo>().ToArray() ?? [];
        int subtitleIndex = item?.SubtitleTracks.SelectedIndex ?? -1;

        // shortcut: a subtitle added from a side file has no Matroska track, so the clip is saved without it.
        SubtitleTrackInfo? subtitle = subtitleIndex >= 0 && subtitleIndex < item!.SubtitleTracks.Count ? item.SubtitleTracks[subtitleIndex].EmbeddedInfo : null;
        return (
            header => audioIndex >= 0 && audioIndex < audioIds.Length ? ClipTracks.Audio(audioIds, audioIds[audioIndex], header.Tracks) : null,
            header => subtitle is null ? null : MatroskaSubtitleTrackMapper.Map(embedded, subtitle, header.Tracks)?.Number);
    }

    private async Task<StorageFile?> ResolveSourceAsync()
    {
        if (MediaPlayer?.PlaybackItem?.Source is not IFileMediaSource fileSource) return null;
        StorageFile? file = await _filesService.ResolveFileAsync(fileSource);
        return file is not null && ClipFileTypes.Contains(file.FileType, StringComparer.OrdinalIgnoreCase) ? file : null;
    }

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
