# Round four plan

Boards on the design canvas: 24 (media names), 25 (clipping), 26 (Find match), 27 (selection bar and empty states).
Names in tests and boards are invented ("Lantern Hours", "Kestrel Road", "Harbour Lights").

## 2d. Clicking Videos or Music returns to the top

- `MainPage.xaml`: `ItemInvoked="NavView_ItemInvoked"` on `NavView`.
- `MainPage.xaml.cs`: when the invoked item's page is already shown, call `ReturnToTop()` on `VideosPage` or `MusicPage`,
  which scrolls the first vertically scrollable `ScrollViewer` to 0 (`ScrollHelper.ScrollToTop`), animated unless
  Windows animations are off.
- Folders, albums and artists open in the main frame, not inside the tab. When one of those is showing and Videos or
  Music is clicked, remove that section's saved navigation state and navigate, so it opens at the top of its first tab.
  This test (the content is not a section page) holds whichever order WinUI raises ItemInvoked and SelectionChanged in.
- Entering Videos or Music from Home or another section keeps today's behaviour: it restores where you were.
- Back after that returns to the folder or album, as File Explorer does.
- Checked live in QA 1.1.94: Videos re-click, folder then Videos, album then Music, Home then Videos (restores).
- Check: QA copy, open a folder, scroll, click Videos; same for Music's Songs tab.

## 2f. Empty states

- Strings: `EmptyQueueHeader` "The queue is empty", `EmptyQueueSubtext` "Anything you play or add will line up here.",
  `SearchNoResultsSubtext` "Check the spelling, or try part of a title, an artist or an album." Search title reuses
  `SearchNoResults` ("No results for "{0}"").
- `PlayQueueControl.xaml`: `ContentUnavailableView` with the queue glyph (`PlaylistMusicGlyph`), under the list so files
  can still be dropped on it, opened by `IsNullOrEmptyStateTrigger` on `Queue.Items`. Minimal layouts shrink the icon.
- `SearchResultPageViewModel.HasNoResults`; `SearchResultPage.xaml` shows the panel at the top, as an empty folder does.
- Tests: `SearchResultPageViewModelTests` (nothing found: true; an artist found: false).
- Failure cases: dropping files on the empty queue, the narrow queue pane in the player, Narrator (the panel announces
  itself as a status when it opens).

## 2g. The selection bar no longer shifts the grid

- `FolderViewPage.xaml`: the bar leaves row 1 and floats over the grid in row 2, bottom centre, inside
  `Common.FooterBottomPaddingMargin` plus 16 px, with the same surface, stroke, buttons and Esc. `ThemeShadow` with
  `Translation="0,0,32"`, as `SelectionBarControl` does.
- While choosing, the grid footer gets 76 px more (48 px bar + 16 px gap + 12 px) so the last row can scroll clear.
- Check: UI Automation bounding boxes of the first tile before and after Ctrl+click must match.
- Also measure Home's Recent and the play queue bars, which overlay their headers; fix only if they shift.

## 2c. Find match, and a pinned match scans never override

Core:
- `MetadataMatch` gains `MediaFormat Format = MediaFormat.Unknown` and `int? Episodes = null` (new enum
  `Unknown, TvSeries, Film, Ova, Ona, Special, Short`). AniList asks for `format episodes`; Jikan reads `type` and
  `episodes`; TMDB TV results are `TvSeries`.
- `IMetadataScrapeCoordinator`:
  - `Task<IReadOnlyList<FoundMatch>> FindMatchesAsync(string query, CancellationToken ct)`: every enabled provider in
    order, at most 8 results in all, nothing when online metadata is off or the query is blank.
    `record FoundMatch(MetadataMatch Match, string Provider)`.
  - `Task PinMatchAsync(string folderPath, FoundMatch found, CancellationToken ct)`: `provider_pin = "provider:id"`,
    the scrape cache row for that match, and its poster through `IArtworkService.SetScrapedPosterAsync`, which keeps a
    poster the user chose.
  - `Task UnpinAsync(string folderPath)`.
  - `ScrapeFolderCoreAsync`: a pinned folder never reaches a provider, even on a library refresh.
- `IDatabaseService.SetFolderProviderPinAsync(string path, string? pin)` (upsert of that one column).
- Tests: pinned folder is skipped by `ScrapeLibraryAsync`; `PinMatchAsync` writes pin, cache and poster; a pinned folder
  with the user's own poster keeps it; `FindMatchesAsync` caps at 8 and returns nothing when metadata is off;
  `UnpinAsync` lets the next scan choose again; AniList and Jikan parse format and episodes.

View:
- Folder menu: "Find match" under "Edit folder", for video library folders.
- `FindMatchDialog` (ContentDialog): title "Find match", "For the folder {name}", search box filled with the folder's
  search name, Search button, source line "Searching {sources}, the sources ticked in Settings. Only what you type is
  sent.", radio list (poster 48 x 68, title, "format · year · N episodes · source", "Current" tag in words),
  "Use this match" (primary, disabled until one is chosen) and Cancel. States: metadata off (message and Open Settings),
  searching (progress ring, status), no matches, pinned (Let scans choose again).
- Failure cases: no network (empty result reads as no matches, never a crash), dialog already open, metadata off,
  a folder with the user's own poster, very long titles (trim, tooltip).

## 3. Mini player card on hover

Find the cause in `PlayerPage.xaml` (`RestorePlayerButton` covers column 0, rows 0 to 2, with a subtle fill on hover;
its chevron is rotated 180 degrees about its top left corner). Check rest, hover, pressed and focus for video and audio,
with and without artwork, before and after.

## 4. Clipping

Feasibility first (board 25), then build if feasible.
