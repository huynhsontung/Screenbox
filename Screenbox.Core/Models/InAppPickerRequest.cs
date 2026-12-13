using System.Collections.Generic;
using Screenbox.Core.Enums;

namespace Screenbox.Core.Models;

/// <summary>
/// Describes a picker request dispatched by <see cref="Services.IInAppPickerService"/>.
/// </summary>
public sealed record InAppPickerRequest(
    InAppPickerMode Mode,
    IReadOnlyList<string> AllowedExtensions,
    bool AllowMultiple = false,
    string? SuggestedFileName = null,
    string? DefaultExtension = ".m3u8",
    string? PlaylistFileDisplayName = null,
    InAppPickerSourceTab? InitialTab = null);
