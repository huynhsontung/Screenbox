<#
.SYNOPSIS
    Installs a sideloaded Screenbox MSIX bundle using its pre-install kit and returns the installed AUMID.

.DESCRIPTION
    Accepts either direct file paths or directories for the .msixbundle and pre-install kit (.zip or
    already-extracted folder). Extracts the kit to a temporary directory when needed, imports the signing
    certificate into LocalMachine\Root and LocalMachine\TrustedPeople, installs the bundle with the
    matching architecture dependencies, cleans up temporary files, and writes only the installed AUMID
    (<PackageFamilyName>!<AppId>) to stdout.

.PARAMETER BundlePath
    Path to the .msixbundle file or a directory containing it.

.PARAMETER InstallKitPath
    Path to the pre-install kit .zip file, a directory containing it, or an already-extracted kit directory.

.PARAMETER Architecture
    Dependency architecture folder to install from Dependencies\<Architecture>. Defaults to x64.

.PARAMETER PackageName
    Expected Appx package identity name. Defaults to 18496Starpine.Screenbox.Dev.

.PARAMETER AppId
    Application ID inside Package.appxmanifest used to construct the AUMID. Defaults to App.

.EXAMPLE
    PS> $aumid = ./scripts/Install-SideloadApp.ps1 -BundlePath .\Screenbox.msixbundle -InstallKitPath .\Screenbox-PreInstallKit.zip
#>

[CmdletBinding()]
param (
    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string]$BundlePath,

    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string]$InstallKitPath,

    [Parameter(Mandatory = $false)]
    [ValidateSet('x64', 'x86', 'ARM64')]
    [string]$Architecture = 'x64',

    [Parameter(Mandatory = $false)]
    [ValidateNotNullOrEmpty()]
    [string]$PackageName = '18496Starpine.Screenbox.Dev',

    [Parameter(Mandatory = $false)]
    [ValidateNotNullOrEmpty()]
    [string]$AppId = 'App'
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $BundlePath)) {
    throw "Bundle path does not exist: $BundlePath"
}

if (-not (Test-Path -LiteralPath $InstallKitPath)) {
    throw "Install kit path does not exist: $InstallKitPath"
}

$bundleItem = Get-Item -LiteralPath $BundlePath
if ($bundleItem.PSIsContainer) {
    $bundle = Get-ChildItem -LiteralPath $bundleItem.FullName -Filter '*.msixbundle' -Recurse -File |
        Select-Object -First 1 -ExpandProperty FullName
    if (-not $bundle) {
        throw "No .msixbundle file found under directory: $($bundleItem.FullName)"
    }
}
else {
    $bundle = $bundleItem.FullName
}

$tempExtractDir = $null
try {
    $kitItem = Get-Item -LiteralPath $InstallKitPath
    $kitDir = $null

    if (-not $kitItem.PSIsContainer) {
        $tempExtractDir = Join-Path ([System.IO.Path]::GetTempPath()) "ScreenboxInstallKit_$([guid]::NewGuid().ToString('N'))"
        Expand-Archive -LiteralPath $kitItem.FullName -DestinationPath $tempExtractDir -Force
        $kitDir = $tempExtractDir
    }
    else {
        $existingCer = Get-ChildItem -LiteralPath $kitItem.FullName -Filter '*.cer' -Recurse -File |
            Select-Object -First 1
        if ($existingCer) {
            $kitDir = $kitItem.FullName
        }
        else {
            $kitZip = Get-ChildItem -LiteralPath $kitItem.FullName -Filter '*.zip' -Recurse -File |
                Select-Object -First 1 -ExpandProperty FullName
            if (-not $kitZip) {
                throw "No certificate (.cer) or pre-install kit (.zip) found under directory: $($kitItem.FullName)"
            }

            $tempExtractDir = Join-Path ([System.IO.Path]::GetTempPath()) "ScreenboxInstallKit_$([guid]::NewGuid().ToString('N'))"
            Expand-Archive -LiteralPath $kitZip -DestinationPath $tempExtractDir -Force
            $kitDir = $tempExtractDir
        }
    }

    $cer = Get-ChildItem -LiteralPath $kitDir -Filter '*.cer' -Recurse -File |
        Select-Object -First 1 -ExpandProperty FullName
    if (-not $cer) {
        throw "No certificate (.cer) found in pre-install kit: $kitDir"
    }

    Write-Host "Importing certificate: $cer"
    Import-Certificate -FilePath $cer -CertStoreLocation 'Cert:\LocalMachine\Root' | Out-Null
    Import-Certificate -FilePath $cer -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null

    $depsPath = Join-Path $kitDir "Dependencies\$Architecture"
    $deps = @(Get-ChildItem -LiteralPath $depsPath -File -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.Extension -in '.appx', '.msix' } |
        Select-Object -ExpandProperty FullName)

    Write-Host "Installing bundle: $bundle (with $($deps.Count) $Architecture dependencies)"
    if ($deps.Count -gt 0) {
        Add-AppxPackage -Path $bundle -DependencyPath $deps -ForceUpdateFromAnyVersion | Out-Null
    }
    else {
        Add-AppxPackage -Path $bundle -ForceUpdateFromAnyVersion | Out-Null
    }

    $pkg = Get-AppxPackage -Name $PackageName | Select-Object -First 1
    if (-not $pkg) {
        throw "Failed to locate installed package '$PackageName'."
    }

    $aumid = "$($pkg.PackageFamilyName)!$AppId"
    Write-Host "Installed: $aumid"
    Write-Output $aumid
}
finally {
    if ($tempExtractDir -and (Test-Path -LiteralPath $tempExtractDir)) {
        Remove-Item -LiteralPath $tempExtractDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
