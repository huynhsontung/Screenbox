using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Windows.Storage;

namespace Screenbox.Core.ViewModels;

public sealed partial class PropertyViewModel : ObservableObject
{
    public IReadOnlyList<MediaMetadata> MediaProperties { get; private set; } = Array.Empty<MediaMetadata>();

    public IReadOnlyList<MediaMetadata> VideoProperties { get; private set; } = Array.Empty<MediaMetadata>();

    public IReadOnlyList<MediaMetadata> AudioProperties { get; private set; } = Array.Empty<MediaMetadata>();

    public IReadOnlyList<MediaMetadata> FileProperties { get; private set; } = Array.Empty<MediaMetadata>();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFileLocationCommand))]
    public partial bool CanNavigateToFile { get; set; }

    private readonly IFilesService _filesService;
    private readonly ISourceMetadataService _sourceMetadataService;
    private readonly IPlaybackMetadataService _playbackMetadataService;
    private readonly PlayerContext _playerContext;
    private readonly IPlayerService _playerService;
    private readonly IPlayQueueBufferManager _bufferManager;
    private StorageFile? _mediaFile;
    private Uri? _mediaUri;
    private string? _mediaFilePath;

    public PropertyViewModel(
        IFilesService filesService,
        ISourceMetadataService sourceMetadataService,
        IPlaybackMetadataService playbackMetadataService,
        PlayerContext playerContext,
        IPlayerService playerService,
        IPlayQueueBufferManager bufferManager)
    {
        _filesService = filesService;
        _sourceMetadataService = sourceMetadataService;
        _playbackMetadataService = playbackMetadataService;
        _playerContext = playerContext;
        _playerService = playerService;
        _bufferManager = bufferManager;
    }

    /// <summary>
    /// Loads media metadata on demand for the specified <paramref name="media"/> item
    /// and refreshes the property collections.
    /// </summary>
    /// <param name="media">The media view model whose properties are being inspected.</param>
    public async Task LoadPropertiesAsync(MediaViewModel media)
    {
        if (!media.DetailsLoaded)
        {
            await media.LoadDetailsAsync(_sourceMetadataService);
        }

        if (_bufferManager.TryGetPlaybackItem(media, out IPlaybackItem? bufferedItem))
        {
            await media.LoadDetailsAsync(_playbackMetadataService, bufferedItem);
        }
        else if (_playerContext.MediaPlayer is { } mediaPlayer)
        {
            if (mediaPlayer.PlaybackItem is { } activeItem && ReferenceEquals(activeItem.Source, media.Source))
            {
                await media.LoadDetailsAsync(_playbackMetadataService, activeItem);
            }
            else
            {
                try
                {
                    using IPlaybackItem tempItem = _playerService.CreatePlaybackItem(
                        mediaPlayer,
                        media.Source,
                        media.Options.Count > 0 ? media.Options.ToArray() : Array.Empty<string>());
                    await media.LoadDetailsAsync(_playbackMetadataService, tempItem);
                }
                catch (Exception)
                {
                    // Ignore playback item creation failures during property inspection
                }
            }
        }

        StorageFile? resolvedFile = media.Source is IFileMediaSource fileSource
            ? await _filesService.ResolveFileAsync(fileSource)
            : null;

        UpdateProperties(media, resolvedFile);
    }

    /// <summary>
    /// Populates the property collections with metadata keys and values from the given <paramref name="media"/> item.
    /// </summary>
    public void UpdateProperties(MediaViewModel media) => UpdateProperties(media, resolvedFile: null);

    private void UpdateProperties(MediaViewModel media, StorageFile? resolvedFile)
    {
        List<MediaMetadata> mediaEntries = new();
        List<MediaMetadata> videoEntries = new();
        List<MediaMetadata> audioEntries = new();
        List<MediaMetadata> fileEntries = new();

        switch (media.MediaType)
        {
            case MediaPlaybackType.Video:
                mediaEntries.Add(new MediaMetadata(MediaProperty.Title, string.IsNullOrEmpty(media.MediaInfo.VideoProperties.Title)
                    ? media.Name
                    : media.MediaInfo.VideoProperties.Title));
                mediaEntries.Add(new MediaMetadata(MediaProperty.Subtitle, media.MediaInfo.VideoProperties.Subtitle));
                mediaEntries.Add(new MediaMetadata(MediaProperty.Year, media.MediaInfo.VideoProperties.Year > 0
                    ? media.MediaInfo.VideoProperties.Year.ToString()
                    : string.Empty));
                mediaEntries.Add(new MediaMetadata(MediaProperty.Producers, string.Join("; ", media.MediaInfo.VideoProperties.Producers)));
                mediaEntries.Add(new MediaMetadata(MediaProperty.Writers, string.Join("; ", media.MediaInfo.VideoProperties.Writers)));
                mediaEntries.Add(new MediaMetadata(MediaProperty.Length, Humanizer.ToDuration(media.MediaInfo.VideoProperties.Duration)));

                AddVideoProperties(videoEntries, media.MediaInfo.VideoProperties);
                AddAudioProperties(audioEntries, media.MediaInfo.MusicProperties);
                break;

            case MediaPlaybackType.Music:
                mediaEntries.Add(new MediaMetadata(MediaProperty.Title, media.MediaInfo.MusicProperties.Title));
                mediaEntries.Add(new MediaMetadata(MediaProperty.ContributingArtists, media.MediaInfo.MusicProperties.Artist));
                mediaEntries.Add(new MediaMetadata(MediaProperty.Album, media.MediaInfo.MusicProperties.Album));
                mediaEntries.Add(new MediaMetadata(MediaProperty.AlbumArtist, media.MediaInfo.MusicProperties.AlbumArtist));
                mediaEntries.Add(new MediaMetadata(MediaProperty.Composers, string.Join("; ", media.MediaInfo.MusicProperties.Composers)));
                mediaEntries.Add(new MediaMetadata(MediaProperty.Genre, string.Join("; ", media.MediaInfo.MusicProperties.Genre)));
                mediaEntries.Add(new MediaMetadata(MediaProperty.Track, media.MediaInfo.MusicProperties.TrackNumber.ToString()));
                mediaEntries.Add(new MediaMetadata(MediaProperty.Year, media.MediaInfo.MusicProperties.Year > 0
                    ? media.MediaInfo.MusicProperties.Year.ToString()
                    : string.Empty));
                mediaEntries.Add(new MediaMetadata(MediaProperty.Length, Humanizer.ToDuration(media.MediaInfo.MusicProperties.Duration)));

                AddAudioProperties(audioEntries, media.MediaInfo.MusicProperties);
                break;
        }

        switch (media.Source)
        {
            case IFileMediaSource fileSource:
                _mediaFile = resolvedFile ?? (fileSource.TryGetStorageFile(out StorageFile? cachedFile) ? cachedFile : null);
                _mediaFilePath = fileSource.Path;
                _mediaUri = null;
                CanNavigateToFile = true;
                fileEntries.Add(new MediaMetadata(MediaProperty.FileType, fileSource.FileType));
                if (_mediaFile != null)
                {
                    fileEntries.Add(new MediaMetadata(MediaProperty.ContentType, _mediaFile.ContentType));
                }
                fileEntries.Add(new MediaMetadata(MediaProperty.Size, BytesToHumanReadable((long)media.MediaInfo.Size)));
                fileEntries.Add(new MediaMetadata(MediaProperty.LastModified, media.MediaInfo.DateModified.ToString()));
                break;
            case IUriMediaSource uriSource:
                _mediaFile = null;
                _mediaFilePath = null;
                _mediaUri = uriSource.Uri;
                CanNavigateToFile = uriSource.Uri.IsFile;
                break;
        }

        MediaProperties = mediaEntries;
        VideoProperties = videoEntries;
        AudioProperties = audioEntries;
        FileProperties = fileEntries;
    }

    private static void AddVideoProperties(List<MediaMetadata> videoEntries, VideoInfo video)
    {
        if (!string.IsNullOrWhiteSpace(video.Codec))
        {
            videoEntries.Add(new MediaMetadata(MediaProperty.Codec, video.Codec));
        }

        if (video.Width > 0 && video.Height > 0)
        {
            videoEntries.Add(new MediaMetadata(MediaProperty.Resolution, $"{video.Width}×{video.Height}"));
        }

        if (double.IsFinite(video.FrameRate) && Math.Round(video.FrameRate, 2) > 0)
        {
            videoEntries.Add(new MediaMetadata(MediaProperty.FrameRate, $"{video.FrameRate:0.##} fps"));
        }

        if (video.Bitrate > 0)
        {
            videoEntries.Add(new MediaMetadata(MediaProperty.BitRate, FormatBitrate(video.Bitrate)));
        }
    }

    private static void AddAudioProperties(List<MediaMetadata> audioEntries, MusicInfo music)
    {
        if (!string.IsNullOrWhiteSpace(music.Codec))
        {
            audioEntries.Add(new MediaMetadata(MediaProperty.Codec, music.Codec));
        }

        if (music.Bitrate > 0)
        {
            audioEntries.Add(new MediaMetadata(MediaProperty.BitRate, FormatBitrate(music.Bitrate)));
        }

        if (music.SampleRate > 0)
        {
            audioEntries.Add(new MediaMetadata(MediaProperty.SampleRate, FormatSampleRate(music.SampleRate)));
        }

        if (music.Channels > 0)
        {
            audioEntries.Add(new MediaMetadata(MediaProperty.Channels, music.Channels.ToString()));
        }
    }

    private static string FormatBitrate(uint bitrate)
    {
        return bitrate >= 1000 ? $"{bitrate / 1000} kbps" : $"{bitrate} bps";
    }

    private static string FormatSampleRate(uint sampleRate)
    {
        return sampleRate >= 1000 ? $"{sampleRate / 1000.0:0.###} kHz" : $"{sampleRate} Hz";
    }

    [RelayCommand(CanExecute = nameof(CanNavigateToFile))]
    private void OpenFileLocation()
    {
        if (_mediaFile != null)
            _filesService.OpenFileLocationAsync(_mediaFile);
        else if (!string.IsNullOrEmpty(_mediaFilePath))
            _filesService.OpenFileLocationAsync(_mediaFilePath);
        else if (_mediaUri != null)
            _filesService.OpenFileLocationAsync(_mediaUri.OriginalString);
    }

    // https://stackoverflow.com/a/11124118
    private static string BytesToHumanReadable(long byteCount)
    {
        // Get absolute value
        long absCount = byteCount < 0 ? -byteCount : byteCount;
        // Determine the suffix and readable value
        string suffix;
        double readable;
        if (absCount >= 0x1000000000000000) // Exabyte
        {
            suffix = "EB";
            readable = byteCount >> 50;
        }
        else if (absCount >= 0x4000000000000) // Petabyte
        {
            suffix = "PB";
            readable = byteCount >> 40;
        }
        else if (absCount >= 0x10000000000) // Terabyte
        {
            suffix = "TB";
            readable = byteCount >> 30;
        }
        else if (absCount >= 0x40000000) // Gigabyte
        {
            suffix = "GB";
            readable = byteCount >> 20;
        }
        else if (absCount >= 0x100000) // Megabyte
        {
            suffix = "MB";
            readable = byteCount >> 10;
        }
        else if (absCount >= 0x400) // Kilobyte
        {
            suffix = "KB";
            readable = byteCount;
        }
        else
        {
            return byteCount.ToString("0 B"); // Byte
        }
        // Divide by 1024 to get fractional value
        readable = readable / 1024;
        // Return formatted number with suffix
        return readable.ToString("0.## ") + suffix;
    }
}
