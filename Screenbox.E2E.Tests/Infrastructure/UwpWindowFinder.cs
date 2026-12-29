using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Screenbox.E2E.Tests.Infrastructure;

/// <summary>
/// Provides Win32 helpers for locating UWP app windows hosted by <c>ApplicationFrameHost.exe</c>
/// and terminating leftover processes belonging to a specific package family.
/// </summary>
public static class UwpWindowFinder
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint StillActive = 259;
    private const uint WmClose = 0x0010;
    private const int ErrorInsufficientBuffer = 122;
    private const int ErrorSuccess = 0;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    /// <summary>
    /// Attempts to find a visible top-level window owned by, or hosting a child window owned by,
    /// the specified process ID.
    /// </summary>
    /// <param name="processId">The target UWP process ID.</param>
    /// <returns>The matching top-level window handle, or <see cref="IntPtr.Zero"/> if not found yet.</returns>
    public static IntPtr TryFindWindowForProcess(int processId)
    {
        uint targetPid = unchecked((uint)processId);
        IntPtr matchedWindow = IntPtr.Zero;
        IntPtr fallbackWindow = IntPtr.Zero;

        EnumWindows((topHwnd, _) =>
        {
            if (!IsWindowVisible(topHwnd))
            {
                return true;
            }

            GetWindowThreadProcessId(topHwnd, out uint topPid);
            if (topPid == targetPid)
            {
                matchedWindow = topHwnd;
                return false;
            }

            bool hasTargetChild = false;
            EnumChildWindows(topHwnd, (childHwnd, _) =>
            {
                GetWindowThreadProcessId(childHwnd, out uint childPid);
                if (childPid == targetPid)
                {
                    hasTargetChild = true;
                    return false;
                }

                return true;
            }, IntPtr.Zero);

            if (hasTargetChild)
            {
                string className = GetWindowClassName(topHwnd);
                if (string.Equals(className, "ApplicationFrameWindow", StringComparison.Ordinal))
                {
                    matchedWindow = topHwnd;
                    return false;
                }

                if (fallbackWindow == IntPtr.Zero)
                {
                    fallbackWindow = topHwnd;
                }
            }

            return true;
        }, IntPtr.Zero);

        return matchedWindow != IntPtr.Zero ? matchedWindow : fallbackWindow;
    }

    /// <summary>
    /// Attempts to retrieve the exit code of a terminated process using <c>GetExitCodeProcess</c>.
    /// </summary>
    /// <param name="processId">The target process ID.</param>
    /// <returns>The process exit code, or <see langword="null"/> if the process is still active or cannot be queried.</returns>
    public static int? TryGetExitCode(int processId)
    {
        IntPtr processHandle = OpenProcess(ProcessQueryLimitedInformation, bInheritHandle: false, processId);
        if (processHandle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            if (!GetExitCodeProcess(processHandle, out uint exitCode) || exitCode == StillActive)
            {
                return null;
            }

            return unchecked((int)exitCode);
        }
        finally
        {
            CloseHandle(processHandle);
        }
    }

    /// <summary>
    /// Counts running <c>Screenbox</c> processes in the current Windows session that belong to the specified package family name.
    /// </summary>
    /// <param name="packageFamilyName">The package family name to match.</param>
    /// <returns>The number of matching active processes.</returns>
    public static int CountPackageProcesses(string packageFamilyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageFamilyName);

        int currentSessionId = GetCurrentSessionId();
        int count = 0;
        foreach (var process in Process.GetProcessesByName("Screenbox"))
        {
            using (process)
            {
                if (!IsInCurrentSession(process, currentSessionId))
                {
                    continue;
                }

                string? processFamilyName = TryGetPackageFamilyName(process.Id);
                if (!string.Equals(processFamilyName, packageFamilyName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    if (!process.HasExited)
                    {
                        count++;
                    }
                }
                catch
                {
                    // Process may have exited between enumeration and check.
                }
            }
        }

        return count;
    }

    /// <summary>
    /// Terminates any running <c>Screenbox</c> processes in the current Windows session that belong to the specified package family name.
    /// </summary>
    /// <param name="packageFamilyName">The package family name to match.</param>
    public static void TerminatePackageProcesses(string packageFamilyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageFamilyName);

        int currentSessionId = GetCurrentSessionId();
        foreach (var process in Process.GetProcessesByName("Screenbox"))
        {
            using (process)
            {
                if (!IsInCurrentSession(process, currentSessionId))
                {
                    continue;
                }

                string? processFamilyName = TryGetPackageFamilyName(process.Id);
                if (!string.Equals(processFamilyName, packageFamilyName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(5000);
                    }
                }
                catch
                {
                    // Process may have exited between check and termination.
                }
            }
        }
    }

    /// <summary>
    /// Posts <c>WM_CLOSE</c> to a top-level UWP <c>ApplicationFrameWindow</c>, since UIA <c>WindowPattern.Close</c>
    /// is not supported on packaged app frames.
    /// </summary>
    /// <param name="windowHandle">The target top-level window handle.</param>
    /// <returns><see langword="true"/> if the message was posted successfully; otherwise, <see langword="false"/>.</returns>
    public static bool RequestCloseWindow(IntPtr windowHandle)
    {
        return PostMessage(windowHandle, WmClose, IntPtr.Zero, IntPtr.Zero);
    }

    private static int GetCurrentSessionId()
    {
        using var currentProcess = Process.GetCurrentProcess();
        return currentProcess.SessionId;
    }

    private static bool IsInCurrentSession(Process process, int currentSessionId)
    {
        try
        {
            return process.SessionId == currentSessionId;
        }
        catch
        {
            // Process may have exited or denied session query before matching.
            return false;
        }
    }

    private static string? TryGetPackageFamilyName(int processId)
    {
        IntPtr processHandle = OpenProcess(ProcessQueryLimitedInformation, bInheritHandle: false, processId);
        if (processHandle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            uint length = 0;
            int result = GetPackageFamilyName(processHandle, ref length, null);
            if (result != ErrorInsufficientBuffer || length == 0)
            {
                return null;
            }

            var buffer = new StringBuilder(checked((int)length));
            result = GetPackageFamilyName(processHandle, ref length, buffer);
            return result == ErrorSuccess ? buffer.ToString() : null;
        }
        finally
        {
            CloseHandle(processHandle);
        }
    }

    private static string GetWindowClassName(IntPtr hWnd)
    {
        var buffer = new StringBuilder(256);
        int length = GetClassName(hWnd, buffer, buffer.Capacity);
        return length > 0 ? buffer.ToString() : string.Empty;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackageFamilyName(
        IntPtr hProcess,
        ref uint packageFamilyNameLength,
        StringBuilder? packageFamilyName);
}
