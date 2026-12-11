using System;

namespace Screenbox.Interop.LibVLC.Core;

/// <summary>
/// Variable types.
/// </summary>
/// <remarks>
/// Reference: <a href="https://github.com/videolan/vlc/blob/3.0.x/include/vlc_variables.h#L43-L70">vlc_variables.h#L43-L70</a>
/// </remarks>
[Flags]
internal enum VlcVariableType : int
{
    Void = 0x0010,
    Bool = 0x0020,
    Integer = 0x0030,
    String = 0x0040,
    Float = 0x0050,
    Address = 0x0070,
    Coordinates = 0x00A0,

    // Additive flags
    HasChoice = 0x1000,
    IsCommand = 0x2000,

    // Creation flag
    DoInherit = 0x8000,
}
