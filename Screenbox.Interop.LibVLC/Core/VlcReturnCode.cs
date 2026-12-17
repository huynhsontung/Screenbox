namespace Screenbox.Interop.LibVLC.Core;

/// <summary>
/// Error values.
/// </summary>
/// <remarks>
/// Reference: <a href="https://github.com/videolan/vlc/blob/3.0.x/include/vlc_common.h#L359-L370">vlc_common.h#L359-L370</a>
/// </remarks>
internal enum VlcReturnCode
{
    Success = 0,

    Generic = -1,

    NoMemory = -2,

    Timeout = -3,

    NoModule = -4,

    NoObject = -5,

    NoVariable = -6,

    BadVariable = -7,

    NoItem = -8
}
