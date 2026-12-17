<#
.SYNOPSIS
    Updates font version metadata in UFO fontinfo.plist files.

.DESCRIPTION
    The Update-FontVersion.ps1 script updates the versionMajor, versionMinor,
    openTypeNameVersion, and copyright values in every fontinfo.plist file found
    recursively below the specified folder.

.PARAMETER Path
    Specifies the folder to search recursively for fontinfo.plist files.

    If the parameter is not specified, the script searches the assets/fonts
    folder in the repository.

.PARAMETER Version
    Specifies the font version to apply. The value must follow the YY.MM format,
    for example 26.03 or 26.11. The month must be between 01 and 12.

    If the parameter is not specified, the script generates a version based on
    the current date:

    Major = YY (last two digits of the year)
    Minor = MM (month)

.EXAMPLE
    PS> ./scripts/Update-FontVersion.ps1

    Updates all font metadata under assets/fonts using the current year and month.

.EXAMPLE
    PS> ./scripts/Update-FontVersion.ps1 -Path "D:\Screenbox\assets\fonts" -Version 26.12

    Updates all font metadata under the specified folder to version 26.12.

.EXAMPLE
    PS> ./scripts/Update-FontVersion.ps1 -WhatIf

    Shows the font files that would be updated without changing any files.

.NOTES
    The script is intended for UFO font packages that contain fontinfo.plist files.
#>

[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory = $false)]
    [ValidateNotNullOrEmpty()]
    [string]$Path,

    [Parameter(Mandatory = $false)]
    [Alias("V")]
    [ValidatePattern('^\d{2}\.(0[1-9]|1[0-2])$')]
    [string]$Version
)

function Update-PlistValue {
    param(
        [Parameter(Mandatory)]
        [string]$Content,

        [Parameter(Mandatory)]
        [string]$Pattern,

        [Parameter(Mandatory)]
        [string]$Replacement
    )

    return [regex]::Replace($Content, $Pattern, $Replacement)
}

if (-not $Path) {
    $repositoryPath = Split-Path -Parent $PSScriptRoot
    $Path = Join-Path $repositoryPath -ChildPath 'assets/fonts'
}

if (-not (Test-Path -LiteralPath $Path -PathType Container)) {
    throw "Input folder not found: $Path"
}

$Path = (Resolve-Path -LiteralPath $Path).Path

$files = Get-ChildItem -LiteralPath $Path -Filter 'fontinfo.plist' -Recurse -File |
    Sort-Object FullName -Unique

if (-not $files) {
    throw "No fontinfo.plist files found in the folder: $Path"
}

if (-not $Version) {
    $now = Get-Date
    $Version = "$($now.ToString('yy')).$($now.ToString('MM'))"
}

$major, $minor = $Version.Split('.')
$minor = [int]$minor

$currentYear = (Get-Date).Year
$copyright = "Copyright (c) 2023-$currentYear, Screenbox Project Authors."

$affectedCount = 0

foreach ($file in $files) {
    $originalContent = [System.IO.File]::ReadAllText($file.FullName)
    $content = $originalContent

    $content = Update-PlistValue `
        -Content $content `
        -Pattern '(?s)(<key>versionMajor</key>\s*<integer>)\s*\d*\s*(</integer>)' `
        -Replacement "`${1}$major`${2}"

    $content = Update-PlistValue `
        -Content $content `
        -Pattern '(?s)(<key>versionMinor</key>\s*<integer>)\s*\d*\s*(</integer>)' `
        -Replacement "`${1}$minor`${2}"

    $content = Update-PlistValue `
        -Content $content `
        -Pattern '(?s)(<key>copyright</key>\s*<string>).*?(</string>)' `
        -Replacement "`${1}$copyright`${2}"

    $content = Update-PlistValue `
        -Content $content `
        -Pattern '(?s)(<key>openTypeNameVersion</key>\s*<string>)[^<]*(</string>)' `
        -Replacement "`${1}Version $Version`${2}"

    $content = $content -replace "`r`n?", "`n"

    if ($content -eq $originalContent) {
        Write-Verbose "Already up to date: $($file.FullName)"
        continue
    }

    $affectedCount++

    if ($PSCmdlet.ShouldProcess($file.FullName, "Update font metadata to Version $Version")) {
        $utf8 = [System.Text.UTF8Encoding]::new($false)
        [System.IO.File]::WriteAllText($file.FullName, $content, $utf8)
        Write-Output "Updated $($file.FullName)"
    }
}

if ($WhatIfPreference) {
    Write-Output "Would update $affectedCount file(s) to Version $Version"
}
else {
    Write-Output "Updated $affectedCount file(s) to Version $Version"
}
