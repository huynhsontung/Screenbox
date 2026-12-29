<#
.SYNOPSIS
    Stages the Screenbox AppX package layout from Screenbox.build.appxrecipe and registers it for local development.

.DESCRIPTION
    Building Screenbox with MSBuild outputs binaries and Screenbox.build.appxrecipe, but does not stage
    the AppX\ layout folder (such as Assets\Visualizers). This script mirrors Visual Studio's Deploy step
    by copying every file declared in the .appxrecipe into LayoutDir and registering AppxManifest.xml.

.PARAMETER Configuration
    The build configuration (default: Debug).

.PARAMETER Platform
    The build platform (default: x64).
#>

[CmdletBinding()]
param (
    [Parameter(Mandatory = $false)]
    [string]$Configuration = 'Debug',

    [Parameter(Mandatory = $false)]
    [string]$Platform = 'x64'
)

$ErrorActionPreference = 'Stop'

$repositoryPath = Split-Path -Parent $PSScriptRoot
$searchRoot = Join-Path $repositoryPath "Screenbox\bin\$Platform\$Configuration"

if (-not (Test-Path -LiteralPath $searchRoot)) {
    throw "Build output directory not found: $searchRoot. Build Screenbox/Screenbox.csproj with Visual Studio 2026 MSBuild (-p:Configuration=$Configuration -p:Platform=$Platform) first."
}

$recipeFile = Get-ChildItem -Path $searchRoot -Filter 'Screenbox.build.appxrecipe' -Recurse -File |
    Sort-Object -Property LastWriteTimeUtc -Descending |
    Select-Object -First 1

if (-not $recipeFile) {
    throw "Could not find Screenbox.build.appxrecipe under $searchRoot. Build Screenbox/Screenbox.csproj with Visual Studio 2026 MSBuild first."
}

Write-Host "Using recipe: $($recipeFile.FullName)"

[xml]$recipe = Get-Content -LiteralPath $recipeFile.FullName -Raw
$nsManager = New-Object System.Xml.XmlNamespaceManager($recipe.NameTable)
$nsManager.AddNamespace('msb', 'http://schemas.microsoft.com/developer/msbuild/2003')

$layoutDirNode = $recipe.SelectSingleNode('//msb:PropertyGroup/msb:LayoutDir', $nsManager)
$packageNameNode = $recipe.SelectSingleNode('//msb:PropertyGroup/msb:PackageIdentityName', $nsManager)
$archNode = $recipe.SelectSingleNode('//msb:PropertyGroup/msb:PackageArchitecture', $nsManager)

if (-not $layoutDirNode -or -not $packageNameNode -or -not $archNode) {
    throw "Recipe is missing required LayoutDir, PackageIdentityName, or PackageArchitecture metadata."
}

$layoutDir = [System.Uri]::UnescapeDataString($layoutDirNode.InnerText).TrimEnd('\')
$packageName = $packageNameNode.InnerText
$architecture = $archNode.InnerText

New-Item -ItemType Directory -Path $layoutDir -Force | Out-Null

$fileNodes = @()
$fileNodes += $recipe.SelectNodes('//msb:ItemGroup/msb:AppXManifest', $nsManager)
$fileNodes += $recipe.SelectNodes('//msb:ItemGroup/msb:AppxPackagedFile', $nsManager)

$copiedCount = 0
foreach ($node in $fileNodes) {
    if (-not $node) { continue }
    $sourcePath = [System.Uri]::UnescapeDataString($node.GetAttribute('Include'))
    $packagePathNode = $node.SelectSingleNode('msb:PackagePath', $nsManager)
    if (-not $packagePathNode) { continue }

    $relativeDest = [System.Uri]::UnescapeDataString($packagePathNode.InnerText)
    $destPath = Join-Path $layoutDir $relativeDest

    if (-not (Test-Path -LiteralPath $sourcePath)) {
        throw "Missing recipe input file: '$sourcePath' (target '$relativeDest'). Rebuild Screenbox with Visual Studio 2026 MSBuild before deploying."
    }

    $srcInfo = Get-Item -LiteralPath $sourcePath
    $needsCopy = $true
    if (Test-Path -LiteralPath $destPath) {
        $dstInfo = Get-Item -LiteralPath $destPath
        if ($srcInfo.Length -eq $dstInfo.Length -and $srcInfo.LastWriteTimeUtc -eq $dstInfo.LastWriteTimeUtc) {
            $needsCopy = $false
        }
    }

    if ($needsCopy) {
        $destParent = Split-Path -Parent $destPath
        if (-not (Test-Path -LiteralPath $destParent)) {
            New-Item -ItemType Directory -Path $destParent -Force | Out-Null
        }

        Copy-Item -LiteralPath $sourcePath -Destination $destPath -Force
        $copiedCount++
    }
}

Write-Host "Staged $($fileNodes.Count) recipe items into $layoutDir ($copiedCount updated)."

# Ensure matching architecture framework dependencies are installed (best-effort)
$sdkRefs = $recipe.SelectNodes('//msb:ItemGroup/msb:ResolvedSDKReference', $nsManager)
foreach ($sdkRef in $sdkRefs) {
    $refArchNode = $sdkRef.SelectSingleNode('msb:Architecture', $nsManager)
    $appxLocNode = $sdkRef.SelectSingleNode('msb:AppxLocation', $nsManager)
    $identityNode = $sdkRef.SelectSingleNode('msb:FrameworkIdentity', $nsManager)
    if (-not $refArchNode -or -not $appxLocNode) { continue }
    if ($refArchNode.InnerText -ine $architecture) { continue }

    $appxPath = [System.Uri]::UnescapeDataString($appxLocNode.InnerText)
    if (-not (Test-Path -LiteralPath $appxPath)) { continue }

    $frameworkName = $null
    $minVersion = $null
    if ($identityNode -and $identityNode.InnerText -match 'Name\s*=\s*([^,]+),\s*MinVersion\s*=\s*([^,]+)') {
        $frameworkName = $Matches[1].Trim()
        $minVersion = [version]$Matches[2].Trim()
    }

    $isInstalled = $false
    if ($frameworkName -and $minVersion) {
        $installed = Get-AppxPackage -Name $frameworkName -ErrorAction SilentlyContinue |
            Where-Object { $_.Architecture -ieq $architecture -and ([version]$_.Version) -ge $minVersion }
        if ($installed) {
            $isInstalled = $true
        }
    }

    if (-not $isInstalled) {
        try {
            Write-Host "Installing framework dependency: $appxPath"
            Add-AppxPackage -Path $appxPath -ErrorAction Stop
        }
        catch {
            Write-Warning "Skipping framework dependency '$appxPath': $($_.Exception.Message)"
        }
    }
}

$existing = Get-AppxPackage -Name $packageName -ErrorAction SilentlyContinue | Select-Object -First 1
if ($existing -and $existing.IsDevelopmentMode) {
    $existingPath = $existing.InstallLocation.TrimEnd('\')
    if ($existingPath -ine $layoutDir) {
        Write-Host "Removing stale development registration: $($existing.PackageFullName) ($existingPath)"
        Remove-AppxPackage -Package $existing.PackageFullName -PreserveApplicationData
    }
}

$manifestPath = Join-Path $layoutDir 'AppxManifest.xml'
if (-not (Test-Path -LiteralPath $manifestPath)) {
    throw "Staged AppxManifest.xml not found at $manifestPath."
}

Add-AppxPackage -Register $manifestPath

$registered = Get-AppxPackage -Name $packageName -ErrorAction Stop | Select-Object -First 1
$registeredPath = $registered.InstallLocation.TrimEnd('\')
Write-Host "Registered: $($registered.PackageFamilyName) @ $registeredPath"

if ($registeredPath -ine $layoutDir) {
    throw "Registered InstallLocation '$registeredPath' does not match expected LayoutDir '$layoutDir'."
}
