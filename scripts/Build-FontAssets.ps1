<#
.SYNOPSIS
    Converts UFO font packages to TrueType (.ttf) fonts using FontForge.

.DESCRIPTION
    The Build-FontAssets.ps1 script invokes assets/fonts/fontforge-ufo-to-ttf.pe
    to convert UFO packages below the specified source folder to .ttf files.

.PARAMETER SourcePath
    Specifies the folder to search recursively for UFO packages.

    If the parameter is not specified, the script searches assets/fonts in the
    repository.

.PARAMETER DestinationPath
    Specifies the directory that receives the generated .ttf files.

    If the parameter is not specified, generated files remain beside their UFO
    packages.

.EXAMPLE
    PS> ./scripts/Build-FontAssets.ps1

    Converts all UFO packages under assets/fonts.

.EXAMPLE
    PS> ./scripts/Build-FontAssets.ps1 -DestinationPath "D:\Screenbox\Screenbox\Assets\Fonts"

    Converts all UFO packages under assets/fonts and moves the generated fonts
    to Screenbox/Assets/Fonts.

.EXAMPLE
    PS> ./scripts/Build-FontAssets.ps1 -SourcePath "D:\Screenbox\assets\fonts" -DestinationPath "D:\Screenbox\Screenbox\Assets\Fonts"

    Searches the specified folder and moves the generated fonts to the destination.

.NOTES
    FontForge must be installed and included in the PATH environment variable.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [ValidateNotNullOrEmpty()]
    [string]$SourcePath,

    [Parameter(Mandatory = $false)]
    [ValidateNotNullOrEmpty()]
    [string]$DestinationPath
)

$repositoryPath = Split-Path -Parent $PSScriptRoot

$fontsPath = if ($SourcePath) {
    (Resolve-Path -LiteralPath $SourcePath -ErrorAction Stop).Path
}
else {
    Join-Path -Path $repositoryPath -ChildPath "assets/fonts"
}

$scriptPath = Join-Path -Path $repositoryPath -ChildPath "assets/fonts/fontforge-ufo-to-ttf.pe"

if (-not (Get-Command "fontforge" -ErrorAction SilentlyContinue)) {
    throw "Install the latest version of FontForge.`nAfter FontForge is installed, make sure that the location of the 'fontforge.exe' is included in the PATH environment variable."
}

if (-not (Test-Path -LiteralPath $scriptPath -PathType Leaf)) {
    throw "The FontForge script file was not found: $scriptPath"
}

if (-not (Test-Path -LiteralPath $fontsPath -PathType Container)) {
    throw "The source folder was not found: $fontsPath"
}

$ufoDirs = @(Get-ChildItem -LiteralPath $fontsPath -Filter '*.ufo' -Directory -Recurse -ErrorAction Stop |
    Select-Object -ExpandProperty FullName)

if (-not $ufoDirs) {
    throw "No UFO packages found in the source folder: $fontsPath"
}

Write-Output "Found $($ufoDirs.Count) UFO package(s):`n$($ufoDirs -join "`n")"

# Build argument list:
# -script <scriptFile> <ufo#1> <ufo#2> ...
$cmdArgs = @('-script', $scriptPath) + $ufoDirs
& "fontforge" @cmdArgs

if ($LASTEXITCODE -ne 0) {
    throw "FontForge failed with exit code $LASTEXITCODE."
}

if ($DestinationPath) {
    try {
        $ttfFiles = @(Get-ChildItem -LiteralPath $fontsPath -Filter '*.ttf' -File -Recurse -ErrorAction Stop |
            Select-Object -ExpandProperty FullName)

        if (-not $ttfFiles) {
            throw "No .ttf files found below the source folder: $fontsPath" 
        }

        Move-Item -LiteralPath $ttfFiles -Destination $DestinationPath -Force -ErrorAction Stop
        Write-Output "Moved $($ttfFiles.Count) font(s) to $DestinationPath."
    }
    catch {
        throw $_.Exception.Message
    }
}
