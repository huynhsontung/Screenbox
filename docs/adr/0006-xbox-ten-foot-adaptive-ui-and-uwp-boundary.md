# ADR-0006: Xbox Ten-Foot Adaptive UI and UWP Platform Boundary

- **Status**: Accepted
- **Date**: 2026-12-21
- **Related**: [ADR-0005](0005-viewmodel-purity-injectable-io-and-split-metadata-services.md), [`docs/xbox-ux-audit-and-proposal.md`](../xbox-ux-audit-and-proposal.md)

## Context

Xbox consoles run UWP at 200% scaling (`960×540 epx`), enforce a ~1 GB UWP foreground RAM cap, lack WinUI 3 / Windows App SDK and WebView2 support, and use Limited RGB TV output with overscan. Screenbox previously leaked `#000000`/`#FFFFFF`, stacked `AcrylicBrush`, `0` top/bottom `UseCoreWindow` margins, inconsistent `IsXbox` checks (`Windows.XBoxSRA`/`Windows.XBoxERA`), and desktop-only UI (`Lively` WebView2, `OpenWith`, `OpenFileLocation`, `FrameCaptureLocation`, window resize) while hiding D3D11 `VideoUpscaleOption`. Meanwhile, `Screenbox.Core` ViewModels must remain WinRT-UI-agnostic ([ADR-0005](0005-viewmodel-purity-injectable-io-and-split-metadata-services.md)).

## Decision

1. **Retain UWP + WinUI 2.8.7 at 200% scaling (`960×540 epx`)**: Do not migrate to WinUI 3 or WebView2, and do not disable layout scaling (`TrySetDisableLayoutScaling`). Enforce TV-safe margins (`TenFootLayoutMetrics`, `TenFootTokens.xaml`), clamped charcoal/off-white colors (no opaque `#000000`/`#FFFFFF` in Ten-Foot theme dictionaries), and solid/gradient scrim surfaces instead of Mica or stacked `AcrylicBrush`.
2. **Adaptive single XAML + runtime toggle**: Drive Ten-Foot UI via persisted `GeneralSettingsContext.UseTenFootUi` (defaulting to `IPlatformInfoService.IsXbox` and broadcasting `TenFootModeChangedMessage`) and `VisualStateManager` states (`TopTenFoot`, `TopTenFootXbox`, `TenFootMini`) so Desktop HTPCs and Xbox share 100% of XAML pages and ViewModels.
3. **ADR-0005-compliant platform abstractions**: Isolate Xbox/WinRT boundaries behind `IPlatformInfoService` (`SystemPlatformInfoService` / `SystemInformation.IsXboxDeviceFamily`), `IDisplayRequestService` (`DisplayRequestService` + `DisplayRequestTracker`), and `IPlayerFocusService` (`DefaultPlayerFocusService` in Core, `PlayerFocusService` in `Screenbox`).
4. **Xbox capability gating**: Gate off `Lively` WebView2, `OpenWithCommand`, `PropertyViewModel.CanNavigateToFile` (`OpenFileLocation`), `FrameCaptureLocation`, and window-resize shortcuts on Xbox; unlock `VideoUpscaleOption` (`Linear`/`Point`/`Super`).

## Alternatives Considered

- **WinUI 3 / Windows App SDK or WebView2**: Rejected because WinUI 3 does not deploy to Xbox and WebView2 is unsupported and threatens the 1 GB foreground RAM cap.
- **Separate `DeviceFamily-Xbox` XAML views**: Rejected to avoid duplicating ~22 pages and blocking Desktop HTPC/gamepad toggle testing.
- **`ApplicationViewScaling.TrySetDisableLayoutScaling(true)`**: Rejected because switching to `1920×1080 epx` shrinks all WinUI 2 controls to half size.

## Consequences

- **Positive**: 100% shared ViewModels, Desktop runtime testability of Ten-Foot mode, TV-safe visuals, and clean headless testing in `Screenbox.Core.Tests`.
- **Tradeoffs / Guardrails**: Never introduce `InternalsVisibleTo` test seams or direct WinRT `FocusManager`/`DisplayRequest` calls inside `Screenbox.Core`; never add opaque `#000000`/`#FFFFFF` or live `AcrylicBrush` to Ten-Foot resources.
