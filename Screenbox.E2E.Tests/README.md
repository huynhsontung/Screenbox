# Screenbox.E2E.Tests

Black-box end-to-end smoke tests for the packaged **Screenbox** UWP app using **TUnit** and **FlaUI.UIA3**.

These tests launch the actual installed MSIX package (no mocks or in-process test host) to verify:
- Cold launch displays the main navigation shell without crashing or showing `CriticalErrorInfo`.
- Navigating between primary pages (`Settings`, `PlayQueue`, `Playlists`, `Home`) succeeds without crashing.
- Cold file activation (`IApplicationActivationManager.ActivateForFile`) opens `PlayerPage`, binds the media title, advances playback on generated `.wav` (audio) and `.avi` (uncompressed RGB video) fixtures, toggles play/pause, and minimizes back to the shell.
- Warm file activation redirects to the running single instance and switches playback to the newly activated file.
- Multi-file activation builds a play queue and advances to the next track via `NextButton`.

## Prerequisites

- **Single-instance mode:** This suite assumes single-instance mode (`UseMultipleInstances` disabled, which is the default).
- A deployed **Debug** (`Screenbox`) or **Sideload** (`18496Starpine.Screenbox.Dev`) MSIX package for the current user.
  - The test runner intentionally does **not** fall back to the Store package (`18496Starpine.Screenbox`) to avoid closing a personal installation.
- Visual Studio 2026 (v18) MSBuild (never `dotnet build`).
- An active interactive desktop session (required by Windows UI Automation).

## Build and Run

```pwsh
$msbuild = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -version "[18.0,19.0)" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe

# Build and deploy Screenbox (stages full AppX\ layout including Assets\Visualizers)
& $msbuild Screenbox\Screenbox.csproj /t:Restore /p:Configuration=Debug /p:Platform=x64 /m
& $msbuild Screenbox\Screenbox.csproj /t:Build /p:Configuration=Debug /p:Platform=x64 /m
.\scripts\Deploy-DevApp.ps1 -Configuration Debug -Platform x64

# Restore & build E2E test project
& $msbuild Screenbox.E2E.Tests\Screenbox.E2E.Tests.csproj /t:Restore /p:Configuration=Debug /p:Platform=x64 /m
& $msbuild Screenbox.E2E.Tests\Screenbox.E2E.Tests.csproj /t:Build /p:Configuration=Debug /p:Platform=x64 /m

# Run tests
.\Screenbox.E2E.Tests\bin\x64\Debug\net11.0-windows10.0.26100.0\Screenbox.E2E.Tests.exe
```

> **Note:** Deploying from Visual Studio also stages and registers `AppX\`. If deploying from the command line, always run `.\scripts\Deploy-DevApp.ps1` rather than registering `bin\...\AppxManifest.xml` directly, otherwise packaged assets such as `Assets\Visualizers` will be missing and `SettingsPage` will crash.

### Testing a Sideload Bundle Locally

To install a built `.msixbundle` and its pre-install kit (the same helper CI uses) and run the suite against it:

```pwsh
$env:SCREENBOX_E2E_AUMID = .\scripts\Install-SideloadApp.ps1 `
    -BundlePath .\Screenbox.msixbundle `
    -InstallKitPath .\Screenbox-PreInstallKit.zip
.\Screenbox.E2E.Tests\bin\x64\Debug\net11.0-windows10.0.26100.0\Screenbox.E2E.Tests.exe
```

## Environment Variables

| Variable | Description |
| --- | --- |
| `SCREENBOX_E2E_AUMID` | Overrides automatic package lookup with an explicit AUMID (`<PackageFamilyName>!<AppId>`). |
| `SCREENBOX_E2E_ARTIFACTS_DIR` | Directory where failure PNG screenshots and UIA tree dumps are written (defaults to `TestResults\E2E`). |
