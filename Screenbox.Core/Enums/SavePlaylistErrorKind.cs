namespace Screenbox.Core.Enums;

/// <summary>
/// Classifies validation and I/O errors when exporting a playlist in the in-app save dialog.
/// </summary>
public enum SavePlaylistErrorKind
{
    None,
    EmptyFileName,
    InvalidFileName,
    NoTargetFolder,
    ReadOnlyOrAccessDenied,
    IoFailure
}
