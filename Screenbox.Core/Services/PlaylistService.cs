using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.ViewModels;
using Windows.Storage;
using MediaPlaybackType = Screenbox.Core.Enums.MediaPlaybackType;

namespace Screenbox.Core.Services;

public sealed class PlaylistService : IPlaylistService
{
    private readonly IDatabaseService _databaseService;
    private readonly IQueueService _queueService;
    private readonly IPlaylistThumbnailService _thumbnailService;
    private readonly IFilesService _filesService;

    public PlaylistService(
        IDatabaseService databaseService,
        IQueueService queueService,
        IPlaylistThumbnailService thumbnailService,
        IFilesService filesService)
    {
        _databaseService = databaseService;
        _queueService = queueService;
        _thumbnailService = thumbnailService;
        _filesService = filesService;
    }

    /// <summary>
    /// Saves a playlist and all its items to the database.
    /// Existing items for the playlist are replaced atomically.
    /// </summary>
    public async Task SavePlaylistAsync(PlaylistRecordDto playlist)
    {
        PlaylistRecordDto? previous = await _databaseService.LoadPlaylistAsync(playlist.Id);
        await _databaseService.SavePlaylistAsync(playlist);

        if (previous is not null)
        {
            HashSet<string> currentTokens = playlist.Items
                .Select(item => item.Token)
                .OfType<string>()
                .Where(token => token.Length > 0)
                .ToHashSet(StringComparer.Ordinal);
            string[] removedTokens = previous.Items
                .Select(item => item.Token)
                .OfType<string>()
                .Where(token => token.Length > 0 && !currentTokens.Contains(token))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            await ReleaseUnreferencedTokensAsync(removedTokens);
        }
    }

    /// <summary>
    /// Loads a playlist and its items from the database.
    /// Returns <c>null</c> if the playlist is not found.
    /// </summary>
    public async Task<PlaylistRecordDto?> LoadPlaylistAsync(string id)
    {
        return await _databaseService.LoadPlaylistAsync(id);
    }

    /// <summary>
    /// Lists all persisted playlists, ordered by <c>last_updated</c> descending.
    /// </summary>
    public async Task<IReadOnlyList<PlaylistRecordDto>> ListPlaylistsAsync()
    {
        return await _databaseService.ListPlaylistsAsync();
    }

    /// <summary>Deletes a playlist and cascades to its items.</summary>
    public async Task DeletePlaylistAsync(string id)
    {
        PlaylistRecordDto? playlist = await _databaseService.LoadPlaylistAsync(id);
        await _databaseService.DeletePlaylistAsync(id);
        await _thumbnailService.DeleteThumbnailAsync(id);

        if (playlist is not null)
        {
            string[] removedTokens = playlist.Items
                .Select(item => item.Token)
                .OfType<string>()
                .Where(token => token.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            await ReleaseUnreferencedTokensAsync(removedTokens);
        }
    }

    /// <summary>
    /// Appends media items to an existing persistent playlist and persists the updated playlist.
    /// </summary>
    public async Task AddToPlaylistAsync(string playlistId, IReadOnlyList<MediaViewModel> items)
    {
        if (string.IsNullOrWhiteSpace(playlistId)) throw new ArgumentException("Value cannot be null or whitespace.", nameof(playlistId));
        if (items is null) throw new ArgumentNullException(nameof(items));
        if (items.Count == 0) return;

        PlaylistRecordDto? playlist = await LoadPlaylistAsync(playlistId);
        if (playlist is null)
        {
            throw new InvalidOperationException($"Playlist '{playlistId}' was not found.");
        }

        foreach (MediaViewModel m in items)
        {
            if (m is null) continue;
            if (m.Source is IFileMediaSource fileSource)
            {
                await _filesService.EnsureFileAccessTokenAsync(fileSource);
            }

            playlist.Items.Add(RawMediaRecordDto.FromMediaViewModel(m));
        }

        playlist.LastUpdated = DateTimeOffset.Now;
        await SavePlaylistAsync(playlist);
    }

    private async Task ReleaseUnreferencedTokensAsync(IReadOnlyCollection<string> candidateTokens)
    {
        if (candidateTokens.Count == 0) return;

        IReadOnlyList<PlaylistRecordDto> playlists = await _databaseService.ListPlaylistsAsync();
        HashSet<string> referencedTokens = playlists
            .SelectMany(playlist => playlist.Items)
            .Select(item => item.Token)
            .OfType<string>()
            .Where(token => token.Length > 0)
            .ToHashSet(StringComparer.Ordinal);

        foreach (string token in candidateTokens)
        {
            if (!referencedTokens.Contains(token))
            {
                _filesService.ReleaseFileAccessToken(token);
            }
        }
    }

    public async Task<IReadOnlyList<MediaViewModel>> ImportPlaylistItemsAsync(StorageFile file)
    {
        if (file is null) throw new ArgumentNullException(nameof(file));
        var queue = await _queueService.ParseQueueAsync(file);
        return queue.Items.Select(item => item.Media).ToList();
    }

    public async Task ExportPlaylistItemsAsync(IReadOnlyList<MediaViewModel> items, StorageFile file)
    {
        var sb = new StringBuilder();
        sb.AppendLine("#EXTM3U");

        foreach (MediaViewModel item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Location) || string.Equals(item.Location, "about:blank", StringComparison.Ordinal))
                continue;

            int durationSeconds = item.Duration > TimeSpan.Zero
                ? (int)Math.Round(item.Duration.TotalSeconds)
                : -1;

            string title = item.Name;
            string path = Uri.TryCreate(item.Location, UriKind.Absolute, out var uri)
                ? uri.AbsoluteUri
                : item.Location;

            sb.AppendLine($"#EXTINF:{durationSeconds},{title}")
              .AppendLine(path);
        }

        byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
        await FileIO.WriteBytesAsync(file, bytes);
    }
}
