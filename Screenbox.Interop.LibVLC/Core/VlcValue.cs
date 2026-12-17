using System;
using System.Runtime.InteropServices;

namespace Screenbox.Interop.LibVLC.Core;

/// <summary>
/// VLC value structure.
/// </summary>
/// <remarks>
/// Managed mirror of <c>vlc_value_t</c>.
/// <para>
/// Reference: <a href="https://github.com/videolan/vlc/blob/3.0.x/include/vlc_common.h#L334-L347">vlc_value_t</a>
/// </para>
/// </remarks>
[ExtendedLayout(ExtendedLayoutKind.CUnion)]
internal unsafe struct VlcValue
{
    internal long Integer;

    [MarshalAs(UnmanagedType.I1)]
    internal bool Boolean;

    internal float Float;

    internal IntPtr String;

    internal IntPtr Address;

    internal VlcList* List;

    internal VlcCoordinates Coordinates;
}
