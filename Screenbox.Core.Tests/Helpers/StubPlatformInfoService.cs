using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubPlatformInfoService : IPlatformInfoService
{
    public StubPlatformInfoService(bool isXbox = false)
    {
        IsXbox = isXbox;
        IsDesktop = !isXbox;
        DeviceFamily = isXbox ? "Windows.Xbox" : "Windows.Desktop";
    }

    public string DeviceFamily { get; set; }

    public bool IsXbox { get; set; }

    public bool IsDesktop { get; set; }
}
