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
- Treat `playlists` and `playlist_items` as durable user data and preserve them during schema changes or recovery work.
- Prefer per-table recovery or migration over recreating the whole database file when playlist data is involved.
- For library cache refreshes, prefer replacing the cached rows for the affected media type over incremental stale-record cleanup logic unless there is a clear performance need.
