using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Screenbox.Core.Services;

/// <summary>
/// Default <see cref="IInAppPickerService"/> dispatching picker requests via <see cref="IMessenger"/>
/// on Xbox / Ten-Foot mode and delegating to <see cref="IFilesService"/> on Desktop.
/// </summary>
public sealed class InAppPickerService : IInAppPickerService
{
    private readonly IFilesService _filesService;
    private readonly IPlatformInfoService _platformInfo;
    private readonly GeneralSettingsContext _generalSettings;
    private readonly IMessenger _messenger;

    public InAppPickerService(
        IFilesService filesService,
        IPlatformInfoService platformInfo,
        GeneralSettingsContext generalSettings,
        IMessenger? messenger = null)
    {
        _filesService = filesService;
        _platformInfo = platformInfo;
        _generalSettings = generalSettings;
        _messenger = messenger ?? WeakReferenceMessenger.Default;
    }

    /// <inheritdoc/>
    public bool ShouldUseInAppPicker => _platformInfo.IsXbox || _generalSettings.UseTenFootUi;

    /// <inheritdoc/>
    public async Task<InAppPickerResult?> PickFileAsync(
        IReadOnlyList<string> allowedExtensions,
        InAppPickerMode mode = InAppPickerMode.OpenFiles,
        IReadOnlyList<string>? desktopFormats = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(allowedExtensions);
        if (ShouldUseInAppPicker)
        {
            var request = new InAppPickerRequest(mode, allowedExtensions, AllowMultiple: false);
            return await SendPickerRequestAsync(new InAppPickerRequestMessage(request, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }

        IReadOnlyList<string> formats = desktopFormats ?? allowedExtensions;
        StorageFile? file = await _filesService.PickFileAsync([.. formats]).AsTask(cancellationToken).ConfigureAwait(false);
        return file is null ? null : InAppPickerResult.FromFiles((StorageFile[])[file]);
    }

    /// <inheritdoc/>
    public async Task<InAppPickerResult?> PickMultipleFilesAsync(
        IReadOnlyList<string>? allowedExtensions = null,
        CancellationToken cancellationToken = default)
    {
        if (ShouldUseInAppPicker)
        {
            IReadOnlyList<string> effectiveExtensions = allowedExtensions is { Count: > 0 }
                ? allowedExtensions
                : FilesHelpers.SupportedFormats;
            var request = new InAppPickerRequest(InAppPickerMode.OpenFiles, effectiveExtensions, AllowMultiple: true);
            return await SendPickerRequestAsync(new InAppPickerRequestMessage(request, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }

        string[] formats = allowedExtensions is { Count: > 0 } ? [.. allowedExtensions] : [];
        IReadOnlyList<StorageFile>? files = await _filesService.PickMultipleFilesAsync(formats).AsTask(cancellationToken)
            .ConfigureAwait(false);
        return files is { Count: > 0 } ? InAppPickerResult.FromFiles(files) : null;
    }

    /// <inheritdoc/>
    public async Task<InAppPickerResult?> PickFolderAsync(CancellationToken cancellationToken = default)
    {
        if (ShouldUseInAppPicker)
        {
            var request = new InAppPickerRequest(InAppPickerMode.OpenFolder, Array.Empty<string>(), AllowMultiple: false);
            return await SendPickerRequestAsync(new InAppPickerRequestMessage(request, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }

        StorageFolder? folder = await _filesService.PickFolderAsync().AsTask(cancellationToken).ConfigureAwait(false);
        return folder is null ? null : InAppPickerResult.FromFolder(folder);
    }

    /// <inheritdoc/>
    public async Task<InAppPickerResult?> PickSavePlaylistAsync(
        string suggestedFileName,
        string playlistFileDisplayName = "M3U8",
        string defaultExtension = ".m3u8",
        CancellationToken cancellationToken = default)
    {
        if (ShouldUseInAppPicker)
        {
            var request = new InAppPickerRequest(
                InAppPickerMode.ExportPlaylist,
                (string[])[defaultExtension],
                AllowMultiple: false,
                SuggestedFileName: suggestedFileName,
                DefaultExtension: defaultExtension,
                PlaylistFileDisplayName: playlistFileDisplayName);
            return await SendPickerRequestAsync(new InAppSavePlaylistRequestMessage(request, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }

        var saveFileTypes = new Dictionary<string, IList<string>> { [playlistFileDisplayName] = [defaultExtension] };
        StorageFile? file = await _filesService
            .PickSaveFileAsync(suggestedFileName, saveFileTypes, PickerLocationId.MusicLibrary)
            .AsTask(cancellationToken)
            .ConfigureAwait(false);
        return file is null ? null : InAppPickerResult.FromSaveFile(file);
    }

    private async Task<InAppPickerResult?> SendPickerRequestAsync<TMessage>(
        TMessage message,
        CancellationToken cancellationToken)
        where TMessage : AsyncRequestMessage<InAppPickerResult?>
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        TMessage request = _messenger.Send(message);
        if (!request.HasReceivedResponse)
        {
            return null;
        }

        try
        {
            return await request.Response.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }
}
