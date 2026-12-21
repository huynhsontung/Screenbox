# Screenbox Manual Xbox & Gamepad Testing Checklist (R5)

**Scope**: End-to-end manual pass/fail verification for Screenbox's Xbox and Ten-Foot UI/UX overhaul (`M1`–`M5`, `T4-01`–`T4-06`, `BD-1`–`BD-6`).  
**Companion Design Doc**: [`docs/xbox-ux-audit-and-proposal.md`](xbox-ux-audit-and-proposal.md).

---

## 1. Test Environments & Prerequisites

- [ ] **Environment A — Physical Xbox Console (`Xbox One` / `Xbox Series X|S`, Retail or Dev Mode)**
  - Display output set to `1080p` or `4K` with default **200% UWP layout scaling** (`960×540 epx` effective viewport).
  - If supported by the TV/display, enable **5% Overscan / Picture Size: Normal** for TV-safe margin checks, then switch back to **Just Scan / 1:1** to compare.
  - Ensure **Xbox Mouse Mode** is NOT forced on (`RequiresPointerMode="WhenRequested"`).
- [ ] **Environment B — Windows Desktop HTPC / Ten-Foot Test Mode**
  - Connect an Xbox Wireless/USB Controller (`Gamepad` active).
  - Enable **Settings -> Personalization -> TV / Ten-foot mode** (`GeneralSettingsContext.UseTenFootUi = true`).
  - Optional DPI check: test a `1920×1080` window at `200%` display scale (or `960×540` window) to verify `960×540 epx` fit.
- [ ] **Required Media & Network Fixtures**
  - **USB Drive 1 (Permissioned)**: NTFS-formatted USB drive with `ALL APPLICATION PACKAGES` read/write permissions containing a subfolder, `.mp4`/`.mkv` video, `.mp3`/`.flac` audio, external `.srt`/`.ass` subtitle, and `.m3u8` playlist.
  - **USB Drive 2 (Empty or Un-permissioned, optional)**: Empty USB or exFAT/un-permissioned drive to verify NTFS guidance.
  - **LAN Network Sources**: One DLNA/UPnP server, one SMB or HTTP/WebDAV share (tested both with credentials and an unreachable/wrong-port host), and one corrupt/empty `.m3u8` file.

---

## 2. Standard Gamepad Mapping Reference

| Button | Browse / Hub / Library Context | In-App Picker (`InAppMediaPickerDialog`) | Full-Screen Video Player (`PlayerPage`) |
|---|---|---|---|
| **D-Pad / Left Stick** | Navigate focus (`XYFocus` / `GamepadXYNavigationBehavior`) | Navigate entries / breadcrumbs | Wake hidden OSD; scrub `SeekBar` directly when focused; navigate OSD/Drawer |
| **`A` (`GamepadA`)** | Activate / Open / Play | Open folder or toggle/select item | Toggle Play/Pause (when on `PlayPauseButton` or `SeekBar`) / Wake OSD |
| **`B` (`GamepadB`)** | Navigate back (`Frame` / nested `Frame`) | Navigate up folder; close dialog at root | Hide visible video OSD (without minimizing); minimize only when OSD hidden or `AudioOnly`; close `PlayerQuickOptionsDrawer` |
| **`X` (`GamepadX`)** | Toggle Play/Pause (when queue non-empty) | Multi-select toggle or confirm folder (`OpenFolder`) | Quick Play/Pause (or hold 500 ms for 2× if `GesturePressAndHold` enabled) |
| **`Y` (`GamepadY`)** | Focus `NavigationViewEx` search (`AutoSuggestBox`) | — | Open `PlayQueueFlyout` |
| **`Menu` (`GamepadMenu`)** | Open item `MediaMenuFlyout` | — | Open `PlayerQuickOptionsDrawer` (Ten-Foot) / context menu (Desktop) |
| **`View` (`GamepadView`)** | Toggle Player / `MiniPlayer` from any display mode | — | Toggle Player visibility (`Visible` <-> `Minimal`) |
| **`LB` / `RB`** | Rewind / Fast-Forward (`1×` step, when queue active) | Switch `UsbDevices` / `Network` / `Library` tabs | Rewind / Fast-Forward (`1×` step); switch sections inside `PlayerQuickOptionsDrawer` |
| **`LT` / `RT`** | — | — | Rewind / Fast-Forward (`4×` step when `PlayerVisible`) |

---

## 3. Manual Verification Suites

### Suite 1 — First-Run, Top Shell, Visual Tokens & Feature Gating (`T4-01`, M1–M3)

- [ ] **1.1 Top Navigation Shell (`MainPage`)**
  - **Action**: Launch on Xbox (or Desktop with `UseTenFootUi = true`) with an empty local library.
  - **Pass Criteria**: `NavigationViewEx` uses `PaneDisplayMode="Top"` across the top (`Home`, `Videos`, `Music`, `Queue`, `Network`, `Playlists`, `Settings`, `NavViewSearchBox`). All items fit cleanly within `960 epx` with zero horizontal clipping.
  - **Fail Condition**: Left `Compact` rail appears in Ten-Foot mode, or top nav items overflow/clip off-screen.
- [ ] **1.2 TV-Safe Margins, Colors, Scrims & Reveal Focus (`TenFootTokens.xaml`)**
  - **Action**: Inspect `HomePage`, `VideosPage`, `SettingsPage`, and `NotificationView` at `960×540 epx` (and under 5% overscan if available). Move focus between adjacent cards.
  - **Pass Criteria**: Content respects TV-safe outer margins (`>= 24 epx` vertical, `>= 32–48 epx` horizontal); dark backgrounds are charcoal (`#141416`–`#2E2E34`, never pure `#000000`); light text is `#EBEBEB` (never `#FFFFFF` bloom); no live `AcrylicBrush` blur or Mica artifacts appear; `3 epx` Reveal Focus borders do not clip against neighboring cards (`16 epx` gutters).
  - **Fail Condition**: Header/cards touch the viewport edge, overscan clips focus rings, or pure `#000000`/`#FFFFFF` / stacked `AcrylicBrush` appears.
- [ ] **1.3 Empty First-Run Hero & Non-Dead-End Library Pages**
  - **Action**: Open `HomePage`, `VideosPage`, and `MusicPage` with zero indexed media and no USB connected.
  - **Pass Criteria**: `HomePage` shows the 3-card Guided Onboarding Hero (`Browse USB`, `Network Sources`, `Open URL`) plus `LibraryShortcuts` and USB empty card. `VideosPage` (`Folders`/`AllVideos` tabs stay visible) and `MusicPage` surface `Browse USB`, `Network`, and `Open URL` actions instead of collapsing to dead ends.
  - **Fail Condition**: `VideosPage`/`MusicPage` collapse all tabs or show zero interactive buttons on Xbox.
- [ ] **1.4 `GamepadHintsBar` & Settings Feature Gating**
  - **Action**: Inspect `BrowseHintsBar` at bottom of `MainPage`, then open `SettingsPage`.
  - **Pass Criteria**: `BrowseHintsBar` displays `[A] Select`, `[Y] Search`, `[Menu] Options` (and omits `[X] Play` when queue is empty and `[B] Back` when `CanGoBack == false`). In `SettingsPage` on Xbox: `SettingsTenFootModeCard` and `VideoUpscaling` (`Linear`/`Point`/`Super`) are visible; `SettingsAudioVisualExpander` (`Lively`), `FrameCaptureLocation`, `UseMultipleInstances`, `AddFolder`, and `ManageSystemIndexing` (`ms-settings:search`) are hidden.
  - **Fail Condition**: `Lively`, `FrameCaptureLocation`, or `ms-settings:search` is visible/usable on Xbox, or `VideoUpscaling` is hidden on Xbox.

### Suite 2 — Navigation, Gamepad Routing & Focus Retention (M1, M2)

- [ ] **2.1 `GamepadY` Search & `XYFocus` Across All Pages**
  - **Action**: Press `Y` from `HomePage`, type or dismiss OSK, then navigate D-pad `Up`/`Down`/`Left`/`Right` between `NavView` Top items and page content across `HomePage`, `VideosPage` (`AllVideosPage`, `FolderViewPage`), `MusicPage` (`SongsPage`, `AlbumsPage`, `ArtistsPage`), `NetworkPage`, `PlaylistsPage`, `PlayQueuePage`, `SearchResultPage`, and `SettingsPage`.
  - **Pass Criteria**: `GamepadY` focuses `NavViewSearchBox` inner `TextBox`; `Down` moves cleanly from every top nav item (including `NavViewSearchBox` and `Settings`) into page content and `Up` returns cleanly without trapping focus in any `ListViewItem` (`IsFocusEngagementEnabled="False"`).
  - **Fail Condition**: D-pad stalls on `NavViewSearchBox`, requires `A` engagement to enter/leave `MediaListViewItem` rows, or drops focus to `null`.
- [ ] **2.2 `GamepadView` Mode-Agnostic Toggle**
  - **Action**: Start playback, minimize to `MiniPlayer`, navigate to `VideosPage`/`NetworkPage`, and press `View` (`GamepadView`).
  - **Pass Criteria**: `GamepadView` expands the player from any browse page regardless of `NavigationViewDisplayMode` (`Top`/`Compact`/`Minimal`/`Expanded`) and toggles back when pressed again.
  - **Fail Condition**: Pressing `View` does nothing outside `Expanded` mode.
- [ ] **2.3 `FocusRetentionHelper` on `ContentDialog` & `MenuFlyout`**
  - **Action**: Focus an item card/row, press `Menu` to open `MediaMenuFlyout`, press `B` to dismiss; then open `OpenUrlDialog` or `AddNetworkLocationDialog` and press `B` to cancel.
  - **Pass Criteria**: `BrowseHintsBar` switches to `Dialog` mode (`[A] Confirm`, `[B] Cancel`, omitting `[Y] Search`) while a `ContentDialog` is open, and closing either `MenuFlyout` or `ContentDialog` restores focus directly to the invoking control.
  - **Fail Condition**: Focus becomes `null` after dismissing a flyout/dialog, stranding gamepad navigation.
- [ ] **2.4 Desktop Pointer/Gamepad Hysteresis (Environment B)**
  - **Action**: On Desktop with `UseTenFootUi = false`, press a gamepad button, then jiggle the mouse briefly (`< 600 ms`), then move the mouse continuously for `> 1.5 s`.
  - **Pass Criteria**: `GamepadHintsBar` appears immediately on gamepad input, ignores brief pointer jitter, and fades out only after sustained pointer motion past cooldown.
  - **Fail Condition**: Hints flicker rapidly between gamepad and pointer states.

### Suite 3 — USB Plug-and-Play, NTFS Guidance & Continue Watching (`T4-02`, M1, M3)

- [ ] **3.1 Live USB Insertion/Removal & NTFS `ALL APPLICATION PACKAGES` Guidance**
  - **Action**: On `HomePage`, insert **USB Drive 1** (wait 2–3s), verify drive tile appears; optionally insert **USB Drive 2** (empty/un-permissioned), then unplug a drive while on `HomePage`.
  - **Pass Criteria**: `HomePage.RemovableDrives` updates live without app restart; opening a drive navigates to `FolderViewPage` where breadcrumb index `0` stays in the drive root; empty/inaccessible drives display the NTFS `ALL APPLICATION PACKAGES` guidance card (`ShowUsbPermissionGuidance`).
  - **Fail Condition**: Drives fail to update on plug/unplug, crash on inaccessible root, or duplicate permission banners.
- [ ] **3.2 Continue Watching Progress & `ShowRecent` Toggle**
  - **Action**: Play a video past 10% duration, pause/minimize back to `HomePage`, verify resume progress bar on the Continue Watching card, then toggle **Show recent media** OFF and ON in `SettingsPage`.
  - **Pass Criteria**: Continue Watching card renders `ProgressValue` bar and resumes near the saved position; `ShowRecent = false` hides Continue Watching while keeping USB Drives, Pinned Network Sources, and Library Shortcuts visible.
  - **Fail Condition**: Progress bar never updates, or disabling `ShowRecent` hides USB/Network rows.

### Suite 4 — Unified Network Hub & Credential Vault (`T4-03`, M3)

- [ ] **4.1 DLNA/UPnP/mDNS Discovery & Zero `ms-settings:connecteddevices`**
  - **Action**: Open `NetworkPage` with a DLNA/UPnP server on the LAN (and also test with all network servers off).
  - **Pass Criteria**: Discovered servers appear under `DiscoveredServers` (`MediaServerDevices` + LibVLC `MediaDiscoverer` `upnp`/`microdns`); empty state contains NO `ms-settings:connecteddevices` link.
  - **Fail Condition**: Clicking any link on `NetworkPage` launches Xbox OS Settings.
- [ ] **4.2 `AddNetworkLocationDialog`, Pin to Home & Restart Persistence**
  - **Action**: Open `AddNetworkLocationDialog`, test invalid port/empty host validation, then add an authenticated SMB or WebDAV share with **Pin to Home** checked, browse into it, play a file, force-close and relaunch Screenbox.
  - **Pass Criteria**: Invalid inputs show inline validation without closing; pinned share appears live on both `NetworkPage` and `HomePage` (`PinnedNetworkSources`); share and saved `PasswordVault` credentials survive app restart and browse immediately without re-prompting.
  - **Fail Condition**: Share disappears on restart, password fails to persist, or credentials fail to authenticate.
- [ ] **4.3 Unreachable Host Recovery**
  - **Action**: Add or open a share pointing to an offline IP/wrong port.
  - **Pass Criteria**: Inline error banner appears with functional `Retry` and `Remove` buttons (`Retry` re-attempts browse; `Remove` deletes source and clears focus cleanly).
  - **Fail Condition**: Infinite spinner, unhandled exception, or lost focus after error.

### Suite 5 — Strict Zero-System-Picker & In-App Picker/Export Flows (`T4-04`, M4)

Confirm **zero OS `FileOpenPicker`, `FolderPicker`, `FileSavePicker`, `Launcher`, or `ms-settings:*` sheets** appear across all 9+2 flows on Xbox:

- [ ] **5.1 `InAppMediaPickerDialog` Controls & Navigation**
  - **Action**: Trigger `OpenFiles` from `HomePage` or `MainPage`; use `LB`/`RB` to switch between `UsbDevices`, `Network`, and `Library`; drill into a folder (`A`), multi-select (`X`), press `B` inside subfolder vs at root.
  - **Pass Criteria**: `LB`/`RB` cycles tabs; `X` toggles selection in multi-select (`OpenFiles`) or selects focused folder (`OpenFolder`); `B` navigates up one folder inside subfolders and cancels/closes at root, restoring invoking focus.
  - **Fail Condition**: Any OS picker opens, or `B` closes the whole dialog instead of going up a folder.
- [ ] **5.2 All 9 Active Picker Call Sites (On Xbox)**
  - [ ] `HomePage` / `Common`: **Open file(s)** -> `InAppMediaPickerDialog` (`OpenFiles`)
  - [ ] `HomePage`: **Open folder** -> `InAppMediaPickerDialog` (`OpenFolder`, Confirm selects current browsed folder unless `X` explicitly picks child)
  - [ ] `PlayQueuePanel` (Player Play Queue flyout): **Add file(s)** -> `InAppMediaPickerDialog`
  - [ ] `PlayQueuePage`: **Add folder** -> `InAppMediaPickerDialog` (`OpenFolder`)
  - [ ] `PlaylistDetailsPage`: **Add file(s)** -> `InAppMediaPickerDialog`
  - [ ] `PlaylistsPage`: **Import playlist** -> `InAppMediaPickerDialog` (filters to `.m3u`/`.m3u8`; non-playlist files excluded)
  - [ ] `PlaylistsPage`: **Export playlist** -> `InAppSavePlaylistDialog`
  - [ ] `PlaylistDetailsPage`: **Export playlist** -> `InAppSavePlaylistDialog`
  - [ ] `CompositeTrackPicker` / `PlayerQuickOptionsDrawer`: **Add subtitle** -> `InAppMediaPickerDialog` (filters to `.srt`/`.vtt`/`.ass`/`.idx`/`.sub`, supports both USB and network `.srt`/`.ass`)
- [ ] **5.3 `InAppSavePlaylistDialog` Edge Cases & Desktop-Gated Actions**
  - **Action**: Test exporting with empty filename, reserved device stem (`NUL`), and existing filename collision warning; verify `OpenWith` and `Properties -> Open file location` are absent on Xbox.
  - **Pass Criteria**: Reserved/empty filenames show inline error before closing; collision warning updates accurately; `OpenWith` and `OpenFileLocation` are absent on Xbox.
  - **Fail Condition**: `InAppSavePlaylistDialog` closes on invalid name, or `OpenWith`/`OpenFileLocation` appears on Xbox.

### Suite 6 — 10-Foot Player OSD, Direct `SeekBar`, `PlayerQuickOptionsDrawer` & `960 epx` `MiniPlayer` (M5)

- [ ] **6.1 `DisplayRequest` & `GamepadB` / `GamepadY` / `GamepadMenu` Routing**
  - **Action**: Play a video (`PlayerVisibility == Visible`) and wait beyond normal console idle dim time; press `B` while OSD is visible, then press `B` again after OSD hides; press `Y`; also test `B` while playing `AudioOnly` music.
  - **Pass Criteria**: Xbox screen does not dim during active video playback, and dims normally once paused/stopped; first `B` on visible video OSD hides OSD (`e.Handled = true`, stays fullscreen); second `B` (when OSD hidden) or `B` during `AudioOnly` minimizes to `MiniPlayer`; `Y` opens `PlayQueueFlyout` constrained inside window bounds.
  - **Fail Condition**: Screen dims mid-movie, or `B` minimizes the player while video OSD is visible.
- [ ] **6.2 Direct D-pad `SeekBar` Scrubbing & Shoulder/Trigger Skip**
  - **Action**: Focus `SeekBar` with D-pad, press `Left`/`Right` directly (without pressing `A` first), press `Up`/`Down` to leave `SeekBar`, and press `LB`/`RB` (`1×`) & `LT`/`RT` (`4×`).
  - **Pass Criteria**: `SeekBar` scrubs immediately on `Left`/`Right` (`IsFocusEngagementEnabled="False"`); `Up`/`Down` moves cleanly to `PlayerTitleBar` / `PlayerControls`; `LB`/`RB`/`LT`/`RT` seek smoothly; `PlayerOsdHintsBar` fades out cleanly in sync with `ControlsHidden`.
  - **Fail Condition**: `SeekBar` requires pressing `A` to engage, or traps D-pad `Up`/`Down`.
- [ ] **6.3 `PlayerQuickOptionsDrawer` & `InputPane` Focus Recovery**
  - **Action**: Press `Menu` (or `MoreButton`) during video playback; cycle sections with `LB`/`RB` (`PlaybackSpeed`, `AspectRatio`, `AudioAndSubtitles`, `Chapters`, `Cast`, `More`); change speed (`1.25×`), change aspect ratio (`16:9` chip), adjust audio/subtitle delay (`-50/+50 ms`), add external `.srt` via `InAppMediaPickerDialog`, open `CreatePlaylist` (dismiss OSK), and press `B` to close drawer.
  - **Pass Criteria**: Focus stays contained inside `PlayerQuickOptionsDrawer` (does not leak behind scrim); `PlayerOsdHintsBar` updates to `QuickOptions` mode without overlapping `DrawerSurface` at `960×540 epx`; adding `.srt` updates live subtitle list immediately; closing `InputPane` or drawer restores focus cleanly (`MoreButton`).
  - **Fail Condition**: Focus escapes behind drawer scrim, hints overlap drawer, or focus is lost after closing drawer/OSK.
- [ ] **6.4 `960 epx` `MiniPlayer` Fit**
  - **Action**: Minimize video or audio to `MiniPlayer` at `960×540 epx` (`TopTenFoot` / `TopTenFootXbox`).
  - **Pass Criteria**: `TenFootMini` collapses desktop-overflow controls (`VolumeControl` -> `VolumeButton`, `AudioAndCaptionButton`, `MoreButton`, `CompactOverlayButton`, `FullscreenButton`); title truncates cleanly with ellipsis; TV-safe `48,0,48,10` margin holds without clipping or crowding.
  - **Fail Condition**: Controls overlap, clip, or wrap awkwardly at `960 epx`.

### Suite 7 — Desktop HTPC Runtime Toggle & Hostile Error Recovery (`T4-05`, `T4-06`)

- [ ] **7.1 Desktop HTPC Runtime Toggle (`UseTenFootUi`)**
  - **Action**: On Desktop with an active `PlayQueue` and search query, toggle **TV / Ten-foot mode** ON -> browse/open player -> toggle OFF.
  - **Pass Criteria**: Shell switches `Auto/Left` <-> `Top`, `HomePage` switches Desktop <-> Ten-Foot Hub, `GamepadHintsBar` toggles cleanly, and active `PlayQueue` continues uninterrupted.
  - **Fail Condition**: Queue clears, visual brushes stay stale (`AcrylicBrush` stuck), or `PaneDisplayMode` desyncs.
- [ ] **7.2 Hostile Input & Mid-Playback Error Recovery**
  - **Action**: Unplug USB mid-playback, attempt unreachable SMB stream, import corrupt `.m3u8`, cancel dialogs with `B`, and rapidly mash `B`/`Menu`/`Y`.
  - **Pass Criteria**: Localized `NotificationView` errors appear cleanly without crashing; zero OS pickers or `ms-settings:*` pages launch; `DisplayRequest` releases on failure; valid focus remains controllable via D-pad.
  - **Fail Condition**: App crashes, soft-locks with `null` focus, or leaves `DisplayRequest` held after failure.

---

## 4. Verification Sign-Off Record

| Environment | Tester / Role | Build / Commit | Suites Verified | Result (`PASS`/`FAIL`) | Notes / Date |
|---|---|---|---|---|---|
| **Automated CI / CLI Gates** | M6 Verification Pipeline | `xbox_ui_ux_improvements` | `Screenbox.Core.Tests` (`T1`–`T5`), `Format-Xaml.ps1 -Validate`, MSBuild `Debug\|x64` & `Release\|x64`, Release AOT/Trim/SingleFile | *Pending final M6 run* | Verified headless & compile-time invariants only |
| **Environment B: Desktop HTPC Ten-Foot** | Manual QA | | Suites 1, 2, 4, 5, 6, 7 | `[ ] PASS  [ ] FAIL` | |
| **Environment A: Physical Xbox Console (`960×540 epx`)** | Manual QA | | Suites 1–7 (`T4-01`–`T4-06`) | `[ ] PASS  [ ] FAIL` | |
