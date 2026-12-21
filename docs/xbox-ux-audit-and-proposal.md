# Screenbox Xbox & Console/TV UI/UX Audit, Research Proposal & Decision Record

**Scope**: Repository audit, online Xbox UX research, UWP/WinUI architecture evaluation, disruptive system UI replacements, 10-foot content surfacing, and Big UI Decisions (`BD-1`–`BD-6`) for Screenbox (`xbox_ui_ux_improvements`).  
**Related ADRs**: [`ADR-0001`](adr/0001-sqlite-persistence-and-cache-boundaries.md), [`ADR-0002`](adr/0002-engine-agnostic-media-source-and-playback-boundary.md), [`ADR-0005`](adr/0005-viewmodel-purity-injectable-io-and-split-metadata-services.md), [`ADR-0006`](adr/0006-xbox-ten-foot-adaptive-ui-and-uwp-boundary.md), [`ADR-0007`](adr/0007-strict-zero-system-picker-and-in-app-picker-messenger.md), [`ADR-0008`](adr/0008-network-source-persistence-and-credential-vault.md).  
**Manual QA Companion**: [`docs/xbox-gamepad-testing-checklist.md`](xbox-gamepad-testing-checklist.md).

---

## 1. Executive Summary & Stack / Framework Upgrade Assessment (R1, R3)

Screenbox targets **Modern .NET 11 UWP (`net11.0-windows10.0.26100.0`, `SupportedOSPlatformVersion=10.0.18362.0`, `UseUwp=true`, `PublishAot=true`, `DisableRuntimeMarshalling=true`, `CsWinRTAotWarningLevel=3`)** with **WinUI `2.8.7` (`Microsoft.UI.Xaml`)**, **`Microsoft.Windows.CsWinRT` `2.3.1`**, **`CommunityToolkit.Uwp.*` `8.3.261208`**, **`CommunityToolkit.Mvvm` `8.4.2`**, **`LibVLCSharp.UWP` `3.10.2` / `LibVLC.UWP` `3.0.24-2612090744`**, **`Vortice.Direct3D11` `3.8.3`** (custom D3D11 `SwapChainPanel` in `Screenbox.VideoView`), **`Microsoft.Data.Sqlite` `11.0.1`**, **`ReswPlus` `0.6.1`**, **`Sentry.Extensions.Logging` `7.1.0`**, and **`TUnit` `1.91.2`** (`Directory.Build.props`, `Directory.Packages.props`, `Screenbox.slnx`).

### Framework & Architectural Upgrade Assessment (R3)

| Option | Xbox Support Status | Assessment for Screenbox |
|---|---|---|
| **Stay on Modern .NET UWP + WinUI `2.8.7` + `LibVLCSharp.UWP`** | **Officially Supported** (Retail & Dev Mode Xbox Store app model) | **Recommended & Implemented (`ADR-0006`).** Native `XYFocus`, `FocusVisualKind.Reveal`, `ElementSoundPlayer`, `KnownFolders.RemovableDevices` / `MediaServerDevices`, `DisplayRequest`, SMTC, and D3D11 `SwapChainPanel` upscaling work natively with NativeAOT. |
| **WinUI 3 / Windows App SDK** | **Unsupported on Xbox** | **Not Viable.** Windows App SDK targets desktop Windows client/server only and cannot deploy or activate on Xbox consoles. |
| **WebView2 (inside WinUI 2 UWP)** | **Unsupported / Restricted on Xbox** | **Avoid.** Multi-process Chromium memory overhead risks Xbox's ~1 GB UWP foreground RAM cap, suffers 200%-scale pointer bugs, and lacks official Xbox support. |
| **Uno Platform / MAUI / React Native** | Wraps UWP host on Xbox | **No Xbox Advantage.** Retains UWP container constraints while adding abstraction layers and losing WinUI 2's built-in Xbox focus/sound behaviors. |
| **Microsoft GDK (Win32 Game Stack)** | Managed Game Partner stack | **Wrong Fit.** Built for DirectX games rather than Windows Store media apps; forfeits XAML controls and requires a full UI/playback rewrite. |

**Key Finding**: Major Xbox UX gains come from **10-foot shell/visual architecture, strict zero-system-picker USB/network surfacing, and UWP lifecycle/gamepad hardening inside UWP + WinUI `2.8.7`**, rather than migrating frameworks.

---

## 2. Codebase Audit: Spacing, Layout, Colors, Textures, Gamepad Navigation & Feature Discovery (R1)

### 2.1 Baseline Gaps Identified vs. Implemented Solutions

| Area | Baseline Desktop-Centric Gap | Implemented Production Solution (`HEAD`) | Primary Files & Symbols |
|---|---|---|---|
| **Xbox Variant Detection** | `SystemInformation.IsXbox` checked only `"Windows.Xbox"`, diverging from `DeviceInfoHelper.IsXbox` on `"Windows.XBoxSRA"` and `"Windows.XBoxERA"`. | Unified `SystemInformation.IsXboxDeviceFamily(string?)` / `IsDesktopDeviceFamily(string?)`, wrapped in `ADR-0005`-pure `IPlatformInfoService` / `SystemPlatformInfoService`; `DeviceInfoHelper` delegates directly to `SystemInformation`. | `Screenbox.Core/Helpers/SystemInformation.cs`, `Screenbox.Core/Services/IPlatformInfoService.cs`, `SystemPlatformInfoService.cs`, `Screenbox/Helpers/DeviceInfoHelper.cs` |
| **Shell Thresholds & `GamepadView`** | Xbox's default 200% scale (`960×540 epx` at 1080p) fell below `ExpandedModeThresholdWidth="1058"`, forcing `Compact` mode; `MainPageViewModel` gated `GamepadView` on `Expanded`. | `MainPage` switches `NavigationViewEx` to `PaneDisplayMode="Top"` (`TopTenFoot` / `TopTenFootXbox` visual states) driven by `GeneralSettingsContext.UseTenFootUi` (`TenFootModeChangedMessage`); `MainPageViewModel.HandleGamepadKey` toggles player visibility via `GamepadView` across all `NavigationViewDisplayMode`s. | `Screenbox/Pages/MainPage.xaml(.cs)`, `Screenbox.UI/Controls/NavigationViewEx/NavigationViewEx.cs`, `Screenbox.Core/ViewModels/MainPageViewModel.cs`, `Screenbox.Core/Contexts/Settings/GeneralSettingsContext.cs` |
| **TV-Safe Margins & Overscan** | `App.xaml.cs` called `SetDesiredBoundsMode(ApplicationViewBoundsMode.UseCoreWindow)` (removing OS overscan bezel), yet `ContentPagePadding` had `0` top/bottom padding and `MiniPlayer` crowded `960 epx`. | `TenFootTokens.xaml` and `TenFootLayoutMetrics` provide TV-safe outer margins (`48,28,48,28`, `40,24,40,24`, `32,24,32,24`), `142`/`148` footer/scrollbar clearance (`App.xaml`), `TenFootMini` visual state in `PlayerControls`, and `TenFootNormalMargin` (`48,0,48,10`) on `MiniPlayer`. | `Screenbox/App.xaml(.cs)`, `Screenbox/Styles/TenFootTokens.xaml`, `Screenbox.Core/Helpers/TenFootLayoutMetrics.cs`, `Screenbox.Core/ViewModels/CommonViewModel.cs`, `Screenbox/Controls/PlayerControls.xaml` |
| **TV-Safe Colors, Surfaces & Card Gutters** | Opaque `#000000`/`#FFFFFF` risk HDMI Limited RGB (16–235) crush/bloom; `BackdropMaterial` (Mica) is unsupported on Xbox and stacked `AcrylicBrush` stresses Xbox's 1 GB RAM cap; `168×160` cards risked clipping Reveal Focus borders. | Clamped TV-safe charcoal/off-white palette (`#141416`, `#1A1A1D`, `#242428`, `#2E2E34`, `#38383E`, `#EBEBEB`, `#B3B3B3`, `#94949E` + `Light`/`HighContrast` dictionaries), gradient scrims (`TvTopScrimBrush`, `TvBottomScrimBrush`, `TvCardBottomScrimBrush`), `AlwaysUseFallback = true` & `BackdropMaterial` disabled in Ten-Foot mode, `200×192` / `272×156` cards, `8,8,8,8` (`16 epx`) gutters, and `3 epx` focus thickness. | `Screenbox/Styles/TenFootTokens.xaml`, `Screenbox/Styles/ItemContainer.xaml`, `Screenbox/Controls/CommonGridViewItem.xaml(.cs)`, `Screenbox/Pages/MainPage.xaml.cs`, `Screenbox/Pages/PlayerPage.xaml.cs`, `Screenbox/Controls/NotificationView.xaml.cs` |
| **Gamepad Routing & Focus Traps** | `GamepadXYNavigationBehavior` was absent from `NetworkPage`, `SearchResultPage`, and subpages; `MediaListViewItemStyle` used `IsFocusEngagementEnabled="True"`; `PlayerPage.OnKeyDown` omitted `e.Handled = true`; dialogs/flyouts/`InputPane` dropped focus. | `GamepadXYNavigationBehavior` attached to **22 `.xaml` pages** (`SettingsPage` uses `SettingsExpanderXYNavigationBehavior`), linking `Top` nav items including `AutoSuggestBox`'s inner `TextBox`; `TenFootMediaListViewItemStyle` sets `IsFocusEngagementEnabled="False"`; `PlayerPage.OnKeyDown` sets `e.Handled = true` on `GamepadB`/`Y`/`Menu`; `FocusRetentionHelper` + `IPlayerFocusService` / `PlayerFocusService` preserve and restore focus across dialogs, flyouts, and `InputPane`. | `Screenbox/Behaviors/GamepadXYNavigationBehavior.cs`, `Screenbox/Pages/PlayerPage.xaml(.cs)`, `Screenbox/Helpers/FocusRetentionHelper.cs`, `Screenbox.Core/Services/IPlayerFocusService.cs`, `Screenbox/Services/PlayerFocusService.cs` |
| **OSD Scrubbing & Feature Discovery** | `SeekBar` required Focus Engagement (`A` -> scrub -> `B`); speed/aspect/tracks/cast/chapters were buried in nested `MenuFlyout`s and text-input flyouts; no on-screen gamepad button legends existed. | `SeekBar` sets `IsFocusEngagementEnabled="False"` for direct D-pad scrubbing (`SeekBarViewModel.Scrub`, `CustomSlider` + `XboxHelper`); `PlayerQuickOptionsDrawer` (`PlayerQuickOptionsViewModel`, `AspectRatioHelper`, `DoubleHelper.AreClose`) replaces nested flyouts on Ten-Foot; `GamepadHintsBar` (`GamepadHintsViewModel`, `GamepadHintsEvaluator`, `GamepadInputHysteresis`) surfaces contextual `[A]`/`[X]`/`[Y]`/`[Menu]`/`[B]` legends on browse pages and auto-hiding Player OSD. | `Screenbox/Controls/SeekBar.xaml(.cs)`, `Screenbox/Controls/CustomSlider.cs`, `Screenbox.UI/Input/XboxHelper.cs`, `Screenbox/Controls/PlayerQuickOptionsDrawer.xaml(.cs)`, `Screenbox.Core/ViewModels/PlayerQuickOptionsViewModel.cs`, `Screenbox/Controls/GamepadHintsBar.xaml(.cs)`, `Screenbox.Core/ViewModels/GamepadHintsViewModel.cs` |
| **Screen Dimming (`DisplayRequest`)** | Passive video watching dimmed/idled the Xbox screen due to missing `DisplayRequest` tracking. | `IDisplayRequestService` / `DisplayRequestService` + `DisplayRequestTracker` wired into `PlayerElementViewModel` and `App.OnSuspending()` (`SuspendingMessage`), acquiring only during active video playback and releasing on pause/end/fail/audio/suspend. | `Screenbox.Core/Services/IDisplayRequestService.cs`, `Screenbox/Services/DisplayRequestService.cs`, `Screenbox.Core/Helpers/DisplayRequestTracker.cs`, `Screenbox.Core/ViewModels/PlayerElementViewModel.cs`, `Screenbox/App.xaml.cs` |

---

## 3. Xbox Platform Capabilities vs. Limitations Matrix (R1, R2)

| Capability / Constraint | Xbox Platform Reality | Screenbox Handling (`HEAD`) |
|---|---|---|
| **AppContainer Capabilities (`Screenbox/Package.appxmanifest`)** | Declares `internetClient`, `backgroundMediaPlayback`, `videosLibrary`, `musicLibrary`, `privateNetworkClientServer`, `picturesLibrary`, `removableStorage`, and broad `FileTypeAssociation`s; `broadFileSystemAccess` is unsupported on Xbox. | Works within declared capabilities; never relies on `broadFileSystemAccess`. |
| **Store Policy 10.13.4 & OS Pickers** | Prohibits general OS/physical-media filesystem browsing (`FolderPicker` fails/rejected) and penalizes disruptive `FileOpenPicker` shell switches. | **Strict zero-system-picker invariant (`ADR-0007`)**: all picker flows route through `IInAppPickerService` -> `InAppMediaPickerDialog` / `InAppSavePlaylistDialog` when `IsXbox || UseTenFootUi`. |
| **USB Storage (`KnownFolders.RemovableDevices`)** | Works on Xbox with `removableStorage` + `FileTypeAssociation`, but standard UWP NTFS drives without `ALL APPLICATION PACKAGES` read permissions (or un-permissioned exFAT/FAT32 layouts) can appear empty or deny access. | `IRemovableStorageService` / `RemovableStorageService` enumerates drives safely with `DeviceWatcher` updates, and `HomePage` / `InAppMediaPickerDialog` display `ShowUsbPermissionGuidance` explaining the NTFS `ALL APPLICATION PACKAGES` requirement. |
| **Network Media (`DLNA`, `UPnP`, `mDNS`, `SMB`, `WebDAV`)** | Windows `KnownFolders.MediaServerDevices` surfaces paired DLNA servers only; LibVLC 3.x `libdsm` struggles with SMBv1-disabled/SMBv3 NAS shares and NetBIOS broadcasts often miss hosts on Xbox. | `NetworkSourceService` + `VlcNetworkBrowserBackend` combine `MediaServerDevices` + LibVLC `MediaDiscoverer` (`upnp`, `microdns`) + manual `AddNetworkLocationDialog` (`SMB`/`HTTP`/`HTTPS`/`FTP`/`WebDAV`) persisted in SQLite `network_sources` + `PasswordVault` (`ADR-0008`), plus WebDAV `PROPFIND` / HTML directory parsing. |
| **D3D11 Video Upscaling (`VideoUpscaleOption`)** | `Screenbox.VideoView` passes `--d3d11-upscale-mode` (`Linear`/`Point`/`Super`) via `SwapChainPanel`; previously hidden on Xbox. | **Unlocked on Xbox** in `SettingsPage.xaml` (`VideoUpscaling`). |
| **WebView2 (`Screenbox.Lively`)** | WebView2 Evergreen Runtime is unavailable on Xbox and risks the 1 GB foreground RAM cap. | **Gated off on Xbox** across `SettingsPage.xaml(.cs)`, `PlayerPage.xaml(.cs)`, `PlayerPageViewModel.cs`, and `LivelyWallpaperSelectorViewModel.cs`. |
| **Desktop Shell Actions & Windowing** | No desktop File Explorer, `OpenWith` picker, or free-form window resizing on Xbox; `Program.cs` disables multi-instancing on Xbox. | Gated off via `IPlatformInfoService.IsXbox` / `DeviceInfoHelper.IsDesktop`: `OpenWithCommand`, `OpenInFileExplorerCommand`, `PropertyViewModel.OpenFileLocationCommand`, `FrameCaptureLocation`, `SaveSnapshotAsync`, `UseMultipleInstances`, `CompactOverlay`/`Fullscreen`, and window-resize accelerators (`1-4`, `F`, `Ctrl +/-`). |
| **~1 GB UWP Foreground RAM Cap & SMTC** | Xbox UWP apps have ~1 GB foreground memory budget; background audio & Guide controls use SMTC. | Disabled `BackdropMaterial` and live `AcrylicBrush` blur in Ten-Foot mode (`AlwaysUseFallback = true`); preserved `backgroundMediaPlayback` + `SystemMediaTransportControlsService`. |

---

## 4. Online Xbox UX Research & References (R1, R2)

All online guidance below was translated directly into Screenbox's Ten-Foot architecture:

1. **Microsoft Learn — *Designing for Xbox and TV* / *Screen sizes and breakpoints* (`https://learn.microsoft.com/windows/uwp/xbox-apps/media-app-architecture`, `https://learn.microsoft.com/windows/uwp/xbox-apps/supported-technologies`, `https://learn.microsoft.com/windows/uwp/xbox-apps/turn-off-overscan`)**:
   - **200% default scaling (`960×540 epx` on 1080p)** -> Retained 200% scaling (`BD-6a`) instead of `TrySetDisableLayoutScaling(true)`, switched `MainPage` to `PaneDisplayMode="Top"`, and adapted `MiniPlayer` (`TenFootMini`) to `960 epx`.
   - **TV-safe overscan area (`48×27 px` on 1080p canvas)** -> Added `TenFootLayoutMetrics` & `TenFootTokens.xaml` outer margins (`48,28,48,28` / `40,24,40,24` / `32,24,32,24`) to compensate for `ApplicationViewBoundsMode.UseCoreWindow`.
   - **TV-safe Limited RGB colors (16–235) & material cost** -> Replaced `#000000`/`#FFFFFF` with `#141416`–`#38383E` and `#EBEBEB` (`TenFootTokens.xaml`), and replaced Mica/`AcrylicBrush` blur with solid surfaces and gradient scrims (`TvTopScrimBrush`, `TvBottomScrimBrush`, `TvCardBottomScrimBrush`).
2. **Microsoft Learn — *Gamepad and remote interactions*, *How to disable mouse mode*, *High contrast themes*, *Background media & SMTC* (`https://learn.microsoft.com/en-us/windows/apps/design/input/gamepad-and-remote-interactions`, `https://learn.microsoft.com/en-us/windows/uwp/xbox-apps/how-to-disable-mouse-mode`, `https://learn.microsoft.com/en-us/windows/apps/design/accessibility/high-contrast-themes`, `https://learn.microsoft.com/windows/uwp/audio-video-camera/play-media-in-the-background`, `https://learn.microsoft.com/windows/uwp/audio-video-camera/integrate-with-systemmediatransportcontrols`)**:
   - Preserved `RequiresPointerMode.WhenRequested` and `FocusVisualKind.Reveal` (`3 epx` borders, `16 epx` card gutters), added `HighContrast` dictionaries, wired `GamepadXYNavigationBehavior` across 22 pages, fixed `FocusRetentionHelper` / `IPlayerFocusService` popup/`InputPane` focus restoration, and wired `DisplayRequestService` (`RequestActive`/`RequestRelease`/`ReleaseAll`).
3. **Microsoft Learn — *Unsupported Xbox features*, *FAQ*, *App capability declarations*, & Store Policy `10.13.4` (`https://learn.microsoft.com/windows/uwp/xbox-apps/unsupported-xbox-features`, `https://learn.microsoft.com/windows/uwp/xbox-apps/frequently-asked-questions`, `https://learn.microsoft.com/windows/uwp/packaging/app-capability-declarations`)**:
   - Eliminated all OS `FileOpenPicker`/`FolderPicker`/`FileSavePicker`/`Launcher`/`ms-settings:*` paths on Xbox (`ADR-0007`) and surfaced NTFS `ALL APPLICATION PACKAGES` guidance for `RemovableDevices`.
4. **WinUI 3 / Windows App SDK & WebView2 Platform Constraints (`github.com/microsoft/WindowsAppSDK`)**:
   - Confirmed WinUI 3 does not support Xbox and WebView2 is unsupported/heavy on Xbox, justifying retention of UWP + WinUI `2.8.7` and gating `Screenbox.Lively` off Xbox (`ADR-0006`).
5. **Real-World 10-Foot Media Apps (Kodi Wiki / `kodi.tv`, VideoLAN `vlc-winrt` & `LibVLCSharp`, Plex Support `plex.tv`, Jellyfin Xbox `github.com/jellyfin/jellyfin-xbox`, Xbox Media/Blu-ray Player)**:
   - **Kodi**: Inspired explicit `AddNetworkLocationDialog` ("Add network location" fallback alongside LAN discovery) and `GamepadMenu` quick options.
   - **VideoLAN / `LibVLCSharp`**: Informed `VlcNetworkBrowserBackend` `MediaDiscoverer` (`"upnp"`, `"microdns"`) + credentialed SMB/FTP/WebDAV browsing.
   - **Plex / Netflix / Xbox Media Player**: Informed `HomePage` Continue Watching + USB/Network multi-row rails, contextual `GamepadHintsBar`, direct D-pad `SeekBar` scrubbing (`IsFocusEngagementEnabled="False"`), `LB`/`RB` & `LT`/`RT` skip, and `GamepadB` OSD-first unwind before minimizing.
   - **Jellyfin native UWP vs. WebView**: Validated native WinUI 2 XAML `XYFocus` over web-wrapped shells.

---

## 5. Console/TV Rethink, Content Surfacing & Home Screen (R2)

Desktop assumptions (`KnownFolders.VideosLibrary`/`MusicLibrary`, `StorageLibrary.RequestAddFolderAsync`, `FileOpenPicker`, and `ms-settings:connecteddevices`) fail on Xbox because consoles have no curated local media folders and users plug in USB drives or stream from NAS/DLNA servers. Screenbox shifts to a **USB + Network-first 10-foot experience**:

- **Multi-Row Console Home Hub (`Screenbox/Pages/HomePage.xaml`, `Screenbox.Core/ViewModels/HomePageViewModel.cs`)**:
  - Preserves `DesktopContentGrid` when `UseTenFootUi == false` and activates `TenFootHubScrollViewer` in Ten-Foot mode:
    1. **Continue Watching** (`ShowContinueWatching`): Hydrates resume progress (`RecentMediaItemViewModel.ResumePosition`, `ResumeProgressPercent`, `CommonGridViewItem.ProgressValue`) from SQLite via `IPlaybackProgressTracker`, or displays a **3-card Guided Onboarding Hero** (`HomeOnboardingActionKind.BrowseUsbMedia`, `NetworkSources`, `OpenUrl`) when empty (`ShowOnboardingHero`). Toggling `ShowRecent` off hides Continue Watching while keeping USB, Network, and Shortcuts visible.
    2. **Connected USB & Removable Drives** (`RemovableDrives`): Live-updated via `IRemovableStorageService.DrivesChanged`, with empty/inaccessible NTFS `ALL APPLICATION PACKAGES` guidance (`ShowUsbPermissionGuidance`) and `FolderViewPageViewModel` root breadcrumb fixes.
    3. **Network & Pinned Sources** (`PinnedNetworkSources`): Live-synced via `NetworkSourcesChangedMessage` with quick launch to `NetworkPage` and `AddNetworkLocationDialog`.
    4. **Quick Library Shortcuts & Playlists** (`LibraryShortcuts`: `Videos`, `Music`, `Network`, `Playlists`, plus `Playlists`).
- **Non-Dead-End Empty Library Pages (`VideosPage.xaml(.cs)`, `MusicPage.xaml`, `FolderViewPage.xaml`)**:
  - On Xbox/Ten-Foot (`ShowXboxOrTenFootActions`), `VideosPageViewModel.ShouldCollapseLibraryTabs` keeps `Folders`/`AllVideos` tabs open when empty, hides desktop `AddFolderAsync`, and exposes `BrowseUsbCommand`, `OpenNetworkCommand`, and `OpenUrlCommand`.
- **Unified Network Hub (`NetworkPage.xaml(.cs)`, `NetworkPageViewModel.cs`, `AddNetworkLocationDialog.xaml(.cs)`)**:
  - Removes `ms-settings:connecteddevices`, combines `KnownFolders.MediaServerDevices` + LibVLC `MediaDiscoverer` (`upnp`/`microdns`) + saved/pinned `NetworkSource` entries (`Smb`, `Http`, `Https`, `Ftp`, `WebDav`), persists metadata in durable SQLite `network_sources` and secrets in `PasswordVault` (`ICredentialVaultService`), and renders inline error recovery (`Retry` / `Remove`) on unreachable/auth-failed hosts.

---

## 6. Disruptive System UI Catalog & Dedicated In-App Replacements (R3)

### 6.1 Complete Eliminated / Gated System UI Inventory

| # | Call Site | System API Eliminated on Xbox | Replacement / Gating in `HEAD` |
|---|---|---|---|
| 1 | `CommonViewModel.OpenFilesAsync` | `FileOpenPicker.PickMultipleFilesAsync` | `IInAppPickerService.PickMultipleFilesAsync` -> `InAppMediaPickerDialog` |
| 2 | `HomePageViewModel.OpenFolderAsync` | `FolderPicker.PickSingleFolderAsync` | `IInAppPickerService.PickFolderAsync` -> `InAppMediaPickerDialog` (`OpenFolder`) |
| 3 | `PlayQueuePanelViewModel.AddFilesAsync` | `FileOpenPicker.PickMultipleFilesAsync` | `IInAppPickerService.PickMultipleFilesAsync` -> `InAppMediaPickerDialog` |
| 4 | `PlayQueuePageViewModel.AddFolderAsync` | `FolderPicker.PickSingleFolderAsync` | `IInAppPickerService.PickFolderAsync` -> `InAppMediaPickerDialog` (`OpenFolder`) |
| 5 | `PlaylistDetailsPageViewModel.AddFilesAsync` | `FileOpenPicker.PickMultipleFilesAsync` | `IInAppPickerService.PickMultipleFilesAsync` -> `InAppMediaPickerDialog` |
| 6 | `PlaylistDetailsPageViewModel.ExportPlaylistAsync` | `FileSavePicker.PickSaveFileAsync` | `IInAppPickerService.PickSavePlaylistAsync` -> `InAppSavePlaylistDialog` |
| 7 | `PlaylistsPageViewModel.ImportPlaylistAsync` | `FileOpenPicker.PickSingleFileAsync` | `IInAppPickerService.PickFileAsync` -> `InAppMediaPickerDialog` (`ImportPlaylist`) |
| 8 | `PlaylistsPageViewModel.ExportPlaylistAsync` | `FileSavePicker.PickSaveFileAsync` | `IInAppPickerService.PickSavePlaylistAsync` -> `InAppSavePlaylistDialog` |
| 9 | `CompositeTrackPickerViewModel.AddSubtitleAsync` | `FileOpenPicker.PickSingleFileAsync` | `IInAppPickerService.PickFileAsync` -> `InAppMediaPickerDialog` (`PickSubtitle`) + `IMediaPlayer.AddSubtitle(Uri, bool)` |
| 10 | `SettingsPageViewModel.ChangeFrameCaptureLocationAsync` / `OpenFrameCaptureFolderAsync` | `FolderPicker` / `Launcher.LaunchFolderAsync` | UI gated `IsDesktop` + ViewModel `if (_platformInfo.IsXbox) return;` |
| 11 | `LivelyWallpaperSelectorViewModel.BrowseVisualizer` / `OpenWallpaperLocation` | `FileOpenPicker` / `Launcher.LaunchFolderAsync` | UI gated `IsDesktop` + ViewModel `if (_platformInfo.IsXbox) return;` |
| 12 | `OpenWithCommand`, `OpenInFileExplorerCommand`, `PropertyViewModel.OpenFileLocationCommand`, `PlayerControlsViewModel.SaveSnapshotAsync` | `Launcher.LaunchFileAsync` (`DisplayApplicationPicker`) / `LaunchFolder*` | Gated off via `!IPlatformInfoService.IsXbox` / `!DeviceInfoHelper.IsXbox` / `DeviceInfoHelper.IsDesktop` |
| 13 | `NetworkPage.xaml`, `SettingsPage.xaml.cs`, `NotificationView.xaml.cs` | `ms-settings:connecteddevices`, `ms-settings:search`, `ms-settings:privacy-*` | `connecteddevices` removed; `search` and `privacy-*` gated off `IsXbox` |

### 6.2 In-App Picker & Export Architecture (`ADR-0005` & `ADR-0007`)

1. Core ViewModels call `IInAppPickerService` (`InAppPickerService`). When `ShouldUseInAppPicker` (`_platformInfo.IsXbox || _generalSettings.UseTenFootUi`) is `true`, `InAppPickerService` sends `InAppPickerRequestMessage` or `InAppSavePlaylistRequestMessage` (`AsyncRequestMessage<InAppPickerResult?>`) via `IMessenger`.
2. `MainPage` receives the request on its `DispatcherQueue`, serializes modal dialogs with `_pickerDialogGate` (`SemaphoreSlim(1, 1)`) and `HasOpenContentDialog()`, and shows `InAppMediaPickerDialog` (`InAppMediaPickerViewModel`) or `InAppSavePlaylistDialog` (`InAppSavePlaylistViewModel`) with `FocusRetentionHelper.Attach(...)`.
3. `InAppMediaPickerViewModel` browses **USB Drives**, **Network & Pinned/Discovered Sources**, and **Library** (`InAppPickerSourceTab`), filters strictly by `Request.AllowedExtensions`, handles `OpenFolder` current-folder vs explicit-folder selection cleanly, and returns `StorageFile`s, `BrowseEntry` network items, `MediaViewModel`s, or folder targets.
4. `InAppSavePlaylistViewModel` browses writable USB/Library folders, validates filenames (including Windows reserved device stems like `NUL.m3u8`), checks collisions atomically, and handles read-only/access errors inline without leaving the dialog.

---

## 7. Big UI Decisions (`BD-1`–`BD-6`) & Verification Boundary (R4)

| ID | Topic | Options Evaluated & Trade-offs | Approved Decision & Implementation (`HEAD`) |
|---|---|---|---|
| **BD-1a** | Shell Layout | **Top nav bar** (10-foot hero, full 960 epx width, zero left-rail focus collisions) vs **Left `Compact` rail** (preserves vertical height but squeezes 960 epx width). | **Option A (`PaneDisplayMode="Top"`)** in `MainPage.xaml(.cs)` + `NavigationViewEx.cs`. |
| **BD-1b** | Code Structure | **Adaptive single XAML + runtime toggle** (100% shared ViewModels & Desktop HTPC testability) vs separate `DeviceFamily-Xbox` XAML files (duplicates ~22 pages). | **Option 1**: Adaptive single XAML + `GeneralSettingsContext.UseTenFootUi` (`TenFootTokens.xaml`, `ADR-0006`). |
| **BD-2** | Console Home & Surfacing | **Multi-row 10-foot Media Hub** (Continue Watching/Onboarding + USB + Network + Shortcuts/Playlists) vs single `Recent` grid with quick-action bar. | **Option B**: Multi-row 10-foot Hub in `HomePage.xaml` & `HomePageViewModel.cs`. |
| **BD-3** | System Pickers | **Strict zero-system-picker on Xbox** (never leaves 10-foot UI, Store Policy safe) vs in-app primary with OS fallback. | **Option B**: Strict zero-system-picker (`IInAppPickerService` + `InAppMediaPickerDialog` + `InAppSavePlaylistDialog`, `ADR-0007`). |
| **BD-4** | Network Depth | **Unified Network Hub** (`MediaServerDevices` + LibVLC `MediaDiscoverer` + SMB/HTTP/FTP/WebDAV manager + SQLite/`PasswordVault`) vs DLNA + URL bookmarks only. | **Option B**: Unified Network Hub (`NetworkSourceService`, `VlcNetworkBrowserBackend`, `AddNetworkLocationDialog`, `ADR-0008`). |
| **BD-5** | Player OSD & Discovery | **Console OSD Overhaul** (`e.Handled`, `DisplayRequest`, focus restore, direct D-pad `SeekBar` scrub, `PlayerQuickOptionsDrawer`, `GamepadHintsBar`) vs incremental `MenuFlyout` tweaks. | **Option B**: Console OSD Overhaul (`PlayerPage.xaml(.cs)`, `SeekBar.xaml(.cs)`, `PlayerQuickOptionsDrawer.xaml(.cs)`, `GamepadHintsBar.xaml(.cs)`). |
| **BD-6a** | Scaling & TV Visuals | **Keep 200% (`960×540 epx`)** + TV-safe margins/colors/scrims + unlock `VideoUpscaleOption` + hide `Lively` vs `TrySetDisableLayoutScaling(true)`. | **Option A**: Keep 200% scaling + `TenFootTokens.xaml` + `VideoUpscaleOption` unlocked + `Lively` gated (`ADR-0006`). |
| **BD-6b** | Repo Documentation | Commit `docs/xbox-ux-audit-and-proposal.md` and `docs/xbox-gamepad-testing-checklist.md` in repo vs internal-only notes. | **Yes**: Both documents + `ADR-0006`–`ADR-0008` committed in `docs/`. |

### Verification Scope Boundary
- **Automated & Static Verification (Executed in CI/CLI)**: `Screenbox.Core.Tests` (`TUnit` under `IsAotCompatible=true` and `DisableRuntimeMarshalling=true` with `--fail-on-unobserved-task-exceptions`), VS 2026 MSBuild `Debug|x64` & `Release|x64` compilation, Release `PublishAot` / `PublishTrimmed` / `PublishSingleFile` analyzer rebuilds, `Format-Xaml.ps1 -Validate`, and static `ADR-0001`–`0008` & UX Rubric invariant audits.
- **Manual Hardware / Interactive UWP Verification (Tracked in [`docs/xbox-gamepad-testing-checklist.md`](xbox-gamepad-testing-checklist.md))**: Live `960×540 epx` rendering and 5% TV overscan checks, physical gamepad `XYFocus` / `Reveal` border visual checks, live hardware `DisplayRequest` power behavior, NTFS `ALL APPLICATION PACKAGES` physical USB drives, and real LAN DLNA/SMB/WebDAV servers require physical Xbox console and Desktop Ten-Foot manual sign-off.
