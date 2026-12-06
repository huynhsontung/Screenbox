namespace Screenbox.Core.Services;

/// <summary>
/// Provides host platform device family identification.
/// </summary>
public interface IPlatformInfoService
{
    /// <summary>
    /// Gets the current device family identifier (for example, <c>Windows.Desktop</c> or <c>Windows.Xbox</c>).
    /// </summary>
    string DeviceFamily { get; }

    /// <summary>
    /// Gets a value indicating whether the current device is an Xbox console.
    /// </summary>
    bool IsXbox { get; }

    /// <summary>
    /// Gets a value indicating whether the current device is a Windows desktop.
    /// </summary>
    bool IsDesktop { get; }
}
