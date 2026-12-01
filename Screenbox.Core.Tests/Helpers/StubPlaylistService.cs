using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubPlaylistService : IPlaylistService
{
    public IReadOnlyList<PlaylistRecordDto> PlaylistsToReturn { get; set; } = Array.Empty<PlaylistRecordDto>();
    public IReadOnlyList<MediaViewModel> ImportResult { get; set; } = Array.Empty<MediaViewModel>();

    public List<PlaylistRecordDto> SavedPlaylists { get; } = [];
    public List<string> DeletedIds { get; } = [];
    public List<StorageFile> ImportCalls { get; } = [];
    public List<(IReadOnlyList<MediaViewModel> Items, StorageFile File)> ExportCalls { get; } = [];

    public Task SavePlaylistAsync(PlaylistRecordDto playlist)
    {
        SavedPlaylists.Add(playlist);
        return Task.CompletedTask;
    }

    public Task<PlaylistRecordDto?> LoadPlaylistAsync(string id) =>
        Task.FromResult<PlaylistRecordDto?>(null);

    public Task<IReadOnlyList<PlaylistRecordDto>> ListPlaylistsAsync() =>
        Task.FromResult(PlaylistsToReturn);

    public Task DeletePlaylistAsync(string id)
    {
        DeletedIds.Add(id);
        return Task.CompletedTask;
    }

    public Task AddToPlaylistAsync(string playlistId, IReadOnlyList<MediaViewModel> items) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<MediaViewModel>> ImportPlaylistItemsAsync(StorageFile file)
    {
        ImportCalls.Add(file);
        return Task.FromResult(ImportResult);
    }

    public Task ExportPlaylistItemsAsync(IReadOnlyList<MediaViewModel> items, StorageFile file)
    {
        ExportCalls.Add((items, file));
        return Task.CompletedTask;
    }
}
