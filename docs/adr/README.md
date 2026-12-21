# Architecture Decision Records (ADRs)

This directory captures short, point-in-time records of **cross-cutting, non-obvious, or hard-to-reverse architectural decisions** in Screenbox.

## Guidelines

- **Write after code settles (PR-time)**: ADRs are not an upfront design gate. Add one at the end of a PR when a decision introduces an invariant that future contributors or coding agents could otherwise accidentally undo.
- **Keep them short (~20–50 lines)**: Focus on *why* a choice was made and *what was rejected*. Living subsystem architecture belongs in `docs/*.md` (e.g., [`RECENT_MEDIA_TRACKING.md`](../RECENT_MEDIA_TRACKING.md), [`PROJECT_STRUCTURE.md`](../PROJECT_STRUCTURE.md)); always-loaded coding rules belong in `.github/copilot-instructions.md` and `.github/instructions/`.
- **Immutable once accepted**: Do not rewrite an accepted ADR to track later changes. Instead, create a new ADR and update the old one's status to `Superseded by ADR-XXXX`.

Use [`template.md`](template.md) for new records and number files sequentially (`NNNN-kebab-case-title.md`).

## Index

| ADR | Title | Status |
|---|---|---|
| [0001](0001-sqlite-persistence-and-cache-boundaries.md) | SQLite Persistence and Cache Boundaries | Accepted |
| [0002](0002-engine-agnostic-media-source-and-playback-boundary.md) | Engine-Agnostic Media Source and Playback Boundary | Accepted |
| [0003](0003-ui-dispatcher-and-libvlc-threading-boundary.md) | UI DispatcherQueue vs. LibVLC Native Callback Threading | Accepted |
| [0004](0004-canonical-media-viewmodel-and-container-wrappers.md) | Canonical MediaViewModel and Container Wrappers | Accepted |
| [0005](0005-viewmodel-purity-injectable-io-and-split-metadata-services.md) | ViewModel Purity, Injectable I/O, and Split Metadata Services | Accepted |
| [0006](0006-xbox-ten-foot-adaptive-ui-and-uwp-boundary.md) | Xbox Ten-Foot Adaptive UI and UWP Platform Boundary | Accepted |
| [0007](0007-strict-zero-system-picker-and-in-app-picker-messenger.md) | Strict Zero-System-Picker Invariant and In-App Picker Messenger | Accepted |
| [0008](0008-network-source-persistence-and-credential-vault.md) | Network Source Persistence and Credential Vault Boundary | Accepted |
