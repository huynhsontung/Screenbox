using System.Runtime.InteropServices;

namespace Screenbox.E2E.Tests.Infrastructure;

/// <summary>
/// Activates packaged UWP applications using <c>IApplicationActivationManager</c>.
/// </summary>
public static class AppActivator
{
    private static readonly Guid ApplicationActivationManagerClsid = new("45BA127D-10A8-46EA-8AB7-56EA9078943C");
    private static readonly Guid ShellItemIid = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
    private static readonly Guid ShellItemArrayIid = new("B63EA76D-1F85-456F-A19C-48159EFA858B");

    /// <summary>
    /// Launches a packaged application by AUMID with optional launch arguments.
    /// </summary>
    /// <param name="aumid">The Application User Model ID of the target app.</param>
    /// <param name="arguments">Optional activation arguments.</param>
    /// <returns>The activated process ID.</returns>
    public static int Launch(string aumid, string? arguments = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(aumid);

        var manager = CreateActivationManager();
        try
        {
            manager.ActivateApplication(aumid, arguments, ActivateOptions.None, out uint processId);
            return checked((int)processId);
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }
    }

    /// <summary>
    /// Activates a packaged application as if the user opened the specified file with it,
    /// without modifying system default file associations.
    /// </summary>
    /// <param name="aumid">The Application User Model ID of the target app.</param>
    /// <param name="filePath">The full path to an existing file to activate.</param>
    /// <returns>The activated process ID.</returns>
    /// <exception cref="FileNotFoundException">Thrown when <paramref name="filePath"/> does not exist.</exception>
    public static int LaunchWithFile(string aumid, string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(aumid);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        return LaunchWithFiles(aumid, (string[])[filePath]);
    }

    /// <summary>
    /// Activates a packaged application with multiple files via a single <c>IShellItemArray</c>,
    /// without modifying system default file associations.
    /// </summary>
    /// <param name="aumid">The Application User Model ID of the target app.</param>
    /// <param name="filePaths">The full paths to existing files to activate.</param>
    /// <returns>The activated process ID.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="filePaths"/> is empty.</exception>
    /// <exception cref="FileNotFoundException">Thrown when any file in <paramref name="filePaths"/> does not exist.</exception>
    public static int LaunchWithFiles(string aumid, IReadOnlyList<string> filePaths)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(aumid);
        ArgumentNullException.ThrowIfNull(filePaths);
        if (filePaths.Count == 0)
        {
            throw new ArgumentException("At least one file path must be provided.", nameof(filePaths));
        }

        if (filePaths.Count == 1)
        {
            string fullPath = Path.GetFullPath(filePaths[0]);
            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException("The media file for activation does not exist.", fullPath);
            }

            IntPtr shellItemPtr = IntPtr.Zero;
            IntPtr shellItemArrayPtr = IntPtr.Zero;
            IApplicationActivationManager? singleManager = null;

            try
            {
                int itemHr = SHCreateItemFromParsingName(fullPath, IntPtr.Zero, in ShellItemIid, out shellItemPtr);
                Marshal.ThrowExceptionForHR(itemHr);

                int arrayHr = SHCreateShellItemArrayFromShellItem(shellItemPtr, in ShellItemArrayIid, out shellItemArrayPtr);
                Marshal.ThrowExceptionForHR(arrayHr);

                singleManager = CreateActivationManager();
                singleManager.ActivateForFile(aumid, shellItemArrayPtr, "open", out uint processId);
                return checked((int)processId);
            }
            finally
            {
                if (singleManager is not null)
                {
                    Marshal.ReleaseComObject(singleManager);
                }

                if (shellItemArrayPtr != IntPtr.Zero)
                {
                    Marshal.Release(shellItemArrayPtr);
                }

                if (shellItemPtr != IntPtr.Zero)
                {
                    Marshal.Release(shellItemPtr);
                }
            }
        }

        var pidls = new IntPtr[filePaths.Count];
        IntPtr multiShellItemArrayPtr = IntPtr.Zero;
        IApplicationActivationManager? manager = null;

        try
        {
            for (int i = 0; i < filePaths.Count; i++)
            {
                string fullPath = Path.GetFullPath(filePaths[i]);
                if (!File.Exists(fullPath))
                {
                    throw new FileNotFoundException("The media file for activation does not exist.", fullPath);
                }

                int parseHr = SHParseDisplayName(fullPath, IntPtr.Zero, out pidls[i], sfgaoIn: 0, out _);
                Marshal.ThrowExceptionForHR(parseHr);
            }

            int arrayHr = SHCreateShellItemArrayFromIDLists(checked((uint)pidls.Length), pidls, out multiShellItemArrayPtr);
            Marshal.ThrowExceptionForHR(arrayHr);

            manager = CreateActivationManager();
            manager.ActivateForFile(aumid, multiShellItemArrayPtr, "open", out uint processId);
            return checked((int)processId);
        }
        finally
        {
            if (manager is not null)
            {
                Marshal.ReleaseComObject(manager);
            }

            if (multiShellItemArrayPtr != IntPtr.Zero)
            {
                Marshal.Release(multiShellItemArrayPtr);
            }

            foreach (IntPtr pidl in pidls)
            {
                if (pidl != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(pidl);
                }
            }
        }
    }

    private static IApplicationActivationManager CreateActivationManager()
    {
        Type? comType = Type.GetTypeFromCLSID(ApplicationActivationManagerClsid, throwOnError: true);
        object instance = Activator.CreateInstance(comType!)
            ?? throw new InvalidOperationException("Failed to create ApplicationActivationManager COM instance.");

        return (IApplicationActivationManager)instance;
    }

    [Flags]
    private enum ActivateOptions
    {
        None = 0x00000000
    }

    [ComImport]
    [Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        void ActivateApplication(
            [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string? arguments,
            ActivateOptions options,
            out uint processId);

        void ActivateForFile(
            [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            IntPtr itemArray,
            [MarshalAs(UnmanagedType.LPWStr)] string? verb,
            out uint processId);

        void ActivateForProtocol(
            [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            IntPtr itemArray,
            out uint processId);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        in Guid riid,
        out IntPtr ppv);

    [DllImport("shell32.dll")]
    private static extern int SHCreateShellItemArrayFromShellItem(
        IntPtr psi,
        in Guid riid,
        out IntPtr ppv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszName,
        IntPtr pbc,
        out IntPtr ppidl,
        uint sfgaoIn,
        out uint psfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHCreateShellItemArrayFromIDLists(
        uint cidl,
        [MarshalAs(UnmanagedType.LPArray)] IntPtr[] rgpidl,
        out IntPtr ppsiItemArray);
}
