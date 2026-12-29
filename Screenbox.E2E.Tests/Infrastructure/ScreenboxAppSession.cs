using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Exceptions;
using FlaUI.UIA3;

namespace Screenbox.E2E.Tests.Infrastructure;

/// <summary>
/// Manages the lifecycle and UI Automation session of a packaged Screenbox instance during an E2E test.
/// </summary>
public sealed class ScreenboxAppSession : IAsyncDisposable
{
    /// <summary>
    /// Name of the environment variable that configures where failure screenshots and UIA dumps are saved.
    /// </summary>
    public const string ArtifactsDirectoryEnvironmentVariable = "SCREENBOX_E2E_ARTIFACTS_DIR";

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);

    private readonly UIA3Automation _automation;
    private readonly ResolvedAppPackage _package;
    private readonly string _testName;
    private bool _disposed;

    private ScreenboxAppSession(
        string testName,
        ResolvedAppPackage package,
        Process process,
        UIA3Automation automation,
        Window mainWindow)
    {
        _testName = testName;
        _package = package;
        Process = process;
        _automation = automation;
        MainWindow = mainWindow;
    }

    /// <summary>
    /// Gets the FlaUI window handle for the running Screenbox instance.
    /// </summary>
    public Window MainWindow { get; }

    /// <summary>
    /// Gets the activated Screenbox process.
    /// </summary>
    public Process Process { get; }

    /// <summary>
    /// Gets the resolved package family name for this session.
    /// </summary>
    public string PackageFamilyName => _package.PackageFamilyName;

    /// <summary>
    /// Gets the underlying UIA3 automation instance.
    /// </summary>
    public UIA3Automation Automation => _automation;

    /// <summary>
    /// Cold-launches Screenbox and waits for its top-level UWP window to appear.
    /// </summary>
    /// <param name="testName">The test name used for artifact file naming.</param>
    /// <param name="timeout">Optional startup timeout.</param>
    /// <returns>An active <see cref="ScreenboxAppSession"/>.</returns>
    public static Task<ScreenboxAppSession> LaunchAsync(string testName, TimeSpan? timeout = null)
    {
        return StartAsync(testName, package => AppActivator.Launch(package.Aumid), timeout);
    }

    /// <summary>
    /// Activates Screenbox with a media file via <c>ActivateForFile</c> and waits for its window to appear.
    /// </summary>
    /// <param name="testName">The test name used for artifact file naming.</param>
    /// <param name="filePath">The path to the media file to open.</param>
    /// <param name="timeout">Optional startup timeout.</param>
    /// <returns>An active <see cref="ScreenboxAppSession"/>.</returns>
    public static Task<ScreenboxAppSession> LaunchWithFileAsync(string testName, string filePath, TimeSpan? timeout = null)
    {
        return StartAsync(testName, package => AppActivator.LaunchWithFile(package.Aumid, filePath), timeout);
    }

    /// <summary>
    /// Activates Screenbox with multiple media files via <c>ActivateForFile</c> and waits for its window to appear.
    /// </summary>
    /// <param name="testName">The test name used for artifact file naming.</param>
    /// <param name="filePaths">The paths to the media files to open.</param>
    /// <param name="timeout">Optional startup timeout.</param>
    /// <returns>An active <see cref="ScreenboxAppSession"/>.</returns>
    public static Task<ScreenboxAppSession> LaunchWithFilesAsync(
        string testName,
        IReadOnlyList<string> filePaths,
        TimeSpan? timeout = null)
    {
        return StartAsync(testName, package => AppActivator.LaunchWithFiles(package.Aumid, filePaths), timeout);
    }

    /// <summary>
    /// Activates Screenbox with a media file without terminating the running instance,
    /// exercising warm <c>OnFileActivated</c> single-instance redirection.
    /// </summary>
    /// <param name="filePath">The path to the media file to open.</param>
    public void ActivateWithFile(string filePath)
    {
        _ = AppActivator.LaunchWithFile(_package.Aumid, filePath);
    }

    /// <summary>
    /// Ensures the Screenbox process is still running.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if the process has exited unexpectedly.</exception>
    public void AssertProcessAlive()
    {
        Process.Refresh();
        if (Process.HasExited)
        {
            string exitCode = TryFormatExitCode(Process);
            throw new InvalidOperationException(
                $"Screenbox process (PID {Process.Id}) exited unexpectedly with code {exitCode}.");
        }
    }

    /// <summary>
    /// Waits until exactly one Screenbox process is running for this session's package family,
    /// giving any transient redirecting process time to exit.
    /// </summary>
    /// <param name="timeout">Optional wait timeout.</param>
    public async Task AssertSingleInstanceAsync(TimeSpan? timeout = null)
    {
        await WaitUntilAsync<int?>(
            () => UwpWindowFinder.CountPackageProcesses(_package.PackageFamilyName),
            count => count == 1,
            $"exactly 1 running Screenbox process for '{_package.PackageFamilyName}'",
            timeout).ConfigureAwait(false);
    }

    /// <summary>
    /// Ensures the <c>CriticalErrorInfo</c> overlay is not currently visible in the UI tree.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if a critical error view is visible.</exception>
    public void AssertNoCriticalError()
    {
        AssertProcessAlive();

        AutomationElement? errorElement = MainWindow.FindFirstDescendant(cf => cf.ByAutomationId("CriticalErrorInfo"));
        if (errorElement is null)
        {
            return;
        }

        try
        {
            bool isOffscreen = errorElement.Properties.IsOffscreen.ValueOrDefault;
            var bounds = errorElement.BoundingRectangle;
            bool hasVisibleSize = bounds.Width > 0 && bounds.Height > 0;
            if (!isOffscreen && hasVisibleSize)
            {
                throw new InvalidOperationException("Screenbox displayed the CriticalErrorInfo overlay.");
            }
        }
        catch (ElementNotAvailableException)
        {
            // Element was removed or collapsed during inspection.
        }
        catch (COMException)
        {
            // Transient UIA error while element was transitioning out of view.
        }
    }

    /// <summary>
    /// Waits until a descendant element with the given <c>AutomationId</c> is present in the window.
    /// </summary>
    /// <param name="automationId">The target UIA <c>AutomationId</c>.</param>
    /// <param name="timeout">Optional wait timeout.</param>
    /// <returns>The discovered <see cref="AutomationElement"/>.</returns>
    public Task<AutomationElement> WaitForElementByIdAsync(string automationId, TimeSpan? timeout = null)
    {
        return WaitUntilAsync(
            () => MainWindow.FindFirstDescendant(cf => cf.ByAutomationId(automationId)),
            element => element is not null,
            $"element with AutomationId '{automationId}'",
            timeout);
    }

    /// <summary>
    /// Repeatedly evaluates <paramref name="probe"/> until <paramref name="predicate"/> returns <see langword="true"/>
    /// or the timeout expires.
    /// </summary>
    /// <typeparam name="T">The probed value type.</typeparam>
    /// <param name="probe">A delegate returning the latest observed value.</param>
    /// <param name="predicate">A delegate determining whether the value satisfies the wait condition.</param>
    /// <param name="description">A human-readable description for timeout diagnostics.</param>
    /// <param name="timeout">Optional wait timeout.</param>
    /// <returns>The first value satisfying <paramref name="predicate"/>.</returns>
    public async Task<T> WaitUntilAsync<T>(
        Func<T?> probe,
        Func<T, bool> predicate,
        string description,
        TimeSpan? timeout = null)
    {
        TimeSpan effectiveTimeout = timeout ?? DefaultTimeout;
        var stopwatch = Stopwatch.StartNew();
        T? lastValue = default;

        while (stopwatch.Elapsed < effectiveTimeout)
        {
            AssertProcessAlive();

            try
            {
                lastValue = probe();
                if (lastValue is not null && predicate(lastValue))
                {
                    return lastValue;
                }
            }
            catch (ElementNotAvailableException)
            {
                // Transient while XAML updates the UIA tree.
            }
            catch (COMException)
            {
                // Transient UIA interop failure during layout/navigation.
            }

            await Task.Delay(PollInterval).ConfigureAwait(false);
        }

        throw new TimeoutException(
            $"Timed out after {effectiveTimeout.TotalSeconds:F1}s waiting for {description}. Last observed value: '{lastValue}'.");
    }

    /// <summary>
    /// Captures a screenshot and bounded-depth UIA visual tree dump to assist debugging test failures.
    /// </summary>
    /// <param name="reason">The failure message to record in the dump file.</param>
    public void CaptureFailureArtifacts(string reason)
    {
        try
        {
            string artifactsDir = Environment.GetEnvironmentVariable(ArtifactsDirectoryEnvironmentVariable)
                ?? Path.Combine(Environment.CurrentDirectory, "TestResults", "E2E");

            Directory.CreateDirectory(artifactsDir);

            string safeTestName = SanitizeFileName(_testName);
            string timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
            string prefix = Path.Combine(artifactsDir, $"{safeTestName}_{timestamp}");

            try
            {
                using var capture = Capture.Element(MainWindow);
                capture.ToFile($"{prefix}.png");
            }
            catch
            {
                try
                {
                    using var screenCapture = Capture.Screen();
                    screenCapture.ToFile($"{prefix}_screen.png");
                }
                catch
                {
                    // Screenshot capture is best-effort on headless/locked sessions.
                }
            }

            var treeBuilder = new StringBuilder();
            treeBuilder.AppendLine($"Test: {_testName}");
            treeBuilder.AppendLine($"Package: {_package.Aumid}");
            treeBuilder.AppendLine($"PID: {Process.Id}");
            treeBuilder.AppendLine($"Reason: {reason}");
            treeBuilder.AppendLine();
            treeBuilder.AppendLine("UIA Tree:");
            DumpTree(MainWindow, treeBuilder, depth: 0, maxDepth: 6);
            File.WriteAllText($"{prefix}_uia.txt", treeBuilder.ToString());
        }
        catch
        {
            // Never mask the original test exception with artifact capture failures.
        }
    }

    /// <summary>
    /// Closes the Screenbox window cleanly (falling back to termination if needed) and releases UIA resources.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            Process.Refresh();
            if (!Process.HasExited)
            {
                try
                {
                    MainWindow.Close();
                }
                catch
                {
                    // Ignore close errors if window is already tearing down.
                }

                bool exited = await Task.Run(() => Process.WaitForExit(5000)).ConfigureAwait(false);
                if (!exited)
                {
                    UwpWindowFinder.TerminatePackageProcesses(_package.PackageFamilyName);
                }
            }

            if (UwpWindowFinder.CountPackageProcesses(_package.PackageFamilyName) > 0)
            {
                UwpWindowFinder.TerminatePackageProcesses(_package.PackageFamilyName);
            }
        }
        catch
        {
            UwpWindowFinder.TerminatePackageProcesses(_package.PackageFamilyName);
        }
        finally
        {
            Process.Dispose();
            _automation.Dispose();
        }
    }

    private static async Task<ScreenboxAppSession> StartAsync(
        string testName,
        Func<ResolvedAppPackage, int> activate,
        TimeSpan? timeout)
    {
        TimeSpan effectiveTimeout = timeout ?? DefaultTimeout;
        ResolvedAppPackage package = AppPackageResolver.Resolve();

        // Terminate stale instances of the target package so multi-instance redirection
        // in Program.cs never redirects activation away from the launched PID.
        UwpWindowFinder.TerminatePackageProcesses(package.PackageFamilyName);

        int? processId = null;
        Process? process = null;
        UIA3Automation? automation = null;

        try
        {
            processId = activate(package);
            process = Process.GetProcessById(processId.Value);
            automation = new UIA3Automation();

            var stopwatch = Stopwatch.StartNew();
            Window? mainWindow = null;

            while (stopwatch.Elapsed < effectiveTimeout)
            {
                process.Refresh();
                if (process.HasExited)
                {
                    throw new InvalidOperationException(
                        $"Screenbox process (PID {process.Id}) exited during startup with code {TryFormatExitCode(process)}.");
                }

                IntPtr windowHandle = UwpWindowFinder.TryFindWindowForProcess(processId.Value);
                if (windowHandle != IntPtr.Zero)
                {
                    try
                    {
                        mainWindow = automation.FromHandle(windowHandle).AsWindow();
                        break;
                    }
                    catch (TimeoutException)
                    {
                        // UWP window exists before its UI thread finishes initial layout and responds to UIA.
                    }
                    catch (COMException)
                    {
                        // Retry while the XAML UI thread finishes initializing.
                    }
                    catch (ElementNotAvailableException)
                    {
                        // Window handle is still transitioning during startup.
                    }
                }

                await Task.Delay(PollInterval).ConfigureAwait(false);
            }

            if (mainWindow is null)
            {
                throw new TimeoutException(
                    $"Timed out after {effectiveTimeout.TotalSeconds:F1}s waiting for the Screenbox window (PID {processId}) to respond to UIA.");
            }

            return new ScreenboxAppSession(testName, package, process, automation, mainWindow);
        }
        catch (Exception ex)
        {
            CaptureStartupFailureArtifacts(testName, package, processId, process, ex.ToString());
            UwpWindowFinder.TerminatePackageProcesses(package.PackageFamilyName);
            process?.Dispose();
            automation?.Dispose();
            throw;
        }
    }

    private static void CaptureStartupFailureArtifacts(
        string testName,
        ResolvedAppPackage package,
        int? processId,
        Process? process,
        string reason)
    {
        try
        {
            string artifactsDir = Environment.GetEnvironmentVariable(ArtifactsDirectoryEnvironmentVariable)
                ?? Path.Combine(Environment.CurrentDirectory, "TestResults", "E2E");

            Directory.CreateDirectory(artifactsDir);

            string safeTestName = SanitizeFileName(testName);
            string timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
            string prefix = Path.Combine(artifactsDir, $"{safeTestName}_{timestamp}");

            try
            {
                using var screenCapture = Capture.Screen();
                screenCapture.ToFile($"{prefix}_startup_screen.png");
            }
            catch
            {
                // Desktop screenshot capture is best-effort on headless/locked sessions.
            }

            string pidDisplay = processId?.ToString() ?? "N/A";
            string hasExitedDisplay = "unknown";
            string exitCode = "N/A";
            if (process is not null)
            {
                try
                {
                    process.Refresh();
                    hasExitedDisplay = process.HasExited.ToString();
                    if (process.HasExited)
                    {
                        exitCode = TryFormatExitCode(process);
                    }
                }
                catch
                {
                    // Process state may be unavailable if the handle is already closed.
                }
            }
            else if (processId.HasValue)
            {
                int? win32ExitCode = UwpWindowFinder.TryGetExitCode(processId.Value);
                if (win32ExitCode.HasValue)
                {
                    hasExitedDisplay = bool.TrueString;
                    exitCode = $"{win32ExitCode.Value} (0x{win32ExitCode.Value:X8})";
                }
            }

            var diagnostics = new StringBuilder();
            diagnostics.AppendLine($"Test: {testName}");
            diagnostics.AppendLine($"Package: {package.Aumid}");
            diagnostics.AppendLine($"PID: {pidDisplay}");
            diagnostics.AppendLine($"HasExited: {hasExitedDisplay}");
            diagnostics.AppendLine($"ExitCode: {exitCode}");
            diagnostics.AppendLine($"Reason: {reason}");
            File.WriteAllText($"{prefix}_startup.txt", diagnostics.ToString());
        }
        catch
        {
            // Never mask the original startup exception with artifact capture failures.
        }
    }

    private static void DumpTree(AutomationElement element, StringBuilder builder, int depth, int maxDepth)
    {
        if (depth > maxDepth)
        {
            return;
        }

        string indent = new(' ', depth * 2);
        string controlType = "Unknown";
        string automationId = string.Empty;
        string name = string.Empty;
        bool isOffscreen = false;

        try
        {
            controlType = element.Properties.ControlType.ValueOrDefault.ToString();
            automationId = element.Properties.AutomationId.ValueOrDefault ?? string.Empty;
            name = element.Properties.Name.ValueOrDefault ?? string.Empty;
            isOffscreen = element.Properties.IsOffscreen.ValueOrDefault;
        }
        catch
        {
            builder.AppendLine($"{indent}<unavailable>");
            return;
        }

        builder.AppendLine($"{indent}{controlType} [Id='{automationId}', Name='{name}', Offscreen={isOffscreen}]");

        AutomationElement[] children;
        try
        {
            children = element.FindAllChildren();
        }
        catch
        {
            return;
        }

        foreach (AutomationElement child in children)
        {
            DumpTree(child, builder, depth + 1, maxDepth);
        }
    }

    private static string TryFormatExitCode(Process process)
    {
        try
        {
            int code = process.ExitCode;
            return $"{code} (0x{code:X8})";
        }
        catch (InvalidOperationException)
        {
            int? win32ExitCode = UwpWindowFinder.TryGetExitCode(process.Id);
            return win32ExitCode.HasValue
                ? $"{win32ExitCode.Value} (0x{win32ExitCode.Value:X8})"
                : "unknown";
        }
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalidChars = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            builder.Append(Array.IndexOf(invalidChars, c) >= 0 ? '_' : c);
        }

        return builder.ToString();
    }
}
