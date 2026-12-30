# Microsoft Store Submission Workflow

Screenbox is published under an **Individual** Partner Center developer account. Because Microsoft restricts the Store Submission API (`msstore-cli`, `StoreBroker`, and direct Partner Center REST APIs) to **Company** accounts with a Microsoft Entra ID tenant, submissions cannot be created via API from GitHub Actions.

Instead, Screenbox automates localized Store listing generation using Partner Center's official **Import listings** feature (`.csv` or folder import), eliminating manual copy-pasting across all localized Store listings.

## How It Works

1. **Tag release (`cd.yml`)**: Pushing a `vX.Y.Z` tag builds the `.msixupload` Store package, drafts the GitHub Release, and runs the `store-listings` job.
2. **Localized metadata export (`scripts/Export-StoreListings.ps1`)**:
   - Parses `Screenbox/Strings/<locale>/STORE.md` (synced via Crowdin) for every locale.
   - Extracts `Description`, `ShortDescription`, and `Feature1`..`FeatureN`, validating structure and Partner Center character limits (`Description` <= 10,000, `ShortDescription` <= 1,000, each `Feature` <= 200, max 20 features).
   - Maps Screenbox locale folder names to Partner Center locale codes (e.g., `vi` -> `vi-vn`, `zh-Hans` -> `zh-cn`, `zh-Hant` -> `zh-tw`, `no-NO` -> `nb-no`, `sr-SP` -> `sr-latn-rs`).
   - Skips locales whose `STORE.md` is untranslated (identical to `en-US/STORE.md`).
   - Omits `ReleaseNotes` and `Title` so Partner Center leaves *What's new in this version* for manual entry and continues using localized `DisplayName` from `ManifestResources.resw`.
   - Uploads the resulting `store-listings.csv` (or `store-listings.zip` when visual assets are present) as a `store-listings` workflow artifact alongside `.msixupload`.
3. **PR validation (`validate-store-listings.yml`)**: Any PR touching `Screenbox/Strings/*/STORE.md`, `assets/store/**`, or `scripts/Export-StoreListings.ps1` runs `./scripts/Export-StoreListings.ps1 -ValidateOnly` to catch broken Crowdin formatting or character-limit violations early.

## Importing Into Partner Center

1. Open the completed **Continuous Delivery** workflow run on GitHub and download:
   - The `.msixupload` package artifact
   - The `store-listings` artifact (`store-listings.csv` or `store-listings.zip`)
2. In Partner Center, open **Screenbox**, click **Update** (create a new submission), and upload the `.msixupload` package.
3. On the submission overview page, select **Import listings**:
   - **Text-only (`store-listings.csv`)**: Choose **Import .csv** and select `store-listings.csv`. Existing screenshots, icons, tiles, and promotional images in Partner Center remain untouched.
   - **With visual assets (`store-listings.zip`)**: Extract `store-listings.zip`, choose **Import folder**, and select the extracted `store-listings` folder.
4. Enter *What's new in this version* (`ReleaseNotes`), review the draft submission, and click **Submit to the Store**.

## Optional: Managing Visual Assets in the Repository

To bundle screenshots, Store logos, or promotional images automatically, place `.png` or `.jpg` files under `assets/store/` using Partner Center's exact field names:

```text
assets/store/
  default/
    DesktopScreenshot1.png
    DesktopScreenshot2.png
    XboxScreenshot1.png
    StoreLogo300x300.png
    StoreLogo720x1080.png
    StoreLogo1080x1080.png
    PromoImage1920x1080.png
    PromoImage2400x1200.png
  ja-JP/
    DesktopScreenshot1.png   # Optional per-locale override
```

When images are present under `assets/store/`, `Export-StoreListings.ps1` automatically switches to **folder mode**, copies the images into `store-listings/images/...`, populates the root-prefixed relative paths required by Partner Center, and packages `store-listings.zip`.

## Optional: Using a Partner Center Template CSV

If your Store listing includes trailers or you want to guarantee exact preservation of your current Partner Center schema and asset URLs:

1. In Partner Center, open **Export listings** and download your current CSV.
2. Save it as `assets/store/template.csv` (or pass `-TemplateCsv <path>` locally).
3. `Export-StoreListings.ps1` will automatically load `assets/store/template.csv`, preserve all unmanaged rows (including trailers and existing Partner Center URLs), and update only the localized text and any local visual assets.

## Product Name & Reserved Names Caveat

`Export-StoreListings.ps1` intentionally omits the `Title` row from the generated CSV:

- Partner Center requires every localized `<Properties><DisplayName>` in the `.msixupload` package (`ms-resource:ManifestResources/FriendlyAppDisplayName`, set by `scripts/Update-AppxManifest.ps1`) to match a **reserved app name** in Partner Center (**Product management → Manage app names**).
- For any language packaged in the `.msixupload`, Partner Center automatically resolves the Store listing's **Product name** from the package's `DisplayName`, and omitting `Title` from the CSV leaves that selection untouched.
- The `## <Title>` heading in `STORE.md` is validated for Markdown structure but is **not** written to the CSV `Title` column (preventing import failures from unreserved Crowdin edits).

### Flow When a Localized App Name Changes

If `FriendlyAppDisplayName` changes in any `ManifestResources.resw` (for example, via a Crowdin update):

1. Reserve the new localized name in Partner Center under **Product management → Manage app names → Reserve more names** (otherwise Partner Center will reject the `.msixupload` during package validation).
2. Upload the `.msixupload` to the new submission and import `store-listings.csv` (or `store-listings.zip`).
3. On that language's Store listing page in Partner Center, verify that the **Product name** dropdown is set to the newly reserved name.
4. After the update is published, optionally delete the old reserved name under **Manage app names**.

## Running Locally

```powershell
# Validate all localized STORE.md files and any assets/store/ images
./scripts/Export-StoreListings.ps1 -ValidateOnly

# Export store-listings.csv (or store-listings.zip when assets/store/ contains images)
./scripts/Export-StoreListings.ps1 -OutputPath ./store-listings-out -ArchivePath ./store-listings-out/store-listings.zip
```
