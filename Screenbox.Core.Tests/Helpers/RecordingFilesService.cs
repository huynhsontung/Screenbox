using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Search;

namespace Screenbox.Core.Tests.Helpers;

public sealed partial class RecordingFilesService : IFilesService
{
    public StorageFile? PickFileResult { get; set; }
    public IReadOnlyList<StorageFile>? PickMultipleFilesResult { get; set; }
    public StorageFile? PickSaveFileResult { get; set; }
    public StorageFolder? PickFolderResult { get; set; }
    public Exception? ExceptionToThrowOnPick { get; set; }
    public StorageFolder? FrameCaptureFolderResult { get; set; }
    public string SetFrameCaptureFolderToken { get; set; } = "frame-capture-token";
    public StorageFile? SaveSnapshotResult { get; set; }
    public StorageFile? TryGetFileFromPathResult { get; set; }
    public StorageFolder? TryGetFolderFromPathResult { get; set; }
    public StorageFile? ResolveFileResult { get; set; }

    public List<string[]> PickFileCalls { get; } = [];
    public List<string[]> PickMultipleFilesCalls { get; } = [];
    public List<(string SuggestedFileName, IDictionary<string, IList<string>> FileTypes, PickerLocationId StartLocation)> PickSaveFileCalls { get; } = [];
    public int PickFolderCount { get; private set; }
    public List<string> OpenFileLocationPathCalls { get; } = [];
    public List<StorageFile> OpenFileLocationFileCalls { get; } = [];
    public List<StorageFolder> OpenFolderCalls { get; } = [];
    public List<(StorageFolder Folder, string? PreviousToken)> SetFrameCaptureFolderCalls { get; } = [];
    public List<(IMediaPlayer Player, string Token)> SaveSnapshotCalls { get; } = [];

    public Task<StorageFileQueryResult?> GetNeighboringFilesQueryAsync(StorageFile file, QueryOptions? options = null) =>
        Task.FromResult<StorageFileQueryResult?>(null);

    public Task<StorageFile?> GetNextFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) =>
        Task.FromResult<StorageFile?>(null);

    public Task<StorageFile?> GetPreviousFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) =>
        Task.FromResult<StorageFile?>(null);

    public StorageItemQueryResult GetSupportedItems(StorageFolder folder) =>
        folder.CreateItemQueryWithOptions(new QueryOptions(CommonFileQuery.DefaultQuery, FilesHelpers.SupportedFormats));

    public IAsyncOperation<uint> GetSupportedItemCountAsync(StorageFolder folder) =>
        GetSupportedItems(folder).GetItemCountAsync();

    public IAsyncOperation<StorageFile> PickFileAsync(params string[] formats)
    {
        PickFileCalls.Add(formats);
        if (ExceptionToThrowOnPick is not null)
        {
            return Task.FromException<StorageFile>(ExceptionToThrowOnPick).AsAsyncOperation();
        }

        return Task.FromResult(PickFileResult!).AsAsyncOperation();
    }

    public IAsyncOperation<IReadOnlyList<StorageFile>> PickMultipleFilesAsync(params string[] formats)
    {
        PickMultipleFilesCalls.Add(formats);
        if (ExceptionToThrowOnPick is not null)
        {
            return Task.FromException<IReadOnlyList<StorageFile>>(ExceptionToThrowOnPick).AsAsyncOperation();
        }

        return Task.FromResult(PickMultipleFilesResult!).AsAsyncOperation();
    }

    public IAsyncOperation<StorageFile> PickSaveFileAsync(
        string suggestedFileName,
        IDictionary<string, IList<string>> fileTypes,
        PickerLocationId startLocation = PickerLocationId.ComputerFolder)
    {
        PickSaveFileCalls.Add((suggestedFileName, fileTypes, startLocation));
        if (ExceptionToThrowOnPick is not null)
        {
            return Task.FromException<StorageFile>(ExceptionToThrowOnPick).AsAsyncOperation();
        }

        return Task.FromResult(PickSaveFileResult!).AsAsyncOperation();
    }

    public IAsyncOperation<StorageFolder> PickFolderAsync()
    {
        PickFolderCount++;
        if (ExceptionToThrowOnPick is not null)
        {
            return Task.FromException<StorageFolder>(ExceptionToThrowOnPick).AsAsyncOperation();
        }

        return Task.FromResult(PickFolderResult!).AsAsyncOperation();
    }

    public Task OpenFileLocationAsync(string path)
    {
        OpenFileLocationPathCalls.Add(path);
        return Task.CompletedTask;
    }

    public Task OpenFileLocationAsync(StorageFile file)
    {
        OpenFileLocationFileCalls.Add(file);
        return Task.CompletedTask;
    }

    public Task OpenFolderAsync(StorageFolder folder)
    {
        OpenFolderCalls.Add(folder);
        return Task.CompletedTask;
    }

    public string? AddToRecent(IStorageItem item) => null;

    public IAsyncOperation<StorageFolder> GetFrameCaptureFolderAsync(string token) =>
        Task.FromResult(FrameCaptureFolderResult!).AsAsyncOperation();

    public string SetFrameCaptureFolder(StorageFolder folder, string? previousToken = null)
    {
        SetFrameCaptureFolderCalls.Add((folder, previousToken));
        return SetFrameCaptureFolderToken;
    }

    public Task<StorageFile> SaveSnapshotAsync(IMediaPlayer mediaPlayer, string frameCaptureFolderToken)
    {
        SaveSnapshotCalls.Add((mediaPlayer, frameCaptureFolderToken));
        return Task.FromResult(SaveSnapshotResult!);
    }

    public Task<StorageFile?> TryGetFileFromPathAsync(string path) => Task.FromResult(TryGetFileFromPathResult);

    public Task<StorageFolder?> TryGetFolderFromPathAsync(string path) => Task.FromResult(TryGetFolderFromPathResult);

    public Task<StorageFile?> TryGetFileFromTokenAsync(string? token) => Task.FromResult<StorageFile?>(null);

    public Task<StorageFolder?> TryGetFolderFromTokenAsync(string? token) => Task.FromResult<StorageFolder?>(null);

    public Task<StorageFile?> ResolveFileAsync(IFileMediaSource fileSource) =>
        Task.FromResult(ResolveFileResult ?? fileSource.StorageFile);
}
