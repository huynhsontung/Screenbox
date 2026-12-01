using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Windows.Media;
using Windows.Storage;
using Windows.Storage.Search;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubQueueService : IQueueService
{
    public QueueSession? CreateQueueResult { get; set; }
    public QueueSession? ParseQueueResult { get; set; }
    public QueueSession? AddNeighboringResult { get; set; }

    public List<IReadOnlyList<IStorageItem>> TryCreateQueueCalls { get; } = [];
    public List<IReadOnlyList<IStorageItem>> TryParseQueueCalls { get; } = [];
    public List<QueueSession> AddNeighboringCalls { get; } = [];

    public Task<QueueSession?> TryCreateQueueAsync(
        IReadOnlyList<IStorageItem> storageItems,
        StorageFileQueryResult? neighboringFilesQuery = null,
        CancellationToken cancellationToken = default)
    {
        TryCreateQueueCalls.Add(storageItems);
        return Task.FromResult(CreateQueueResult);
    }

    public Task<QueueSession?> TryParseQueueAsync(
        IReadOnlyList<IStorageItem> storageItems,
        StorageFile? playNext = null,
        bool expandPlaylists = true,
        CancellationToken cancellationToken = default)
    {
        TryParseQueueCalls.Add(storageItems);
        return Task.FromResult(ParseQueueResult);
    }

    public Task<QueueSession> ParseQueueAsync(MediaViewModel media, CancellationToken cancellationToken = default) =>
        Task.FromResult(new QueueSession(media));

    public Task<QueueSession> ParseQueueAsync(StorageFile file, CancellationToken cancellationToken = default) =>
        Task.FromResult(ParseQueueResult ?? new QueueSession());

    public Task<QueueSession> ParseQueueAsync(Uri uri, CancellationToken cancellationToken = default) =>
        Task.FromResult(ParseQueueResult ?? new QueueSession());

    public Task<QueueSession?> TryResolveCollectionQueueAsync(
        string sourcePath,
        string? token = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<QueueSession?>(null);

    public Task<QueueSession> AddNeighboringFilesAsync(QueueSession session, CancellationToken cancellationToken = default)
    {
        AddNeighboringCalls.Add(session);
        return Task.FromResult(AddNeighboringResult ?? session);
    }

    public QueueSession Shuffle(QueueSession session, int? preserveIndex = null) => session;

    public QueueSession RestoreFromShuffle(QueueSession session) => session;

    public void UpdateShuffleBackup(QueueSession session, NotifyCollectionChangedEventArgs e) { }

    public IReadOnlyList<int> GetMediaBufferIndices(
        int currentIndex,
        int queueCount,
        MediaPlaybackAutoRepeatMode repeatMode,
        int bufferSize = 5) => Array.Empty<int>();
}
