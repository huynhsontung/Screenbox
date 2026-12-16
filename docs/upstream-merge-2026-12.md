# Upstream merge, December 2026

Every upstream commit between our fork point (817fc21a) and upstream's main at 872c85e1, 71 in all, merged in four
chunks on the `merge/upstream-2026-12` branch. **Take** means merged as upstream wrote it. **Adapt** means merged
with a change, given in the reason. **Skip** means left out. A flag marks a commit that touches one of our own
features.

| # | Commit | Upstream change | Verdict | Our feature touched | Reason |
|---|--------|-----------------|---------|---------------------|--------|
| 1 | 6980a24f | Shared item menu (MediaMenuFlyout) | Take | Flag: item menus | Our Mark as watched item moved into the shared menu. |
| 2 | f969cb7f | Native AOT build clean-up | Adapt | Flag: Discord helper, release build | Kept `scripts/update-manifest.ps1`, which our release build uses, and the Discord helper's build settings. |
| 3 | 3a6d6c4d | Album, artist and playlist menus | Take | | |
| 4 | cb1bbf35 | Notification handling | Take | Flag: notifications | Our notifications now go through the new notification message. |
| 5 | da984f5d | Track picker control | Adapt | Flag: subtitle size, show track defaults | Our subtitle size slider and show defaults moved into the new control. |
| 6 | c29fea77 | Play and pause badge on Windows 10 | Take | | |
| 7 | 08f106fe | Missing using | Take | | |
| 8 | 52321000 | Menus on search results | Take | | |
| 9 | 858d053f | Minimum Windows build lowered to 18362 | Take | | Release build passes. |
| 10 | 5bcb0d61 | Add to playlist from the player | Take | | |
| 11 | f498de2f | Swipe gestures for tracks and chapters | Take | Flag: player controls | |
| 12 | dafece82 | Selection bar playlist button | Take | | |
| 13 | 5799c9b2 | Custom playback speed | Take | Flag: player controls | |
| 14 | ed5d2141 | Package display name fallback | Take | | |
| 15 | ea40b62c | CI cache | Take | | Actions are off on the fork. |
| 16 | eb8aba21 | Selection bar property rename | Take | | |
| 17 | fc21ccc7 | Known folder guards | Take | | |
| 18 | 46aadf6b | Translations | Take | | The app name stays Screenbox Enhanced. |
| 19 | 6870eb0f | No file paths in logs | Take | Flag: our log messages | Matches our own privacy rule. |
| 20 | 577294fb | Trackpad volume direction | Take | | |
| 21 | 33f79a3b | Speed button state | Take | | |
| 22 | 32bc598b | Play queue count and run time | Take | | |
| 23 | f74a9519 | Video swap chain fallback | Take | | |
| 24 | 6dae5886 | Genre filter for music | Take | | |
| 25 | 8b8400c4 | Badge for keyboard track skips | Take | | |
| 26 | 4d6c32cd | Frame capture fallback folder | Take | Flag: Settings page | |
| 27 | 5a318161 | CI workflows | Take | | Actions are off on the fork. |
| 28 | e46d004d | Package updates | Take | | Same versions we use. |
| 29 | 5336c3a9 | Faulty chapter data | Take | Flag: chapters | |
| 30 | 66b493c9 | Settings split into contexts | Adapt | Flag: every setting we added | Our 18 settings moved into upstream's contexts with their original keys, so saved settings carry over. |
| 31 | 5c163fd5 | Menu play state | Take | | |
| 32 | 61e6ed1c | Playlists in search | Take | | |
| 33 | 91eee344 | CI clean-up | Take | | |
| 34 | 523991c3 | Player shortcuts and icons | Take | Flag: player page | |
| 35 | b0f4f2b2 | Translations | Take | | |
| 36 | 39c486ea | CI size comparison | Take | | |
| 37 | e028b43c | Media sources and playback engine split | Adapt | Flag: subtitle size, Discord, watch state | Our code moved onto the new source and playback types. |
| 38 | 82de6403 | Next media list replaced | Take | | |
| 39 | 4d63df20 | Mini player reveal brush | Take | Flag: mini player | Basis for the mini player hover fix. |
| 40 | f5dcdc02 | Theme, language and resize settings | Adapt | Flag: Ultra dark, accent colour | Kept Ultra dark, and theme changes still apply without a restart. |
| 41 | 85450ac2 | Neighbouring files guard | Take | | |
| 42 | aed783a8 | Media details read on demand | Take | Flag: Home, folders | Our callers use the new metadata service. |
| 43 | bc3505b8 | Gesture hardening | Take | | |
| 44 | def0f1ca | Media list factory folded into playlists | Take | | |
| 45 | 5ba700a6 | Queue origin tracking | Take | | |
| 46 | ec09fd36 | .NET 11 | Adapt | | Stayed on .NET 10: only the .NET 10 SDK is installed. Kept ReswPlus 0.5.0, TUnit 1.75.0 and the earlier MSIX tools. |
| 47 | dcfce20a | Unused theme strings removed | Adapt | Flag: Settings page | Kept the Auto, Light, Dark and Ultra dark strings our Settings page uses. |
| 48 | 4e430d27 | Quoted VLC arguments | Take | | |
| 49 | 431e5bbb | Renamed to Screenbox Media Player | Skip | Flag: app name | The app is Screenbox Enhanced. |
| 50 | be307251 | Queue item view model | Take | Flag: play queue | |
| 51 | d2482610 | Playlist item view model | Take | | |
| 52 | 1e103818 | List sync order | Take | | |
| 53 | 1fe0a3d7 | CI for outside contributors | Take | | |
| 54 | 8aeb8dbb | Recent list rebuilt on a database table | Take | Flag: Home hero, Continue watching, Clear Recent | Our hero, Continue watching shelf and folder queueing sit on top of the new list. Clear Recent goes through the new coordinator. |
| 55 | 4513b513 | Central package versions | Adapt | | Versions pinned to the .NET 10 set above. |
| 56 | d843fc6b | LibVLC update | Take | | |
| 57 | cfc29d05 | XAML format check | Take | | |
| 58 | 3a711b3b | File, subtitle and thumbnail services | Take | Flag: show track defaults, Home, Discord, subtitle size | Our code now finds files through the files service. |
| 59 | 88613d7c | Playlist collages | Take | Flag: grid tiles | Kept our tile art and hover; took the hit testing change. |
| 60 | ae96f5c5 | Thumbnail service | Take | | |
| 61 | f08a3b65 | Translations | Take | | The app name stays Screenbox Enhanced. |
| 62 | 3e6b1282 | Windows API guards | Take | | |
| 63 | 87a940d9 | Playlists kept through schema changes and corruption | Take | Flag: durable tables | Merged with our per-table migration. A corrupt file is now kept as `screenbox.db.corrupt` rather than deleted; only playlists are copied back into the new file. |
| 64 | e31a3242 | Architecture decision records | Take | | |
| 65 | 9b1cb24f | Skip button state | Take | | |
| 66 | e3f23e28 | Side menu tooltips | Take | | |
| 67 | fee90780 | WinGet submission | Adapt | | Runs only on upstream's repository, so a fork release can never try to update upstream's WinGet package. |
| 68 | 5667d7ec | WinGet hardening | Take | | Same guard. |
| 69 | 6bb79cab | Cold start no longer paused | Take | | |
| 70 | f005a8dd | VLC dialogs on the UI thread | Take | Flag: dialog style | |
| 71 | 872c85e1 | VLC dialogs as messages | Adapt | Flag: dialog style | Our dialog style moved to the new question dialog. |

## How it was checked

- First merge: 1084 tests pass, upstream's own tests among them. Upstream's tree cannot be built here on its own because it needs
  the .NET 11 SDK, so its tests ran inside the merged tree.
- Debug and Release builds succeed, and a Release package builds with Native AOT.
- A QA copy ran the usability script's five tasks.
- Second merge: 1164 tests pass, also from a folder outside the repository as CI runs them. A Release test copy was
  checked by hand: theme colours and a live accent change, side menu, return to top, Back, mini player spacing, chapters,
  track list and clip marking.

## Second merge: upstream at e267e222 (15 December)

The 11 commits after 872c85e1, merged in one go on `merge/upstream-2026-12-15`.

| # | Commit | Upstream change | Verdict | Our feature touched | Reason |
|---|--------|-----------------|---------|---------------------|--------|
| 72 | dc61743e | Pages run behind the mini player | Take | Flag: Home hero, selection bar | Our 48 px top margin went with it, so pages no longer shift down when something plays. |
| 73 | c9b479ae | Gamepad helper | Take | | |
| 74 | d8cdf647 | Layout crash workarounds | Adapt | Flag: Ember theme | `App.xaml` now merges WinUI's resources instead of being them, so `EmberThemeResources` finds WinUI's brushes in the first merged dictionary. A test holds that order. The Sentry diagnostics are left out, as Sentry is. |
| 75 | 84571613 | Custom speed check | Take | Flag: player controls | |
| 76 | 4fd61e4c | Lists replaced whole | Adapt | Flag: show track defaults, Videos page | The track picker rebuilds when a list is replaced, and still marks the show's defaults. Videos keeps our header, which has no breadcrumbs. |
| 77 | 013c3ec8 | Package updates | Adapt | | Took LibVLC 3.0.24 and Community Toolkit 8.3. Kept the .NET 10 packages and TUnit 1.75.0, as in row 46. |
| 78 | 5e354543 | Side menu selection | Adapt | Flag: click Videos or Music for the top | A click navigates and a selection only sets the bold label. Our return to the top stays. |
| 79 | b526d044 | List padding and header styles | Adapt | Flag: every list page | Our layouts with upstream's new padding names. |
| 80 | aef7f77e | Library files released from memory | Take | | |
| 81 | a19d8d46 | Faster library lookup and queues | Adapt | Flag: episode order, media names | Opened folders are still put in episode order, and the library folder list used for names stays. |
| 82 | e267e222 | Faster list updates | Take | | |
