using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Helpers;

public sealed class RecordingInAppPickerService : IInAppPickerService
{
    public bool ShouldUseInAppPicker { get; set; }

    public InAppPickerResult? PickFileResult { get; set; }
    public InAppPickerResult? PickMultipleFilesResult { get; set; }
    public InAppPickerResult? PickFolderResult { get; set; }
    public InAppPickerResult? PickSavePlaylistResult { get; set; }
    public Exception? ExceptionToThrow { get; set; }

    public List<(IReadOnlyList<string> AllowedExtensions, InAppPickerMode Mode, IReadOnlyList<string>? DesktopFormats)> PickFileCalls { get; } = [];
    public List<IReadOnlyList<string>?> PickMultipleFilesCalls { get; } = [];
    public int PickFolderCount { get; private set; }
    public List<(string SuggestedFileName, string PlaylistFileDisplayName, string DefaultExtension)> PickSavePlaylistCalls { get; } = [];

    public Task<InAppPickerResult?> PickFileAsync(
        IReadOnlyList<string> allowedExtensions,
        InAppPickerMode mode = InAppPickerMode.OpenFiles,
        IReadOnlyList<string>? desktopFormats = null,
        CancellationToken cancellationToken = default)
    {
        PickFileCalls.Add((allowedExtensions, mode, desktopFormats));
        if (ExceptionToThrow is not null)
        {
            return Task.FromException<InAppPickerResult?>(ExceptionToThrow);
        }

        return Task.FromResult(PickFileResult);
    }

    public Task<InAppPickerResult?> PickMultipleFilesAsync(
        IReadOnlyList<string>? allowedExtensions = null,
        CancellationToken cancellationToken = default)
    {
        PickMultipleFilesCalls.Add(allowedExtensions);
        if (ExceptionToThrow is not null)
        {
            return Task.FromException<InAppPickerResult?>(ExceptionToThrow);
        }

        return Task.FromResult(PickMultipleFilesResult);
    }

    public Task<InAppPickerResult?> PickFolderAsync(CancellationToken cancellationToken = default)
    {
        PickFolderCount++;
        if (ExceptionToThrow is not null)
        {
            return Task.FromException<InAppPickerResult?>(ExceptionToThrow);
        }

        return Task.FromResult(PickFolderResult);
    }

    public Task<InAppPickerResult?> PickSavePlaylistAsync(
        string suggestedFileName,
        string playlistFileDisplayName = "M3U8",
        string defaultExtension = ".m3u8",
        CancellationToken cancellationToken = default)
    {
        PickSavePlaylistCalls.Add((suggestedFileName, playlistFileDisplayName, defaultExtension));
        if (ExceptionToThrow is not null)
        {
            return Task.FromException<InAppPickerResult?>(ExceptionToThrow);
        }

        return Task.FromResult(PickSavePlaylistResult);
    }
}
