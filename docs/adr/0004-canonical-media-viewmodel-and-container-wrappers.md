# ADR-0004: Canonical MediaViewModel and Container Wrappers

- **Status**: Accepted
- **Date**: 2026-11-29 *(retroactive)*
- **Related**: PR #1185, PR #1186, PR #1162, [`docs/RECENT_MEDIA_TRACKING.md`](../RECENT_MEDIA_TRACKING.md)

## Context

Previously, inserting the same track multiple times into the play queue or a playlist relied on cloning `MediaViewModel` via a copy constructor (`new MediaViewModel(source)`). Cloned ViewModels caused stale metadata, broken reference identity, dictionary key collisions in `PlayQueueBufferManager`, and UI-specific active/playing state leaking onto canonical library items.

## Decision

1. **Canonical `MediaViewModel` with no copy constructor**: `MediaViewModel` represents a single canonical media entity and must not be cloned.
2. **Thin container wrappers per context**:
   - `QueueItemViewModel` (`IMediaContainer`, `IMediaPlaybackState`) owns per-slot play-queue identity, slot-level `IsMediaActive`/`IsPlaying`, and optional container `QueueOrigin`.
   - `PlaylistItemViewModel` (`IMediaContainer`) owns playlist-entry identity and intentionally omits `IMediaPlaybackState` so shared UI controls fall through to `Media.IsMediaActive`/`Media.IsPlaying`.
   - `RecentMediaItemViewModel` (`IMediaContainer`, `IMediaPlaybackState`) owns Home page card active/playing state independently of library views.
3. **Reference equality over synthetic IDs**: Container wrappers rely on object reference identity (no unused `Guid Id`), and `PlayQueueBufferManager` keys cached `IPlaybackItem`s by `QueueItemViewModel` slot rather than `MediaViewModel`.
4. **Shared UI contracts**: Shared controls and flyouts (`MediaListViewItem`, `MediaMenuFlyout`, `AddToPlaylistFlyoutBehavior`, `ThumbnailGridViewBehavior`) unwrap `IMediaContainer` for metadata and bind visual playback state to `IMediaPlaybackState`.

## Alternatives Considered

- **Keeping `MediaViewModel` cloning**: Simpler initial collections, but duplicates thumbnails/metadata state and breaks identity whenever the same media appears in multiple slots or pages.
- **Storing slot/card state directly on `MediaViewModel`**: Causes multiple cards or duplicate queue slots to display active/playing badges simultaneously.

## Consequences

- **Positive**: Supports duplicate tracks cleanly in queues and playlists, keeps metadata updates synchronized across views, and isolates per-surface playback badges.
- **Tradeoffs / Guardrails**: Do not reintroduce a `MediaViewModel` copy constructor; any new surface needing independent item identity or badge state should introduce a lightweight `IMediaContainer` wrapper.
