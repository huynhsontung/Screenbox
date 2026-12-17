using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Screenbox.Interop.LibVLC.Core;

/// <summary>
/// Common VLC object definitions.
/// </summary>
/// <remarks>
/// Native bindings for <c>vlc_objects.h</c>.
/// <para>
/// Reference: <a href="https://github.com/videolan/vlc/blob/3.0.x/include/vlc_objects.h">vlc_objects.h</a>
/// </para>
/// </remarks>
internal partial class VlcObjects
{
    internal partial struct Native
    {
        [LibraryImport(Constants.CoreLibraryName, EntryPoint = "vlc_list_children")]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial VlcList* VlcListChildren(IntPtr obj);

        [LibraryImport(Constants.CoreLibraryName, EntryPoint = "vlc_list_release")]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void VlcListRelease(VlcList* list);
    }
}
