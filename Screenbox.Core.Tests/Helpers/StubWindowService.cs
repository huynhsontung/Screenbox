using System.Collections.Generic;
using System.Threading.Tasks;
using Screenbox.Core.Enums;
using Screenbox.Core.Services;
using Windows.Foundation;

namespace Screenbox.Core.Tests.Helpers;

public sealed class StubWindowService : IWindowService
{
    public WindowViewMode ViewMode { get; set; } = WindowViewMode.Default;
    public bool EnterFullScreenResult { get; set; } = true;
    public bool ExitCompactResult { get; set; } = true;
    public bool EnterCompactResult { get; set; } = true;
    public Size MaxWindowSize { get; set; } = new(1920, 1080);

    public int EnterFullScreenCount { get; private set; }
    public int ExitFullScreenCount { get; private set; }
    public int ExitCompactCount { get; private set; }
    public List<Size> EnterCompactSizes { get; } = [];
    public List<(Size DesiredSize, double Scalar)> ResizeCalls { get; } = [];
    public int HideCursorCount { get; private set; }
    public int ShowCursorCount { get; private set; }

    public bool TryEnterFullScreen()
    {
        EnterFullScreenCount++;
        if (EnterFullScreenResult)
        {
            ViewMode = WindowViewMode.FullScreen;
        }

        return EnterFullScreenResult;
    }

    public void ExitFullScreen()
    {
        ExitFullScreenCount++;
        ViewMode = WindowViewMode.Default;
    }

    public Task<bool> TryExitCompactLayoutAsync()
    {
        ExitCompactCount++;
        if (ExitCompactResult)
        {
            ViewMode = WindowViewMode.Default;
        }

        return Task.FromResult(ExitCompactResult);
    }

    public Task<bool> TryEnterCompactLayoutAsync(Size viewSize)
    {
        EnterCompactSizes.Add(viewSize);
        if (EnterCompactResult)
        {
            ViewMode = WindowViewMode.Compact;
        }

        return Task.FromResult(EnterCompactResult);
    }

    public Size GetMaxWindowSize() => MaxWindowSize;

    public double ResizeWindow(Size desiredSize, double scalar = 1)
    {
        ResizeCalls.Add((desiredSize, scalar));
        return scalar;
    }

    public void HideCursor() => HideCursorCount++;

    public void ShowCursor() => ShowCursorCount++;
}
