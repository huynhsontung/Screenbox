using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;

namespace Screenbox.Core.Services;

/// <summary>
/// Routes file, folder, subtitle, and playlist picker flows through either the dedicated in-app picker
/// (on Xbox or in Ten-Foot mode) or native system pickers on Desktop.
/// </summary>
public interface IInAppPickerService
{
    /// <summary>
    /// Gets a value indicating whether picker flows should use the dedicated in-app picker instead of WinRT system pickers.
    /// </summary>
    bool ShouldUseInAppPicker { get; }

    /// <summary>
    /// Picks a single file matching <paramref name="allowedExtensions"/>.
    /// </summary>
    Task<InAppPickerResult?> PickFileAsync(
        IReadOnlyList<string> allowedExtensions,
        InAppPickerMode mode = InAppPickerMode.OpenFiles,
        IReadOnlyList<string>? desktopFormats = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Picks one or more media files matching <paramref name="allowedExtensions"/> (or default supported formats when null).
    /// </summary>
    Task<InAppPickerResult?> PickMultipleFilesAsync(
        IReadOnlyList<string>? allowedExtensions = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Picks a single local, USB, or network folder.
    /// </summary>
    Task<InAppPickerResult?> PickFolderAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Picks a destination file or target folder and filename for exporting a playlist.
    /// </summary>
    Task<InAppPickerResult?> PickSavePlaylistAsync(
        string suggestedFileName,
        string playlistFileDisplayName = "M3U8",
        string defaultExtension = ".m3u8",
        CancellationToken cancellationToken = default);
}
