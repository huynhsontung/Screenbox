# ADR-0001: SQLite Persistence and Cache Boundaries

- **Status**: Accepted
- **Date**: 2026-11-29 *(retroactive)*
- **Related**: [`.github/copilot-instructions.md`](../../.github/copilot-instructions.md), PR #1168, PR #1189, PR #1203

## Context

Screenbox stores both rebuildable media library metadata and user-created playlists in the same SQLite database, alongside generated thumbnail collages on disk. Recreating the database file during schema changes or transient errors risks wiping user playlists, while incremental stale-record diffing during library refreshes adds fragile synchronization logic for little gain.

## Decision

1. **Separate rebuildable cache data from durable user data**:
   - **Rebuildable caches**: `library_folders`, `media_records`, `playback_progress`, `recent_entries`, and on-disk playlist collage images (`LocalCacheFolder\PlaylistThumbnails\<playlistId>.jpg`).
   - **Durable user data**: `playlists` and `playlist_items`.
2. **Non-destructive durable schema versioning & narrowed recovery**: Cache tables may be replaced per table on schema drift, while durable tables use non-destructive versioning (`CREATE TABLE IF NOT EXISTS` + `PRAGMA user_version`). Full-file recovery is narrowed strictly to true corruption (`SQLITE_CORRUPT` / `SQLITE_NOTADB`), attempting best-effort playlist salvage and quarantining the corrupt file (`screenbox.db.corrupt`) rather than wiping on transient locks or I/O errors.
3. **Full-type row replacement for library cache refreshes**: When refreshing cached library rows for a media type, replace the cached rows for that media type rather than maintaining incremental stale-record cleanup logic, unless profiling proves a specific performance bottleneck.
4. **Self-healing disk caches**: Playlist thumbnail collages are written atomically to `LocalCacheFolder` and automatically regenerated if missing or corrupt.

## Alternatives Considered

- **Recreating the SQLite file on schema mismatch**: Simple for caches, but unacceptable once durable user playlists live in the same database.
- **Incremental stale-record diffing on library rescans**: Increases edge-case bugs (renames, moves, interrupted scans) for tables that are cheap to replace cleanly by media type.

## Consequences

- **Positive**: User playlists survive schema migrations and cache recovery; library refresh logic stays simple and deterministic.
- **Tradeoffs / Guardrails**: Any new table added to `DatabaseService` must explicitly declare whether it is rebuildable cache or durable user data before introducing migration or recovery paths.
