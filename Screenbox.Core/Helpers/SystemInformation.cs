using System;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Windows.Foundation.Metadata;
using Windows.System.Profile;

namespace Screenbox.Core.Helpers;

public static class SystemInformation
{
    private static readonly Lazy<string> _deviceFamily = new(GetDeviceFamily);

    public static string DeviceFamily => _deviceFamily.Value;

    [SupportedOSPlatformGuard("windows10.0.19041.0")]
    public static bool IsKnownFolderRequestAccessSupported =>
        ApiInformation.IsApiContractPresent("Windows.Foundation.UniversalApiContract", 10);

    [SupportedOSPlatformGuard("windows10.0.20348.0")]
    public static bool IsKnownFolderAllowedPerAppFolderSupported =>
        ApiInformation.IsApiContractPresent("Windows.Foundation.UniversalApiContract", 11);

    [SupportedOSPlatformGuard("windows10.0.20348.0")]
    public static bool IsStorageLibraryLastChangeIdSupported =>
        ApiInformation.IsMethodPresent("Windows.Storage.StorageLibraryChangeReader", "GetLastChangeId");

    public static bool IsDesktop => IsDesktopDeviceFamily(DeviceFamily);

    public static bool IsXbox => IsXboxDeviceFamily(DeviceFamily);

    /// <summary>
    /// Determines whether the given device family string represents a Windows Desktop device.
    /// </summary>
    public static bool IsDesktopDeviceFamily(string? deviceFamily) =>
        string.Equals(deviceFamily, "Windows.Desktop", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Determines whether the given device family string represents an Xbox console device.
    /// </summary>
    public static bool IsXboxDeviceFamily(string? deviceFamily) =>
        string.Equals(deviceFamily, "Windows.Xbox", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(deviceFamily, "Windows.XBoxSRA", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(deviceFamily, "Windows.XBoxERA", StringComparison.OrdinalIgnoreCase);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string GetDeviceFamily() => AnalyticsInfo.VersionInfo.DeviceFamily;
}
