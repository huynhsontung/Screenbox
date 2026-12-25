using FlaUI.Core.AutomationElements;
using Screenbox.E2E.Tests.Infrastructure;

namespace Screenbox.E2E.Tests;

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

            AutomationElement settingsMarker = await session.WaitUntilAsync(
                () => session.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId("UseMultipleInstancesToggleSwitch"))
                    ?? session.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId("AdvancedModeToggleSwitch")),
                element => element is not null,
                "SettingsPage toggle switch");

            await Assert.That(settingsMarker).IsNotNull();
            session.AssertNoCriticalError();

            AutomationElement playQueueNavItem = await session.WaitForElementByIdAsync("PlayQueueNavItem");
            InvokeNavigationItem(playQueueNavItem);
            session.AssertNoCriticalError();

            AutomationElement playlistsNavItem = await session.WaitForElementByIdAsync("PlaylistsNavItem");
            InvokeNavigationItem(playlistsNavItem);
            session.AssertNoCriticalError();

            AutomationElement homeNavItem = await session.WaitForElementByIdAsync("HomeNavItem");
            InvokeNavigationItem(homeNavItem);
            session.AssertNoCriticalError();
        }
        catch (Exception ex)
        {
            session.CaptureFailureArtifacts(ex.Message);
            throw;
        }
    }

    [Test]
    public async Task FileActivation_OpensPlayerAndPlaysAudioFile()
    {
        const string mediaBaseName = "screenbox-e2e-test";
        using var mediaGenerator = new TestMediaGenerator();
        string wavPath = mediaGenerator.CreateTempWavFile(mediaBaseName, durationSeconds: 5);

        await using var session = await ScreenboxAppSession.LaunchWithFileAsync(
            nameof(FileActivation_OpensPlayerAndPlaysAudioFile),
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

            double? maximumMs = await session.WaitUntilAsync(
                () => TryGetRangeMaximum(seekBarSlider),
                max => max is >= 3000,
                "SeekBarSlider maximum >= 3000ms");

            await Assert.That(maximumMs!.Value).IsGreaterThanOrEqualTo(3000);

            double? positionMs = await session.WaitUntilAsync(
                () => TryGetRangeValue(seekBarSlider),
                value => value is > 0,
                "SeekBarSlider position advancing above 0ms");

            await Assert.That(positionMs!.Value).IsGreaterThan(0);

            string initialPlayPauseLabel = playPauseButton.Properties.Name.ValueOrDefault ?? string.Empty;
            InvokeElement(playPauseButton);

            string toggledPlayPauseLabel = await session.WaitUntilAsync(
                () => playPauseButton.Properties.Name.ValueOrDefault,
                name => !string.Equals(name, initialPlayPauseLabel, StringComparison.Ordinal),
                $"PlayPauseButton name to change from '{initialPlayPauseLabel}'");

            await Assert.That(toggledPlayPauseLabel).IsNotEqualTo(initialPlayPauseLabel);

            InvokeElement(playPauseButton);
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
    public async Task FileActivation_OpensPlayerAndPlaysVideoFile()
    {
        const string mediaBaseName = "screenbox-e2e-video";
        using var mediaGenerator = new TestMediaGenerator();
        string aviPath = mediaGenerator.CreateTempAviFile(mediaBaseName, durationSeconds: 5);

        await using var session = await ScreenboxAppSession.LaunchWithFileAsync(
            nameof(FileActivation_OpensPlayerAndPlaysVideoFile),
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

            double? maximumMs = await session.WaitUntilAsync(
                () => TryGetRangeMaximum(seekBarSlider),
                max => max is >= 3000,
                "SeekBarSlider maximum >= 3000ms");

            await Assert.That(maximumMs!.Value).IsGreaterThanOrEqualTo(3000);

            double? positionMs = await session.WaitUntilAsync(
                () => TryGetRangeValue(seekBarSlider),
                value => value is > 0,
                "SeekBarSlider position advancing above 0ms");

            await Assert.That(positionMs!.Value).IsGreaterThan(0);

            string initialPlayPauseLabel = playPauseButton.Properties.Name.ValueOrDefault ?? string.Empty;
            InvokeElement(playPauseButton);

            string toggledPlayPauseLabel = await session.WaitUntilAsync(
                () => playPauseButton.Properties.Name.ValueOrDefault,
                name => !string.Equals(name, initialPlayPauseLabel, StringComparison.Ordinal),
                $"PlayPauseButton name to change from '{initialPlayPauseLabel}'");

            await Assert.That(toggledPlayPauseLabel).IsNotEqualTo(initialPlayPauseLabel);

            InvokeElement(playPauseButton);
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
        string firstPath = mediaGenerator.CreateTempWavFile(firstBaseName, durationSeconds: 8);
        string secondPath = mediaGenerator.CreateTempWavFile(secondBaseName, durationSeconds: 5);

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
                max => max is >= 5000,
                "SeekBarSlider maximum >= 5000ms for first track");

            await Assert.That(firstMaxMs!.Value).IsGreaterThanOrEqualTo(5000);

            session.ActivateWithFile(secondPath);
            session.AssertProcessAlive();

            string secondTitle = await session.WaitUntilAsync(
                () => titleElement.Properties.Name.ValueOrDefault,
                name => name.Contains(secondBaseName, StringComparison.OrdinalIgnoreCase),
                $"redirected media title containing '{secondBaseName}'");

            await Assert.That(secondTitle).Contains(secondBaseName, StringComparison.OrdinalIgnoreCase);

            double? secondMaxMs = await session.WaitUntilAsync(
                () => TryGetRangeMaximum(seekBarSlider),
                max => max is >= 3000,
                "SeekBarSlider maximum >= 3000ms for redirected track");

            await Assert.That(secondMaxMs!.Value).IsGreaterThanOrEqualTo(3000);

            double? positionMs = await session.WaitUntilAsync(
                () => TryGetRangeValue(seekBarSlider),
                value => value is > 0,
                "SeekBarSlider position advancing above 0ms for redirected track");

            await Assert.That(positionMs!.Value).IsGreaterThan(0);
            session.AssertProcessAlive();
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
        string firstPath = mediaGenerator.CreateTempWavFile(firstBaseName, durationSeconds: 8);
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

            bool? isNextEnabled = await session.WaitUntilAsync<bool?>(
                () => nextButton.Properties.IsEnabled.ValueOrDefault,
                enabled => enabled is true,
                "NextButton to become enabled");

            await Assert.That(isNextEnabled!.Value).IsTrue();

            InvokeElement(nextButton);

            string secondTitle = await session.WaitUntilAsync(
                () => titleElement.Properties.Name.ValueOrDefault,
                name => name.Contains(secondBaseName, StringComparison.OrdinalIgnoreCase),
                $"next media title containing '{secondBaseName}'");

            await Assert.That(secondTitle).Contains(secondBaseName, StringComparison.OrdinalIgnoreCase);

            double? secondMaxMs = await session.WaitUntilAsync(
                () => TryGetRangeMaximum(seekBarSlider),
                max => max is >= 3000,
                "SeekBarSlider maximum >= 3000ms for second track");

            await Assert.That(secondMaxMs!.Value).IsGreaterThanOrEqualTo(3000);
            session.AssertNoCriticalError();
        }
        catch (Exception ex)
        {
            session.CaptureFailureArtifacts(ex.Message);
            throw;
        }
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
