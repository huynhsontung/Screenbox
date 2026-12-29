using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using Screenbox.E2E.Tests.Infrastructure;

namespace Screenbox.E2E.Tests;

/// <summary>
/// Black-box E2E smoke tests for the packaged Screenbox app.
/// Expects single-instance mode (<c>UseMultipleInstances</c> disabled, which is the default).
/// </summary>
[NotInParallel("ScreenboxE2E")]
public sealed class SmokeTests
{
    [Test]
    public async Task ColdLaunch_DisplaysMainShellWithoutCriticalError()
    {
        await using var session = await ScreenboxAppSession.LaunchAsync(nameof(ColdLaunch_DisplaysMainShellWithoutCriticalError));
        try
        {
            AutomationElement navView = await session.WaitForElementByIdAsync("NavView");
            AutomationElement homeNavItem = await session.WaitForElementByIdAsync("HomeNavItem");

            await Assert.That(navView).IsNotNull();
            await Assert.That(homeNavItem).IsNotNull();
            session.AssertProcessAlive();
            await session.AssertSingleInstanceAsync();
            session.AssertNoCriticalError();
        }
        catch (Exception ex)
        {
            session.CaptureFailureArtifacts(ex.Message);
            throw;
        }
    }

    [Test]
    public async Task Navigation_SwitchesPrimaryPagesWithoutCrashing()
    {
        await using var session = await ScreenboxAppSession.LaunchAsync(nameof(Navigation_SwitchesPrimaryPagesWithoutCrashing));
        try
        {
            await session.WaitForElementByIdAsync("NavView");

            AutomationElement settingsNavItem = await session.WaitForElementByIdAsync("SettingsNavItem");
            InvokeNavigationItem(settingsNavItem);

            AutomationElement settingsMarker = await WaitForAnyElementByIdAsync(
                session,
                "SettingsPage toggle switch",
                "UseMultipleInstancesToggleSwitch",
                "AdvancedModeToggleSwitch");

            await Assert.That(settingsMarker).IsNotNull();
            session.AssertNoCriticalError();

            AutomationElement playQueueNavItem = await session.WaitForElementByIdAsync("PlayQueueNavItem");
            InvokeNavigationItem(playQueueNavItem);

            AutomationElement playQueueMarker = await session.WaitForElementByIdAsync("HeaderAddButton");
            await Assert.That(playQueueMarker).IsNotNull();
            session.AssertNoCriticalError();

            AutomationElement playlistsNavItem = await session.WaitForElementByIdAsync("PlaylistsNavItem");
            InvokeNavigationItem(playlistsNavItem);

            AutomationElement playlistsMarker = await WaitForAnyElementByIdAsync(
                session,
                "PlaylistsPage content marker",
                "HeaderCreateButton",
                "PlaylistsGridView",
                "NoPlaylistsPanel",
                "NoPlaylistsViewer");

            await Assert.That(playlistsMarker).IsNotNull();
            session.AssertNoCriticalError();

            AutomationElement homeNavItem = await session.WaitForElementByIdAsync("HomeNavItem");
            InvokeNavigationItem(homeNavItem);

            AutomationElement homeMarker = await WaitForAnyElementByIdAsync(
                session,
                "HomePage content marker",
                "HeaderOpenButton",
                "RecentFilesGridView",
                "WelcomePanel",
                "WelcomeViewer");

            await Assert.That(homeMarker).IsNotNull();
            session.AssertNoCriticalError();
        }
        catch (Exception ex)
        {
            session.CaptureFailureArtifacts(ex.Message);
            throw;
        }
    }

    [Test]
    public async Task FileActivation_AutoStartsAudioPlayback()
    {
        const string mediaBaseName = "screenbox-e2e-test";
        using var mediaGenerator = new TestMediaGenerator();
        string wavPath = mediaGenerator.CreateTempWavFile(mediaBaseName, durationSeconds: 30);

        await using var session = await ScreenboxAppSession.LaunchWithFileAsync(
            nameof(FileActivation_AutoStartsAudioPlayback),
            wavPath);

        try
        {
            AutomationElement titleElement = await session.WaitForElementByIdAsync("TitleBarTitleTextBlock");
            AutomationElement playPauseButton = await session.WaitForElementByIdAsync("PlayPauseButton");
            AutomationElement seekBarSlider = await session.WaitForElementByIdAsync("SeekBarSlider");
            AutomationElement minimizeButton = await session.WaitForElementByIdAsync("MinimizePlayerButton");

            string title = await session.WaitUntilAsync(
                () => titleElement.Properties.Name.ValueOrDefault,
                name => name.Contains(mediaBaseName, StringComparison.OrdinalIgnoreCase),
                $"media title containing '{mediaBaseName}'");

            await Assert.That(title).Contains(mediaBaseName, StringComparison.OrdinalIgnoreCase);

            await AssertPlaybackAutoStartedAndCanPauseResumeAsync(session, playPauseButton, seekBarSlider);
            session.AssertNoCriticalError();

            InvokeElement(minimizeButton);

            AutomationElement navView = await session.WaitForElementByIdAsync("NavView");
            AutomationElement homeNavItem = await session.WaitForElementByIdAsync("HomeNavItem");
            await Assert.That(navView).IsNotNull();
            await Assert.That(homeNavItem).IsNotNull();
            session.AssertNoCriticalError();
        }
        catch (Exception ex)
        {
            session.CaptureFailureArtifacts(ex.Message);
            throw;
        }
    }

    [Test]
    public async Task FileActivation_AutoStartsVideoPlayback()
    {
        const string mediaBaseName = "screenbox-e2e-video";
        using var mediaGenerator = new TestMediaGenerator();
        string aviPath = mediaGenerator.CreateTempAviFile(mediaBaseName, durationSeconds: 30);

        await using var session = await ScreenboxAppSession.LaunchWithFileAsync(
            nameof(FileActivation_AutoStartsVideoPlayback),
            aviPath);

        try
        {
            AutomationElement titleElement = await session.WaitForElementByIdAsync("TitleBarTitleTextBlock");
            AutomationElement playPauseButton = await session.WaitForElementByIdAsync("PlayPauseButton");
            AutomationElement seekBarSlider = await session.WaitForElementByIdAsync("SeekBarSlider");
            AutomationElement minimizeButton = await session.WaitForElementByIdAsync("MinimizePlayerButton");

            string title = await session.WaitUntilAsync(
                () => titleElement.Properties.Name.ValueOrDefault,
                name => name.Contains(mediaBaseName, StringComparison.OrdinalIgnoreCase),
                $"media title containing '{mediaBaseName}'");

            await Assert.That(title).Contains(mediaBaseName, StringComparison.OrdinalIgnoreCase);

            await AssertPlaybackAutoStartedAndCanPauseResumeAsync(session, playPauseButton, seekBarSlider);
            session.AssertNoCriticalError();

            InvokeElement(minimizeButton);

            AutomationElement navView = await session.WaitForElementByIdAsync("NavView");
            AutomationElement homeNavItem = await session.WaitForElementByIdAsync("HomeNavItem");
            await Assert.That(navView).IsNotNull();
            await Assert.That(homeNavItem).IsNotNull();
            session.AssertNoCriticalError();
        }
        catch (Exception ex)
        {
            session.CaptureFailureArtifacts(ex.Message);
            throw;
        }
    }

    [Test]
    public async Task FileActivation_WarmLaunch_RedirectsToRunningInstance()
    {
        const string firstBaseName = "screenbox-e2e-warm-1";
        const string secondBaseName = "screenbox-e2e-warm-2";
        using var mediaGenerator = new TestMediaGenerator();
        string firstPath = mediaGenerator.CreateTempWavFile(firstBaseName, durationSeconds: 12);
        string secondPath = mediaGenerator.CreateTempWavFile(secondBaseName, durationSeconds: 6);

        await using var session = await ScreenboxAppSession.LaunchWithFileAsync(
            nameof(FileActivation_WarmLaunch_RedirectsToRunningInstance),
            firstPath);

        try
        {
            AutomationElement titleElement = await session.WaitForElementByIdAsync("TitleBarTitleTextBlock");
            AutomationElement seekBarSlider = await session.WaitForElementByIdAsync("SeekBarSlider");

            string firstTitle = await session.WaitUntilAsync(
                () => titleElement.Properties.Name.ValueOrDefault,
                name => name.Contains(firstBaseName, StringComparison.OrdinalIgnoreCase),
                $"initial media title containing '{firstBaseName}'");

            await Assert.That(firstTitle).Contains(firstBaseName, StringComparison.OrdinalIgnoreCase);

            double? firstMaxMs = await session.WaitUntilAsync(
                () => TryGetRangeMaximum(seekBarSlider),
                max => max is >= 10000,
                "SeekBarSlider maximum >= 10000ms for first track");

            await Assert.That(firstMaxMs!.Value).IsGreaterThanOrEqualTo(10000);

            session.ActivateWithFile(secondPath);
            session.AssertProcessAlive();

            string secondTitle = await session.WaitUntilAsync(
                () => titleElement.Properties.Name.ValueOrDefault,
                name => name.Contains(secondBaseName, StringComparison.OrdinalIgnoreCase),
                $"redirected media title containing '{secondBaseName}'");

            await Assert.That(secondTitle).Contains(secondBaseName, StringComparison.OrdinalIgnoreCase);

            double? secondMaxMs = await session.WaitUntilAsync(
                () => TryGetRangeMaximum(seekBarSlider),
                max => max is >= 4000 and <= 8000,
                "SeekBarSlider maximum between 4000ms and 8000ms for redirected track");

            await Assert.That(secondMaxMs!.Value).IsGreaterThanOrEqualTo(4000);
            await Assert.That(secondMaxMs.Value).IsLessThanOrEqualTo(8000);

            double? firstPositionMs = await session.WaitUntilAsync(
                () => TryGetRangeValue(seekBarSlider),
                value => value is > 0,
                "redirected SeekBarSlider position advancing above 0ms");

            await Assert.That(firstPositionMs!.Value).IsGreaterThan(0);

            double? secondPositionMs = await session.WaitUntilAsync(
                () => TryGetRangeValue(seekBarSlider),
                value => value is { } current && current > firstPositionMs.Value,
                $"redirected SeekBarSlider position advancing past {firstPositionMs.Value}ms");

            await Assert.That(secondPositionMs!.Value).IsGreaterThan(firstPositionMs.Value);
            session.AssertProcessAlive();
            await session.AssertSingleInstanceAsync();
            session.AssertNoCriticalError();
        }
        catch (Exception ex)
        {
            session.CaptureFailureArtifacts(ex.Message);
            throw;
        }
    }

    [Test]
    public async Task FileActivation_MultiFile_CreatesQueueAndAdvancesToNextTrack()
    {
        const string firstBaseName = "screenbox-e2e-track-1";
        const string secondBaseName = "screenbox-e2e-track-2";
        using var mediaGenerator = new TestMediaGenerator();
        string firstPath = mediaGenerator.CreateTempWavFile(firstBaseName, durationSeconds: 30);
        string secondPath = mediaGenerator.CreateTempWavFile(secondBaseName, durationSeconds: 5);

        await using var session = await ScreenboxAppSession.LaunchWithFilesAsync(
            nameof(FileActivation_MultiFile_CreatesQueueAndAdvancesToNextTrack),
            (string[])[firstPath, secondPath]);

        try
        {
            AutomationElement titleElement = await session.WaitForElementByIdAsync("TitleBarTitleTextBlock");
            AutomationElement seekBarSlider = await session.WaitForElementByIdAsync("SeekBarSlider");
            AutomationElement nextButton = await session.WaitForElementByIdAsync("NextButton");

            string firstTitle = await session.WaitUntilAsync(
                () => titleElement.Properties.Name.ValueOrDefault,
                name => name.Contains(firstBaseName, StringComparison.OrdinalIgnoreCase),
                $"initial media title containing '{firstBaseName}'");

            await Assert.That(firstTitle).Contains(firstBaseName, StringComparison.OrdinalIgnoreCase);

            double? firstMaxMs = await session.WaitUntilAsync(
                () => TryGetRangeMaximum(seekBarSlider),
                max => max is >= 25000,
                "SeekBarSlider maximum >= 25000ms for first track");

            await Assert.That(firstMaxMs!.Value).IsGreaterThanOrEqualTo(25000);

            bool? isNextEnabled = await session.WaitUntilAsync<bool?>(
                () => nextButton.Properties.IsEnabled.ValueOrDefault,
                enabled => enabled is true,
                "NextButton to become enabled");

            await Assert.That(isNextEnabled!.Value).IsTrue();

            // Confirm plenty of playback remains so natural OnEndReached cannot cause the track change.
            double positionBeforeNextMs = TryGetRangeValue(seekBarSlider) ?? 0;
            await Assert.That(positionBeforeNextMs).IsLessThan(15000);

            InvokeElement(nextButton);

            string secondTitle = await session.WaitUntilAsync(
                () => titleElement.Properties.Name.ValueOrDefault,
                name => name.Contains(secondBaseName, StringComparison.OrdinalIgnoreCase),
                $"next media title containing '{secondBaseName}'",
                timeout: TimeSpan.FromSeconds(10));

            await Assert.That(secondTitle).Contains(secondBaseName, StringComparison.OrdinalIgnoreCase);

            double? secondMaxMs = await session.WaitUntilAsync(
                () => TryGetRangeMaximum(seekBarSlider),
                max => max is >= 3000 and <= 8000,
                "SeekBarSlider maximum between 3000ms and 8000ms for second track");

            await Assert.That(secondMaxMs!.Value).IsGreaterThanOrEqualTo(3000);
            await Assert.That(secondMaxMs.Value).IsLessThanOrEqualTo(8000);
            session.AssertNoCriticalError();
        }
        catch (Exception ex)
        {
            session.CaptureFailureArtifacts(ex.Message);
            throw;
        }
    }

    private static async Task AssertPlaybackAutoStartedAndCanPauseResumeAsync(
        ScreenboxAppSession session,
        AutomationElement playPauseButton,
        AutomationElement seekBarSlider)
    {
        double? maximumMs = await session.WaitUntilAsync(
            () => TryGetRangeMaximum(seekBarSlider),
            max => max is >= 25000,
            "SeekBarSlider maximum >= 25000ms");

        await Assert.That(maximumMs!.Value).IsGreaterThanOrEqualTo(25000);

        // Verify playback begins and keeps advancing without invoking PlayPauseButton.
        double? firstPositionMs = await session.WaitUntilAsync(
            () => TryGetRangeValue(seekBarSlider),
            value => value is > 0,
            "SeekBarSlider position to start advancing above 0ms automatically");

        await Assert.That(firstPositionMs!.Value).IsGreaterThan(0);

        double? secondPositionMs = await session.WaitUntilAsync(
            () => TryGetRangeValue(seekBarSlider),
            value => value is { } current && current > firstPositionMs.Value,
            $"SeekBarSlider position to keep advancing past {firstPositionMs.Value}ms automatically");

        await Assert.That(secondPositionMs!.Value).IsGreaterThan(firstPositionMs.Value);

        string playingLabel = playPauseButton.Properties.Name.ValueOrDefault ?? string.Empty;
        await Assert.That(playingLabel).IsNotEmpty();

        InvokeElement(playPauseButton);

        string pausedLabel = await session.WaitUntilAsync(
            () => playPauseButton.Properties.Name.ValueOrDefault,
            name => !string.Equals(name, playingLabel, StringComparison.Ordinal),
            $"PlayPauseButton name to change from '{playingLabel}' when paused");

        await Assert.That(pausedLabel).IsNotEqualTo(playingLabel);

        // Allow any in-flight UI position tick to settle, then confirm playback stopped advancing.
        await Task.Delay(250).ConfigureAwait(false);
        double pausedPositionMs = TryGetRangeValue(seekBarSlider) ?? 0;
        await Task.Delay(600).ConfigureAwait(false);
        double pausedPositionAfterWaitMs = TryGetRangeValue(seekBarSlider) ?? 0;

        await Assert.That(Math.Abs(pausedPositionAfterWaitMs - pausedPositionMs)).IsLessThanOrEqualTo(250);

        InvokeElement(playPauseButton);

        string resumedLabel = await session.WaitUntilAsync(
            () => playPauseButton.Properties.Name.ValueOrDefault,
            name => string.Equals(name, playingLabel, StringComparison.Ordinal),
            $"PlayPauseButton name to return to '{playingLabel}' when resumed");

        await Assert.That(resumedLabel).IsEqualTo(playingLabel);

        // Confirm playback actually resumed advancing rather than remaining stalled in Opening.
        double? resumedPositionMs = await session.WaitUntilAsync(
            () => TryGetRangeValue(seekBarSlider),
            value => value is { } current && current > pausedPositionAfterWaitMs,
            $"SeekBarSlider position to advance past paused position {pausedPositionAfterWaitMs}ms after resume");

        await Assert.That(resumedPositionMs!.Value).IsGreaterThan(pausedPositionAfterWaitMs);
    }

    [Test]
    public async Task FileActivation_CloseAndImmediateReopen_LaunchesNewInstanceCleanly()
    {
        const string firstMediaBaseName = "screenbox-reopen-first";
        const string secondMediaBaseName = "screenbox-reopen-second";
        using var mediaGenerator = new TestMediaGenerator();
        string firstAviPath = mediaGenerator.CreateTempAviFile(firstMediaBaseName, durationSeconds: 15);
        string secondAviPath = mediaGenerator.CreateTempAviFile(secondMediaBaseName, durationSeconds: 10);

        await using var session = await ScreenboxAppSession.LaunchWithFileAsync(
            nameof(FileActivation_CloseAndImmediateReopen_LaunchesNewInstanceCleanly),
            firstAviPath);

        Process? secondProcess = null;
        UIA3Automation? secondAutomation = null;

        try
        {
            AutomationElement firstTitle = await session.WaitForElementByIdAsync("TitleBarTitleTextBlock");
            await session.WaitForElementByIdAsync("PlayPauseButton");
            await session.WaitUntilAsync(
                () => firstTitle.Properties.Name.ValueOrDefault,
                name => name.Contains(firstMediaBaseName, StringComparison.OrdinalIgnoreCase),
                $"media title containing '{firstMediaBaseName}'");

            int firstPid = session.Process.Id;
            IntPtr windowHandle = session.MainWindow.Properties.NativeWindowHandle.Value;
            string aumid = $"{session.PackageFamilyName}!App";

            bool closeRequested = UwpWindowFinder.RequestCloseWindow(windowHandle);
            await Assert.That(closeRequested).IsTrue();

            // Activate the second file immediately while the first instance is tearing down.
            await Task.Delay(50).ConfigureAwait(false);
            int secondPid = AppActivator.LaunchWithFile(aumid, secondAviPath);
            secondProcess = Process.GetProcessById(secondPid);
            secondAutomation = new UIA3Automation();

            TimeSpan timeout = TimeSpan.FromSeconds(15);
            var stopwatch = Stopwatch.StartNew();
            Window? secondWindow = null;

            while (stopwatch.Elapsed < timeout)
            {
                secondProcess.Refresh();
                if (secondProcess.HasExited)
                {
                    throw new InvalidOperationException($"Second Screenbox process (PID {secondPid}) exited during startup.");
                }

                IntPtr secondHandle = UwpWindowFinder.TryFindWindowForProcess(secondPid);
                if (secondHandle != IntPtr.Zero)
                {
                    try
                    {
                        secondWindow = secondAutomation.FromHandle(secondHandle).AsWindow();
                        break;
                    }
                    catch (TimeoutException)
                    {
                    }
                    catch (System.Runtime.InteropServices.COMException)
                    {
                    }
                    catch (FlaUI.Core.Exceptions.PropertyNotSupportedException)
                    {
                    }
                }

                await Task.Delay(100).ConfigureAwait(false);
            }

            await Assert.That(secondWindow).IsNotNull();

            string? secondTitle = await WaitUntilConditionAsync(
                () =>
                {
                    secondProcess.Refresh();
                    if (secondProcess.HasExited)
                    {
                        throw new InvalidOperationException($"Second Screenbox process (PID {secondPid}) exited while loading media.");
                    }

                    return secondWindow!.FindFirstDescendant(cf => cf.ByAutomationId("TitleBarTitleTextBlock"))?.Properties.Name.ValueOrDefault;
                },
                name => name is not null && name.Contains(secondMediaBaseName, StringComparison.OrdinalIgnoreCase),
                $"second window media title containing '{secondMediaBaseName}'",
                timeout);

            await Assert.That(secondTitle).IsNotNull();
            await Assert.That(secondTitle!).Contains(secondMediaBaseName, StringComparison.OrdinalIgnoreCase);

            AutomationElement? criticalError = secondWindow!.FindFirstDescendant(cf => cf.ByAutomationId("CriticalErrorInfo"));
            await Assert.That(criticalError).IsNull();

            bool firstExited = await WaitUntilConditionAsync(
                () =>
                {
                    session.Process.Refresh();
                    return session.Process.HasExited;
                },
                exited => exited,
                $"first process (PID {firstPid}) to exit",
                timeout);

            await Assert.That(firstExited).IsTrue();

            int activeCount = await WaitUntilConditionAsync(
                () => UwpWindowFinder.CountPackageProcesses(session.PackageFamilyName),
                count => count == 1,
                $"exactly 1 running Screenbox process for '{session.PackageFamilyName}'",
                timeout);

            await Assert.That(activeCount).IsEqualTo(1);
        }
        catch (Exception ex)
        {
            session.CaptureFailureArtifacts(ex.Message);
            throw;
        }
        finally
        {
            secondProcess?.Dispose();
            secondAutomation?.Dispose();
            UwpWindowFinder.TerminatePackageProcesses(session.PackageFamilyName);
        }
    }

    private static async Task<T> WaitUntilConditionAsync<T>(
        Func<T?> probe,
        Func<T, bool> predicate,
        string description,
        TimeSpan timeout)
    {
        var stopwatch = Stopwatch.StartNew();
        T? lastValue = default;

        while (stopwatch.Elapsed < timeout)
        {
            try
            {
                lastValue = probe();
                if (lastValue is not null && predicate(lastValue))
                {
                    return lastValue;
                }
            }
            catch (FlaUI.Core.Exceptions.ElementNotAvailableException)
            {
            }
            catch (System.Runtime.InteropServices.COMException)
            {
            }

            await Task.Delay(100).ConfigureAwait(false);
        }

        throw new TimeoutException($"Timed out after {timeout.TotalSeconds:F1}s waiting for {description}. Last observed value: '{lastValue}'.");
    }

    private static Task<AutomationElement> WaitForAnyElementByIdAsync(
        ScreenboxAppSession session,
        string description,
        params string[] automationIds)
    {
        return session.WaitUntilAsync(
            () =>
            {
                foreach (string automationId in automationIds)
                {
                    AutomationElement? element = session.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId(automationId));
                    if (element is not null)
                    {
                        return element;
                    }
                }

                return null;
            },
            element => element is not null,
            description);
    }

    private static void InvokeNavigationItem(AutomationElement element)
    {
        if (element.Patterns.Invoke.IsSupported)
        {
            element.Patterns.Invoke.Pattern.Invoke();
            return;
        }

        if (element.Patterns.SelectionItem.IsSupported)
        {
            element.Patterns.SelectionItem.Pattern.Select();
            return;
        }

        element.Click();
    }

    private static void InvokeElement(AutomationElement element)
    {
        if (element.Patterns.Invoke.IsSupported)
        {
            element.Patterns.Invoke.Pattern.Invoke();
            return;
        }

        element.Click();
    }

    private static double? TryGetRangeMaximum(AutomationElement element)
    {
        return element.Patterns.RangeValue.IsSupported
            ? element.Patterns.RangeValue.Pattern.Maximum.Value
            : null;
    }

    private static double? TryGetRangeValue(AutomationElement element)
    {
        return element.Patterns.RangeValue.IsSupported
            ? element.Patterns.RangeValue.Pattern.Value.Value
            : null;
    }
}
