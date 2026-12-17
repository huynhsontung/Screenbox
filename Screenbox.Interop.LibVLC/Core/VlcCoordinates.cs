using System.Runtime.InteropServices;

namespace Screenbox.Interop.LibVLC.Core;

[ExtendedLayout(ExtendedLayoutKind.CStruct)]
internal struct VlcCoordinates
{
    internal int X;
    internal int Y;
}
