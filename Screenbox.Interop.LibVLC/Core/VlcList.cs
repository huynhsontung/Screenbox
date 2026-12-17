using System.Runtime.InteropServices;

namespace Screenbox.Interop.LibVLC.Core;

/// <summary>
/// VLC list structure.
/// </summary>
/// <remarks>
/// Managed mirror of <c>vlc_list_t</c>.
/// <para>
/// Reference: <a href="https://github.com/videolan/vlc/blob/3.0.x/include/vlc_common.h#L349-L357">vlc_list_t</a>
/// </para>
/// </remarks>
[ExtendedLayout(ExtendedLayoutKind.CStruct)]
internal unsafe struct VlcList
{
    internal int Type;

    internal int Count;

    internal VlcValue* Values;
}
