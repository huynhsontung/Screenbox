# ADR-0008: Network Source Persistence and Credential Vault Boundary

- **Status**: Accepted
- **Date**: 2026-12-21
- **Related**: [ADR-0001](0001-sqlite-persistence-and-cache-boundaries.md), [ADR-0002](0002-engine-agnostic-media-source-and-playback-boundary.md), [`docs/xbox-ux-audit-and-proposal.md`](../xbox-ux-audit-and-proposal.md)

## Context

Because Xbox consoles lack local PC media libraries, users rely on saved/pinned SMB, HTTP(S), FTP, and WebDAV shares alongside UPnP/mDNS discovery. [ADR-0001](0001-sqlite-persistence-and-cache-boundaries.md) requires any new `DatabaseService` table to declare whether it is rebuildable cache or durable user data, and user-entered share passwords must never leak into SQLite files, backups, sanitized URIs, or diagnostic logs.

## Decision

1. **Classify `network_sources` as durable user data**: Add `network_sources` (`CurrentDurableSchemaVersion = 2` in `DatabaseService.Schema.cs` and `DatabaseService.NetworkSources.cs`) alongside `playlists` and `playlist_items` as durable user data. Preserve [ADR-0001](0001-sqlite-persistence-and-cache-boundaries.md) unchanged: `library_folders`, `media_records`, `playback_progress`, and `recent_entries` remain rebuildable caches.
2. **Non-destructive versioning & salvage**: Upgrade v1 databases non-destructively (`CREATE TABLE IF NOT EXISTS` + `PRAGMA user_version = 2`), preserve `network_sources` across cache table drift, and quarantine/salvage readable rows via `TrySalvageNetworkSources` and `RestoreNetworkSources` on `SQLITE_CORRUPT`/`SQLITE_NOTADB`.
3. **Zero secrets in SQLite or URIs**: `network_sources` stores metadata only (`id`, `name`, `protocol`, `host`, `share_or_path`, `port`, `username`, `is_pinned`, `last_accessed`) with zero password/secret columns. Passwords live solely in `ICredentialVaultService` (`CredentialVaultService`, backed by `PasswordVault` with `"Screenbox.NetworkSource/"` prefix), `NetworkSource.ToSanitizedUri()` never embeds credentials, and `VlcNetworkBrowserBackend` passes credentials only as transient per-request VLC media options or HTTP `Authorization` headers without logging secrets.

## Alternatives Considered

- **Storing network sources in `ApplicationData` JSON**: Rejected because it fragments durable user-data backups and loses transactional SQLite schema versioning and salvage recovery.
- **Storing encrypted/plaintext passwords in SQLite**: Rejected to eliminate secret exposure in `.corrupt` quarantine backups or unencrypted local DB files.

## Consequences

- **Positive**: Saved/pinned network shares survive schema migrations, cache resets, and partial DB corruption without exposing user credentials.
- **Tradeoffs / Guardrails**: Any future `DatabaseService` migration or recovery code must preserve `network_sources` alongside `playlists`/`playlist_items` and must never add password/token columns to SQLite or log credentials.
