using Screenbox.Core.Helpers;

namespace Screenbox.Core.Services;

/// <summary>
/// Default <see cref="IPlatformInfoService"/> implementation backed by <see cref="SystemInformation"/>.
/// </summary>
public sealed class SystemPlatformInfoService : IPlatformInfoService
{
    /// <inheritdoc />
    public string DeviceFamily => SystemInformation.DeviceFamily;

    /// <inheritdoc />
    public bool IsXbox => SystemInformation.IsXbox;

    /// <inheritdoc />
    public bool IsDesktop => SystemInformation.IsDesktop;
}
