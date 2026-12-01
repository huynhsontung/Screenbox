using System.Threading.Tasks;
using Screenbox.Core.Helpers;
using Windows.System.Profile;

namespace Screenbox.Core.Tests.Helpers;

public sealed class SystemInformationTests
{
    [Test]
    public async Task DeviceFamily_MatchesAnalyticsInfoAndIsNonEmpty()
    {
        await Assert.That(SystemInformation.DeviceFamily).IsNotNull();
        await Assert.That(SystemInformation.DeviceFamily).IsNotEmpty();
        await Assert.That(SystemInformation.DeviceFamily).IsEqualTo(AnalyticsInfo.VersionInfo.DeviceFamily);
    }

    [Test]
    public async Task IsXboxAndIsDesktop_AreMutuallyConsistent()
    {
        await Assert.That(SystemInformation.IsXbox && SystemInformation.IsDesktop).IsFalse();

        if (SystemInformation.DeviceFamily == "Windows.Desktop")
        {
            await Assert.That(SystemInformation.IsDesktop).IsTrue();
            await Assert.That(SystemInformation.IsXbox).IsFalse();
        }
        else if (SystemInformation.DeviceFamily == "Windows.Xbox")
        {
            await Assert.That(SystemInformation.IsXbox).IsTrue();
            await Assert.That(SystemInformation.IsDesktop).IsFalse();
        }
    }

    [Test]
    [Arguments("Windows.Xbox", true)]
    [Arguments("Windows.XBoxSRA", true)]
    [Arguments("Windows.XBoxERA", true)]
    [Arguments("windows.xbox", true)]
    [Arguments("WINDOWS.XBOXSRA", true)]
    [Arguments("windows.xboxera", true)]
    [Arguments("Windows.Desktop", false)]
    [Arguments("Windows.Mobile", false)]
    [Arguments("Windows.Team", false)]
    [Arguments("", false)]
    [Arguments(null, false)]
    public async Task IsXboxDeviceFamily_EvaluatesAllDeviceFamiliesCaseInsensitively(string? deviceFamily, bool expected)
    {
        await Assert.That(SystemInformation.IsXboxDeviceFamily(deviceFamily)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("Windows.Desktop", true)]
    [Arguments("windows.desktop", true)]
    [Arguments("Windows.Xbox", false)]
    [Arguments("Windows.XBoxSRA", false)]
    [Arguments("", false)]
    [Arguments(null, false)]
    public async Task IsDesktopDeviceFamily_EvaluatesCaseInsensitively(string? deviceFamily, bool expected)
    {
        await Assert.That(SystemInformation.IsDesktopDeviceFamily(deviceFamily)).IsEqualTo(expected);
    }
}
