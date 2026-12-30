<#
.SYNOPSIS
    Generates a Microsoft Partner Center Store listings CSV (or import folder bundle)
    from localized STORE.md files and optional visual assets.

.DESCRIPTION
    The Export-StoreListings.ps1 script parses Screenbox/Strings/<locale>/STORE.md files,
    validates their structure and Partner Center character limits, and exports an official
    Partner Center Import CSV (UTF-8 with BOM).

    If visual assets (screenshots, Store logos, promotional images) exist under AssetsPath,
    the script generates a Partner Center "Import folder" layout containing both the CSV
    (with root-relative image paths) and the image files, and optionally zips it to ArchivePath.

    If a Partner Center exported template CSV is provided via -TemplateCsv (or found at
    <AssetsPath>/template.csv), the script preserves its exact Field/ID/Type rows and any
    unmanaged fields (such as existing image URLs or trailers) while updating text and local
    asset fields. Otherwise, it emits only the managed rows so Partner Center leaves all
    other fields (such as ReleaseNotes and existing images) untouched.

.PARAMETER StringsPath
    Path to the directory containing per-locale folders with STORE.md files.
    Defaults to Screenbox/Strings relative to the repository root.

.PARAMETER AssetsPath
    Optional path to a directory containing Store visual assets organized as
    default/<FieldName>.<ext> and optional <locale>/<FieldName>.<ext> overrides.
    Defaults to assets/store relative to the repository root.

.PARAMETER TemplateCsv
    Optional path to an exported Partner Center Store listings CSV to use as a schema
    and preservation template. If omitted and <AssetsPath>/template.csv exists, that file
    is used automatically.

.PARAMETER OutputPath
    Directory where the generated CSV (or store-listings folder) is written.
    Defaults to store-listings-out in the current directory.

.PARAMETER ArchivePath
    Optional path for a .zip archive created when visual assets are present (folder mode).
    The archive contains a single root folder named 'store-listings' ready for Partner Center's
    "Import folder" action.

.PARAMETER IncludeUntranslated
    Includes locales whose STORE.md content is identical to en-US. By default, untranslated
    locales are skipped.

.PARAMETER ValidateOnly
    Parses and validates all STORE.md files (and any visual assets) without writing output files.

.EXAMPLE
    PS> ./scripts/Export-StoreListings.ps1 -ValidateOnly

    Validates all localized STORE.md files and any Store visual assets.

.EXAMPLE
    PS> ./scripts/Export-StoreListings.ps1 -OutputPath ./out -ArchivePath ./out/store-listings.zip

    Generates store-listings.csv (or store-listings.zip if visual assets are present).
#>

[CmdletBinding()]
param (
    [Parameter(Mandatory = $false)]
    [string]$StringsPath,

    [Parameter(Mandatory = $false)]
    [string]$AssetsPath,

    [Parameter(Mandatory = $false)]
    [string]$TemplateCsv,

    [Parameter(Mandatory = $false)]
    [string]$OutputPath = 'store-listings-out',

    [Parameter(Mandatory = $false)]
    [string]$ArchivePath,

    [Parameter(Mandatory = $false)]
    [switch]$IncludeUntranslated,

    [Parameter(Mandatory = $false)]
    [switch]$ValidateOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryPath = Split-Path -Parent $PSScriptRoot
if (-not $StringsPath) {
    $StringsPath = Join-Path -Path $repositoryPath -ChildPath 'Screenbox/Strings'
}
if (-not $AssetsPath) {
    $AssetsPath = Join-Path -Path $repositoryPath -ChildPath 'assets/store'
}
if (-not $TemplateCsv) {
    $defaultTemplate = Join-Path -Path $AssetsPath -ChildPath 'template.csv'
    if (Test-Path -LiteralPath $defaultTemplate -PathType Leaf) {
        $TemplateCsv = $defaultTemplate
    }
}

# Partner Center character limits
$MaxDescriptionLength = 10000
$MaxShortDescriptionLength = 1000
$MaxFeatureLength = 200
$MaxFeatureCount = 20

# Maps repository locale folder names to Partner Center CSV locale codes.
# Locales not listed here default to their lowercase folder name (e.g. de-DE -> de-de).
$LocaleMap = @{
    'vi'      = 'vi-vn'
    'zh-Hans' = 'zh-cn'
    'zh-Hant' = 'zh-tw'
    'no-NO'   = 'nb-no'
    'sr-SP'   = 'sr-latn-rs'
}

# Built-in Partner Center CSV Field / ID / Type definitions (verified against Partner Center exports).
$BuiltInFields = [ordered]@{
    'Description'          = @{ Id = '2';   Type = 'Text' }
    'ShortDescription'     = @{ Id = '8';   Type = 'Text' }
    'StoreLogo720x1080'    = @{ Id = '600'; Type = 'Relative path (or URL to file in Partner Center)' }
    'StoreLogo1080x1080'   = @{ Id = '601'; Type = 'Relative path (or URL to file in Partner Center)' }
    'StoreLogo300x300'     = @{ Id = '602'; Type = 'Relative path (or URL to file in Partner Center)' }
    'PromoImage1920x1080'  = @{ Id = '606'; Type = 'Relative path (or URL to file in Partner Center)' }
    'PromoImage2400x1200'  = @{ Id = '607'; Type = 'Relative path (or URL to file in Partner Center)' }
    'OptionalPromo358x358' = @{ Id = '611'; Type = 'Relative path (or URL to file in Partner Center)' }
    'OptionalPromo1000x800'= @{ Id = '612'; Type = 'Relative path (or URL to file in Partner Center)' }
    'OptionalPromo414x180' = @{ Id = '613'; Type = 'Relative path (or URL to file in Partner Center)' }
}

for ($i = 1; $i -le 10; $i++) {
    $BuiltInFields["DesktopScreenshot$i"] = @{
        Id   = [string](99 + $i)
        Type = 'Relative path (or URL to file in Partner Center)'
    }
    $BuiltInFields["XboxScreenshot$i"] = @{
        Id   = [string](299 + $i)
        Type = 'Relative path (or URL to file in Partner Center)'
    }
}

for ($i = 1; $i -le $MaxFeatureCount; $i++) {
    $BuiltInFields["Feature$i"] = @{
        Id   = [string](699 + $i)
        Type = 'Text'
    }
}

$SupportedImageExtensions = @('.png', '.jpg', '.jpeg')

function Resolve-PartnerCenterLocale {
    param ([string]$FolderLocale)

    if ($LocaleMap.ContainsKey($FolderLocale)) {
        return $LocaleMap[$FolderLocale]
    }

    return $FolderLocale.ToLowerInvariant()
}

function ConvertFrom-StoreMarkdown {
    param (
        [string]$FilePath,
        [string]$Locale
    )

    $rawContent = [System.IO.File]::ReadAllText($FilePath, [System.Text.UTF8Encoding]::new($false))
    $normalized = $rawContent.TrimStart([char]0xFEFF) -replace "`r`n", "`n" -replace "`r", "`n"

    # Strip HTML comments
    $withoutComments = [regex]::Replace($normalized, '<!--[\s\S]*?-->', '')
    $lines = $withoutComments -split "`n"

    $title = $null
    $shortDescription = $null
    $h3Index = 0
    $descriptionLines = [System.Collections.Generic.List[string]]::new()
    $features = [System.Collections.Generic.List[string]]::new()

    foreach ($line in $lines) {
        $trimmed = $line.Trim()

        if ($trimmed -match '^##\s+(.+)$' -and $null -eq $title) {
            $title = $Matches[1].Trim()
            continue
        }

        if ($trimmed -match '^###\s+(.+)$') {
            $h3Index++
            continue
        }

        if ($h3Index -eq 0) {
            if ($trimmed -match '^\*\*(.+)\*\*$') {
                $shortDescription = $Matches[1].Trim()
            }
            continue
        }

        if ($h3Index -eq 1) {
            $descriptionLines.Add($trimmed)
            continue
        }

        if ($h3Index -eq 2) {
            if ($trimmed -match '^[-*]\s+(.+)$') {
                $features.Add($Matches[1].Trim())
            }
            continue
        }
    }

    # Collapse description lines into paragraphs separated by a single blank line
    $paragraphs = [System.Collections.Generic.List[string]]::new()
    $currentParagraph = [System.Collections.Generic.List[string]]::new()
    foreach ($descLine in $descriptionLines) {
        if ([string]::IsNullOrWhiteSpace($descLine)) {
            if ($currentParagraph.Count -gt 0) {
                $paragraphs.Add(($currentParagraph -join ' '))
                $currentParagraph.Clear()
            }
        }
        else {
            $currentParagraph.Add($descLine)
        }
    }
    if ($currentParagraph.Count -gt 0) {
        $paragraphs.Add(($currentParagraph -join ' '))
    }

    $description = $paragraphs -join "`n`n"

    return [PSCustomObject]@{
        Locale           = $Locale
        StoreLocale      = Resolve-PartnerCenterLocale -FolderLocale $Locale
        FilePath         = $FilePath
        RawNormalized    = $normalized.Trim()
        Title            = $title
        ShortDescription = $shortDescription
        Description      = $description
        Features         = @($features)
        SectionCount     = $h3Index
    }
}

function Format-CsvField {
    param ([AllowNull()][string]$Value)

    if ($null -eq $Value) {
        return ''
    }

    if ($Value.Contains('"') -or $Value.Contains(',') -or $Value.Contains("`n") -or $Value.Contains("`r")) {
        return '"' + ($Value -replace '"', '""') + '"'
    }

    return $Value
}

function Write-PartnerCenterCsv {
    param (
        [string]$Path,
        [string[]]$Headers,
        [System.Collections.Generic.List[hashtable]]$Rows
    )

    $sb = [System.Text.StringBuilder]::new()
    [void]$sb.AppendLine(($Headers | ForEach-Object { Format-CsvField $_ }) -join ',')

    foreach ($row in $Rows) {
        $values = foreach ($h in $Headers) {
            if ($row.ContainsKey($h)) {
                Format-CsvField $row[$h]
            }
            else {
                ''
            }
        }
        [void]$sb.AppendLine(($values -join ','))
    }

    # Partner Center expects UTF-8 (with BOM for Excel compatibility)
    $utf8Bom = [System.Text.UTF8Encoding]::new($true)
    [System.IO.File]::WriteAllText($Path, $sb.ToString(), $utf8Bom)
}

function Get-StoreVisualAssets {
    param (
        [string]$RootAssetsPath,
        [System.Collections.Generic.List[string]]$ValidationErrors
    )

    $result = @{} # key: 'default' or Partner Center locale -> @{ FieldName = FileInfo }
    if (-not (Test-Path -LiteralPath $RootAssetsPath -PathType Container)) {
        return $result
    }

    $subDirs = Get-ChildItem -LiteralPath $RootAssetsPath -Directory | Sort-Object Name
    foreach ($dir in $subDirs) {
        $targetKey = if ($dir.Name -ieq 'default') { 'default' } else { Resolve-PartnerCenterLocale -FolderLocale $dir.Name }
        $files = Get-ChildItem -LiteralPath $dir.FullName -File | Sort-Object Name

        foreach ($file in $files) {
            if ($file.Name -ieq 'README.md' -or $file.Name.StartsWith('.')) {
                continue
            }

            $ext = $file.Extension.ToLowerInvariant()
            if ($ext -notin $SupportedImageExtensions) {
                $ValidationErrors.Add("Visual asset '$($file.FullName)' has unsupported extension '$ext'. Supported: $($SupportedImageExtensions -join ', ').")
                continue
            }

            $fieldName = [System.IO.Path]::GetFileNameWithoutExtension($file.Name)
            if (-not $BuiltInFields.Contains($fieldName) -or $BuiltInFields[$fieldName].Type -ne 'Relative path (or URL to file in Partner Center)') {
                $ValidationErrors.Add("Visual asset '$($file.FullName)' does not match a known Partner Center image field name (e.g., DesktopScreenshot1, XboxScreenshot1, StoreLogo300x300, PromoImage1920x1080).")
                continue
            }

            if (-not $result.ContainsKey($targetKey)) {
                $result[$targetKey] = [ordered]@{}
            }
            $result[$targetKey][$fieldName] = $file
        }
    }

    return $result
}

# 1. Discover and parse all STORE.md files
if (-not (Test-Path -LiteralPath $StringsPath -PathType Container)) {
    throw "Strings directory not found: $StringsPath"
}

$storeFiles = Get-ChildItem -LiteralPath $StringsPath -Directory |
    Sort-Object Name |
    ForEach-Object {
        $candidate = Join-Path -Path $_.FullName -ChildPath 'STORE.md'
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            [PSCustomObject]@{ Locale = $_.Name; Path = $candidate }
        }
    }

if (-not $storeFiles -or $storeFiles.Count -eq 0) {
    throw "No STORE.md files found under $StringsPath."
}

$enEntry = $storeFiles | Where-Object { $_.Locale -ieq 'en-US' } | Select-Object -First 1
if (-not $enEntry) {
    throw "Required source file 'en-US/STORE.md' not found under $StringsPath."
}

$errors = [System.Collections.Generic.List[string]]::new()
$enParsed = ConvertFrom-StoreMarkdown -FilePath $enEntry.Path -Locale $enEntry.Locale

$allParsed = [System.Collections.Generic.List[object]]::new()
$seenStoreLocales = @{}

foreach ($entry in $storeFiles) {
    $parsed = if ($entry.Locale -ieq 'en-US') {
        $enParsed
    }
    else {
        ConvertFrom-StoreMarkdown -FilePath $entry.Path -Locale $entry.Locale
    }

    # Validate structure and limits for every STORE.md (even untranslated ones)
    if ([string]::IsNullOrWhiteSpace($parsed.Title)) {
        $errors.Add("[$($parsed.Locale)] Missing '## <Title>' heading in $($parsed.FilePath).")
    }
    if ([string]::IsNullOrWhiteSpace($parsed.ShortDescription)) {
        $errors.Add("[$($parsed.Locale)] Missing '**<ShortDescription>**' bold summary in $($parsed.FilePath).")
    }
    elseif ($parsed.ShortDescription.Length -gt $MaxShortDescriptionLength) {
        $errors.Add("[$($parsed.Locale)] ShortDescription exceeds $MaxShortDescriptionLength characters ($($parsed.ShortDescription.Length)).")
    }
    if ($parsed.SectionCount -lt 2) {
        $errors.Add("[$($parsed.Locale)] Expected 2 '###' sections (Description and Features), found $($parsed.SectionCount) in $($parsed.FilePath).")
    }
    if ([string]::IsNullOrWhiteSpace($parsed.Description)) {
        $errors.Add("[$($parsed.Locale)] Description section is empty in $($parsed.FilePath).")
    }
    elseif ($parsed.Description.Length -gt $MaxDescriptionLength) {
        $errors.Add("[$($parsed.Locale)] Description exceeds $MaxDescriptionLength characters ($($parsed.Description.Length)).")
    }
    if ($parsed.Features.Count -eq 0) {
        $errors.Add("[$($parsed.Locale)] Features section has no bullet items in $($parsed.FilePath).")
    }
    elseif ($parsed.Features.Count -gt $MaxFeatureCount) {
        $errors.Add("[$($parsed.Locale)] Features section has $($parsed.Features.Count) items (max $MaxFeatureCount).")
    }
    else {
        for ($i = 0; $i -lt $parsed.Features.Count; $i++) {
            $featLen = $parsed.Features[$i].Length
            if ($featLen -gt $MaxFeatureLength) {
                $errors.Add("[$($parsed.Locale)] Feature $($i + 1) exceeds $MaxFeatureLength characters ($featLen).")
            }
        }
    }

    if ($seenStoreLocales.ContainsKey($parsed.StoreLocale)) {
        $errors.Add("[$($parsed.Locale)] Maps to duplicate Partner Center locale '$($parsed.StoreLocale)' (already used by '$($seenStoreLocales[$parsed.StoreLocale])').")
    }
    else {
        $seenStoreLocales[$parsed.StoreLocale] = $parsed.Locale
    }

    $allParsed.Add($parsed)
}

# 2. Discover and validate optional visual assets
$visualAssets = Get-StoreVisualAssets -RootAssetsPath $AssetsPath -ValidationErrors $errors
$totalAssetCount = 0
foreach ($k in $visualAssets.Keys) {
    $totalAssetCount += $visualAssets[$k].Count
}

if ($errors.Count -gt 0) {
    foreach ($err in $errors) {
        Write-Error $err -ErrorAction Continue
    }
    throw "Store listing validation failed with $($errors.Count) error(s)."
}

# 3. Filter locales (skip untranslated copies unless -IncludeUntranslated is set)
$includedListings = [System.Collections.Generic.List[object]]::new()
$skippedLocales = [System.Collections.Generic.List[string]]::new()

# Put en-US first, then remaining locales alphabetically by Partner Center locale
$includedListings.Add($enParsed)
foreach ($parsed in ($allParsed | Where-Object { $_.Locale -ine 'en-US' } | Sort-Object StoreLocale)) {
    if (-not $IncludeUntranslated -and $parsed.RawNormalized -ceq $enParsed.RawNormalized) {
        $skippedLocales.Add($parsed.Locale)
        continue
    }
    $includedListings.Add($parsed)
}

Write-Host "Validated $($allParsed.Count) STORE.md files: $($includedListings.Count) translated locales included, $($skippedLocales.Count) untranslated skipped."
if ($skippedLocales.Count -gt 0) {
    Write-Host "Skipped untranslated locales: $($skippedLocales -join ', ')"
}
if ($totalAssetCount -gt 0) {
    Write-Host "Found $totalAssetCount visual asset(s) under $AssetsPath."
}

if ($ValidateOnly) {
    Write-Host "Validation succeeded."
    return
}

# 4. Build CSV rows and headers
$hasVisualAssets = $totalAssetCount -gt 0
$bundleRootName = 'store-listings'

$targetDir = if ($hasVisualAssets) {
    Join-Path -Path $OutputPath -ChildPath $bundleRootName
}
else {
    $OutputPath
}

if (Test-Path -LiteralPath $targetDir) {
    Remove-Item -LiteralPath $targetDir -Recurse -Force
}
New-Item -ItemType Directory -Path $targetDir -Force | Out-Null

# Copy visual assets into <targetDir>/images/<locale-or-default>/<filename>
# Partner Center requires paths to include the root folder name (e.g., store-listings/images/default/DesktopScreenshot1.png)
$assetFieldValues = @{} # fieldName -> @{ colName = relativePath }
if ($hasVisualAssets) {
    foreach ($colKey in $visualAssets.Keys) {
        $destAssetDir = Join-Path -Path $targetDir -ChildPath (Join-Path -Path 'images' -ChildPath $colKey)
        New-Item -ItemType Directory -Path $destAssetDir -Force | Out-Null

        foreach ($fieldName in $visualAssets[$colKey].Keys) {
            $srcFile = $visualAssets[$colKey][$fieldName]
            Copy-Item -LiteralPath $srcFile.FullName -Destination (Join-Path -Path $destAssetDir -ChildPath $srcFile.Name) -Force
            $relativePath = "$bundleRootName/images/$colKey/$($srcFile.Name)"

            if (-not $assetFieldValues.ContainsKey($fieldName)) {
                $assetFieldValues[$fieldName] = @{}
            }
            $assetFieldValues[$fieldName][$colKey] = $relativePath
        }
    }
}

$listingByStoreLocale = @{}
$maxFeaturesUsed = 0
foreach ($listing in $includedListings) {
    $listingByStoreLocale[$listing.StoreLocale] = $listing
    if ($listing.Features.Count -gt $maxFeaturesUsed) {
        $maxFeaturesUsed = $listing.Features.Count
    }
}

$headers = [System.Collections.Generic.List[string]]::new()
$rows = [System.Collections.Generic.List[hashtable]]::new()

if ($TemplateCsv) {
    if (-not (Test-Path -LiteralPath $TemplateCsv -PathType Leaf)) {
        throw "Template CSV not found: $TemplateCsv"
    }

    Write-Host "Using Partner Center template CSV: $TemplateCsv"
    $templateData = Import-Csv -LiteralPath $TemplateCsv
    if (-not $templateData -or $templateData.Count -eq 0) {
        throw "Template CSV is empty: $TemplateCsv"
    }

    $templateHeaders = @($templateData[0].PSObject.Properties.Name)
    foreach ($h in $templateHeaders) {
        $headers.Add($h)
    }

    # Add any newly translated locale columns not yet in the template
    foreach ($listing in $includedListings) {
        if ($listing.StoreLocale -notin $headers) {
            $headers.Add($listing.StoreLocale)
        }
    }
    foreach ($colKey in $visualAssets.Keys) {
        if ($colKey -notin $headers) {
            $headers.Add($colKey)
        }
    }

    foreach ($tplRow in $templateData) {
        $rowHash = @{}
        foreach ($h in $headers) {
            if ($tplRow.PSObject.Properties.Match($h).Count -gt 0) {
                $rowHash[$h] = [string]$tplRow.$h
            }
            else {
                $rowHash[$h] = ''
            }
        }

        $fieldName = $rowHash[$templateHeaders[0]]
        if ($fieldName -eq 'Description') {
            foreach ($loc in $listingByStoreLocale.Keys) {
                $rowHash[$loc] = $listingByStoreLocale[$loc].Description
            }
        }
        elseif ($fieldName -eq 'ShortDescription') {
            foreach ($loc in $listingByStoreLocale.Keys) {
                $rowHash[$loc] = $listingByStoreLocale[$loc].ShortDescription
            }
        }
        elseif ($fieldName -match '^Feature(\d+)$') {
            $featIdx = [int]$Matches[1] - 1
            foreach ($loc in $listingByStoreLocale.Keys) {
                $feats = $listingByStoreLocale[$loc].Features
                $rowHash[$loc] = if ($featIdx -lt $feats.Count) { $feats[$featIdx] } else { '' }
            }
        }
        elseif ($assetFieldValues.ContainsKey($fieldName)) {
            foreach ($colKey in $assetFieldValues[$fieldName].Keys) {
                $rowHash[$colKey] = $assetFieldValues[$fieldName][$colKey]
            }
        }

        $rows.Add($rowHash)
    }
}
else {
    # Standard Partner Center schema with only managed rows (unlisted rows are preserved by Partner Center)
    $headers.Add('Field')
    $headers.Add('ID')
    $headers.Add('Type (Type)')
    $headers.Add('default')
    foreach ($listing in $includedListings) {
        $headers.Add($listing.StoreLocale)
    }
    foreach ($colKey in ($visualAssets.Keys | Sort-Object)) {
        if ($colKey -notin $headers) {
            $headers.Add($colKey)
        }
    }

    # Description
    $descRow = @{
        'Field'       = 'Description'
        'ID'          = $BuiltInFields['Description'].Id
        'Type (Type)' = $BuiltInFields['Description'].Type
        'default'     = ''
    }
    foreach ($listing in $includedListings) {
        $descRow[$listing.StoreLocale] = $listing.Description
    }
    $rows.Add($descRow)

    # ShortDescription
    $shortRow = @{
        'Field'       = 'ShortDescription'
        'ID'          = $BuiltInFields['ShortDescription'].Id
        'Type (Type)' = $BuiltInFields['ShortDescription'].Type
        'default'     = ''
    }
    foreach ($listing in $includedListings) {
        $shortRow[$listing.StoreLocale] = $listing.ShortDescription
    }
    $rows.Add($shortRow)

    # Visual asset rows (only emitted when assets exist under AssetsPath)
    foreach ($fieldName in ($BuiltInFields.Keys | Where-Object { $assetFieldValues.ContainsKey($_) })) {
        $assetRow = @{
            'Field'       = $fieldName
            'ID'          = $BuiltInFields[$fieldName].Id
            'Type (Type)' = $BuiltInFields[$fieldName].Type
            'default'     = ''
        }
        foreach ($colKey in $assetFieldValues[$fieldName].Keys) {
            $assetRow[$colKey] = $assetFieldValues[$fieldName][$colKey]
        }
        $rows.Add($assetRow)
    }

    # Feature1..FeatureN
    for ($i = 1; $i -le $maxFeaturesUsed; $i++) {
        $fieldName = "Feature$i"
        $featRow = @{
            'Field'       = $fieldName
            'ID'          = $BuiltInFields[$fieldName].Id
            'Type (Type)' = $BuiltInFields[$fieldName].Type
            'default'     = ''
        }
        foreach ($listing in $includedListings) {
            $featRow[$listing.StoreLocale] = if (($i - 1) -lt $listing.Features.Count) {
                $listing.Features[$i - 1]
            }
            else {
                ''
            }
        }
        $rows.Add($featRow)
    }
}

$csvPath = Join-Path -Path $targetDir -ChildPath 'store-listings.csv'
Write-PartnerCenterCsv -Path $csvPath -Headers @($headers) -Rows $rows

$mode = if ($hasVisualAssets) { 'folder' } else { 'csv' }
$finalArtifactPath = $csvPath

if ($hasVisualAssets -and $ArchivePath) {
    $archiveDir = Split-Path -Parent $ArchivePath
    if ($archiveDir -and -not (Test-Path -LiteralPath $archiveDir)) {
        New-Item -ItemType Directory -Path $archiveDir -Force | Out-Null
    }
    if (Test-Path -LiteralPath $ArchivePath) {
        Remove-Item -LiteralPath $ArchivePath -Force
    }
    Compress-Archive -Path $targetDir -DestinationPath $ArchivePath -Force
    $finalArtifactPath = $ArchivePath
}

Write-Host "Exported Partner Center Store listings ($mode mode) to: $finalArtifactPath"

# Emit GitHub Actions outputs if running in CI
if ($env:GITHUB_OUTPUT) {
    "mode=$mode" | Out-File -FilePath $env:GITHUB_OUTPUT -Encoding utf8 -Append
    "artifact_path=$finalArtifactPath" | Out-File -FilePath $env:GITHUB_OUTPUT -Encoding utf8 -Append
    "locale_count=$($includedListings.Count)" | Out-File -FilePath $env:GITHUB_OUTPUT -Encoding utf8 -Append
    "skipped_count=$($skippedLocales.Count)" | Out-File -FilePath $env:GITHUB_OUTPUT -Encoding utf8 -Append
    "asset_count=$totalAssetCount" | Out-File -FilePath $env:GITHUB_OUTPUT -Encoding utf8 -Append
    "included_locales=$(($includedListings | ForEach-Object { $_.StoreLocale }) -join ', ')" | Out-File -FilePath $env:GITHUB_OUTPUT -Encoding utf8 -Append
    "skipped_locales=$($skippedLocales -join ', ')" | Out-File -FilePath $env:GITHUB_OUTPUT -Encoding utf8 -Append
}
