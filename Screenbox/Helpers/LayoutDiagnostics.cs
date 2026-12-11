using System;
using System.Globalization;
using Sentry;
using Windows.Graphics.Display;

namespace Screenbox.Helpers;

/// <summary>
/// Passively caches lightweight window, DPI, and navigation state so fatal XAML
/// crash handlers can enrich telemetry without touching live UI objects.
/// </summary>
internal static class LayoutDiagnostics
{
    private static readonly object _syncRoot = new();
    private static Snapshot _current = new();

    public static void UpdateDisplayInfo(DisplayInformation displayInfo)
    {
        double dpiScale = Math.Round(displayInfo.RawPixelsPerViewPixel, 3);
        string resolutionScale = displayInfo.ResolutionScale.ToString();
        lock (_syncRoot)
        {
            _current = _current with
            {
                DpiScale = dpiScale,
                ResolutionScale = resolutionScale
            };
        }
    }

    public static void UpdateWindowSize(double width, double height)
    {
        double roundedWidth = Math.Round(width, 2);
        double roundedHeight = Math.Round(height, 2);
        lock (_syncRoot)
        {
            _current = _current with
            {
                WindowWidth = roundedWidth,
                WindowHeight = roundedHeight
            };
        }
    }

    public static void UpdatePlayerVisible(bool playerVisible)
    {
        lock (_syncRoot)
        {
            _current = _current with
            {
                PlayerVisible = playerVisible
            };
        }
    }

    public static void UpdateNavDisplayMode(string displayMode)
    {
        lock (_syncRoot)
        {
            _current = _current with
            {
                NavDisplayMode = displayMode
            };
        }
    }

    public static void UpdateCurrentPage(string pageName)
    {
        lock (_syncRoot)
        {
            _current = _current with
            {
                CurrentPage = pageName
            };
        }
    }

    public static void ApplyToScope(Scope scope)
    {
        Snapshot snapshot;
        lock (_syncRoot)
        {
            snapshot = _current;
        }

        if (snapshot.DpiScale > 0)
        {
            scope.SetTag("dpi_scale", snapshot.DpiScale.ToString("0.##", CultureInfo.InvariantCulture));
            scope.SetExtra("layout.dpi_scale", snapshot.DpiScale);
            scope.SetExtra("layout.resolution_scale", snapshot.ResolutionScale);
        }

        if (snapshot.WindowWidth > 0 || snapshot.WindowHeight > 0)
        {
            scope.SetExtra("layout.window_width", snapshot.WindowWidth);
            scope.SetExtra("layout.window_height", snapshot.WindowHeight);
        }

        scope.SetExtra("layout.player_visible", snapshot.PlayerVisible);

        if (!string.IsNullOrEmpty(snapshot.NavDisplayMode))
        {
            scope.SetExtra("layout.nav_display_mode", snapshot.NavDisplayMode);
        }

        if (!string.IsNullOrEmpty(snapshot.CurrentPage))
        {
            scope.SetExtra("layout.current_page", snapshot.CurrentPage);
        }
    }

    private sealed record Snapshot(
        double DpiScale = 0,
        string ResolutionScale = "",
        double WindowWidth = 0,
        double WindowHeight = 0,
        bool PlayerVisible = false,
        string NavDisplayMode = "",
        string CurrentPage = "");
}
