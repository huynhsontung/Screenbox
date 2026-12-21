# ADR-0007: Strict Zero-System-Picker Invariant and In-App Picker Messenger

- **Status**: Accepted
- **Date**: 2026-12-21
- **Related**: [ADR-0005](0005-viewmodel-purity-injectable-io-and-split-metadata-services.md), [ADR-0006](0006-xbox-ten-foot-adaptive-ui-and-uwp-boundary.md), [`docs/xbox-ux-audit-and-proposal.md`](../xbox-ux-audit-and-proposal.md)

## Context

Microsoft Store Policy 10.13.4 restricts `FolderPicker` and `broadFileSystemAccess` on Xbox, while `FileOpenPicker`, `FileSavePicker`, `Launcher`, and `ms-settings:*` URI launches eject gamepad users out of 10-foot UI into desktop-style system sheets. Screenbox previously invoked `IFilesService` system pickers across 9 active ViewModel flows (plus 2 desktop-gated settings/Lively paths) and `ms-settings:connecteddevices`, while `Screenbox.Core` cannot reference WinUI `ContentDialog` types ([ADR-0005](0005-viewmodel-purity-injectable-io-and-split-metadata-services.md)).

## Decision

1. **Strict zero-system-picker invariant on Xbox**: When `IPlatformInfoService.IsXbox` is `true`, **zero** calls to `FileOpenPicker`, `FolderPicker`, `FileSavePicker`, `Launcher.LaunchFolder*`, `Launcher.LaunchFileAsync` (`DisplayApplicationPicker`), or `ms-settings:*` (`connecteddevices`, `search`, `privacy-*`) may execute. `IInAppPickerService` (`InAppPickerService`) routes all picker operations in-app whenever `IsXbox || UseTenFootUi`, delegating to `IFilesService` only in Desktop mode.
2. **Async `IMessenger` dialog boundary**: `InAppPickerService` sends `AsyncRequestMessage<InAppPickerResult?>` (`InAppPickerRequestMessage` and `InAppSavePlaylistRequestMessage`) over `IMessenger`. `MainPage` receives these messages on its UI `DispatcherQueue`, serializes modal presentation via `_pickerDialogGate` and `HasOpenContentDialog()`, and opens `InAppMediaPickerDialog` or `InAppSavePlaylistDialog` with `FocusRetentionHelper` attached.
3. **Engine-neutral remote subtitle URI path**: Extend `IMediaPlayer.AddSubtitle(Uri, bool)` and `ISubtitleTrackList.AddExternalSubtitle(Uri, string?, bool)` so subtitles picked from network shares apply without downloading to local storage.

## Alternatives Considered

- **Keeping `FileOpenPicker` as an Xbox fallback**: Rejected because it violates strict 10-foot continuity and triggers disruptive OS shell transitions.
- **Injecting a WinUI dialog service into `Screenbox.Core`**: Rejected because referencing `ContentDialog` breaks `Screenbox.Core` headless testing ([ADR-0005](0005-viewmodel-purity-injectable-io-and-split-metadata-services.md)).

## Consequences

- **Positive**: Uniform 10-foot USB/Network/Library picking and playlist export without leaving the app, while preserving full headless unit testability of all 7 calling ViewModels and `InAppMediaPickerViewModel`/`InAppSavePlaylistViewModel`.
- **Tradeoffs / Guardrails**: New Core ViewModel features that open, save, or browse files/folders must inject `IInAppPickerService` rather than calling `IFilesService.Pick*` directly.
