# GitHub instructions

- Use conventional commit format for clear and concise commit messages.
- Use conventional prefixes for pull request titles to summarize changes effectively.
- Reference relevant issues or user stories in the pull requests.
- When describing changes, include the context, motivation, and impact of the changes. Do not just list the changes made.
- **Architecture Decision Records (ADRs)**: Consult [`docs/adr/README.md`](../docs/adr/README.md) before changing core architectural boundaries. If a PR introduces a new hard-to-reverse architectural invariant or conflicts with an existing ADR, prompt the developer to draft or supersede an ADR using [`docs/adr/template.md`](../docs/adr/template.md).
- **GitHub CLI (`gh`) on Windows**: When creating or updating pull requests, issues, or releases via `gh` CLI, **always pass `--body-file` (or `-F`)** pointing to a markdown file instead of inline `--body` / `-b`. Inline markdown strings in Windows shells frequently suffer from broken quoting, mangled newlines, and character escape artifacts.

## Build and test

- **Always use MSBuild from Visual Studio 2026 (version 18)** for restoring and compiling projects. **NEVER use `dotnet build`**, as UWP and WinRT tooling requires Visual Studio 2026 MSBuild.
- MSBuild can be located via `vswhere` (`& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -version "[18.0,19.0)" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) or standard path (`"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe"`).
- Restore the solution: `msbuild Screenbox.slnx -t:restore -p:Platform=x64 -p:Configuration=Debug`
- Build `Screenbox.Core`: `msbuild Screenbox.Core/Screenbox.Core.csproj /t:Build /p:Configuration=Debug /p:Platform=x64 /m`
- Restore the app project before building it if needed: `msbuild Screenbox/Screenbox.csproj /p:Configuration=Debug /p:Platform=x64 /t:Restore /m`
- Build the app project: `msbuild Screenbox/Screenbox.csproj /p:Configuration=Debug /p:Platform=x64 /t:Build /m`
- Run the full automated test suite: `dotnet run --project Screenbox.Core.Tests/Screenbox.Core.Tests.csproj`

## Persistence boundaries

See [`docs/adr/0001-sqlite-persistence-and-cache-boundaries.md`](../docs/adr/0001-sqlite-persistence-and-cache-boundaries.md) for rationale.

- Treat `library_folders`, `media_records`, `playback_progress`, and `recent_entries` as rebuildable cache data.
- Treat `playlists`, `playlist_items`, `folder_metadata`, `watch_state`, `folder_categories`, `folder_category_members`, `music_folder_categories`, `music_folder_category_members`, and `show_track_defaults` as durable user data and preserve them during schema changes or recovery work.
- `folder_metadata` holds custom folder titles and manual poster choices. Nothing can reconstruct them: the folders themselves carry no record of the user's edit, so a dropped row is permanent data loss, not a cache miss that the next library scan repairs.
- Prefer per-table recovery or migration over recreating the whole database file when durable data is involved.
- **What protects `folder_metadata`** (and `watch_state`, `folder_categories`, `folder_category_members`, `music_folder_categories`, `music_folder_category_members`, `show_track_defaults`): `EnsureDurableTable` migrates each table rather than dropping it. Missing columns are added with `ALTER TABLE ... ADD COLUMN`; drift that cannot be expressed additively rebuilds the table by copying the existing rows across. Add columns by extending the table's column list (for example `FolderMetadataColumns`), which drives both the CREATE and the ALTER statements. Never register the table with `EnsureReplaceableTable`. Playlists go through `EnsureDurableSchema`, which never drops them.
- **What does not protect it**: on true corruption (`SQLITE_CORRUPT` or `SQLITE_NOTADB`) during init, `RecoverCorruptDatabaseAsync` salvages the playlists, keeps the damaged file as `screenbox.db.corrupt` and creates a new one. `folder_metadata` and the other durable tables are not salvaged: they start empty and survive only in the kept file. There is no backup or export today.
- For library cache refreshes, prefer replacing the cached rows for the affected media type over incremental stale-record cleanup logic unless there is a clear performance need.
- `folder_metadata` is the exception to the line above: its rows are keyed on absolute path and nothing rebuilds them, so they are evicted explicitly. `IArtworkService.PruneOrphanedArtworkAsync` runs after a video library cache write and removes rows (and their artwork files) only for folders that have disappeared from beneath a library root that is currently readable. Paths outside every scanned root, and paths under an offline drive or network share, are deliberately kept.
