# ADR-0005: ViewModel Purity, Injectable I/O, and Split Metadata Services

- **Status**: Accepted
- **Date**: 2026-11-29 *(retroactive)*
- **Related**: PR #1150, PR #1189, PR #1195

## Context

WinRT I/O (`StorageFile.GetThumbnailAsync`, `FutureAccessList`, `Launcher`, neighboring file queries) had accumulated inside ViewModels and static `FilesHelpers`, while metadata probing used a single `IMediaProbeService` disambiguated via `[FromKeyedServices]` and runtime `is StorageMediaProbeService` checks. This made `Screenbox.Core` hard to test unpackaged in `Screenbox.Core.Tests` and tempted contributors to add `InternalsVisibleTo` or test-only constructors.

## Decision

1. **No WinRT I/O in ViewModels or static helpers**: Route storage lookups, thumbnail extraction, snapshot saving, folder launching, and subtitle discovery through injectable services (`IFilesService`, `IMediaThumbnailService`, `IPlaylistThumbnailService`, `ISubtitleService`, `IQueueService`).
2. **Split metadata contracts by input domain**: Use `ISourceMetadataService` (for `IMediaSource` / storage metadata) and `IPlaybackMetadataService` (for live `IPlaybackItem` / VLC metadata) as standard singletons rather than keyed DI over a single interface.
3. **Pure data service inputs & clean DI**: Services accept pure data models (`IMediaSource`, `PlaylistThumbnailItem`) rather than ViewModels or `Func` delegates, and expose a single standard DI constructor. Do not add `InternalsVisibleTo`, `[ActivatorUtilitiesConstructor]`, or test-only constructors just to enable unit testing.

## Alternatives Considered

- **Keyed DI (`[FromKeyedServices]`) on a unified `IMediaProbeService`**: Hid incompatible input requirements behind runtime type checks (`is StorageMediaProbeService`) and complicated DI wiring across ViewModels.
- **Exposing internals via `InternalsVisibleTo` / test-only constructors**: Couples unit tests to private implementation details and allows DI registration bugs to slip past tests.

## Consequences

- **Positive**: `Screenbox.Core.Tests` runs fast and unpackaged on .NET with clean fakes (`FakeMediaThumbnailService`, `TestMediaPlayer`) and verifies real DI registrations in `ServiceHelpersTests`.
- **Tradeoffs / Guardrails**: New features that touch WinRT storage, thumbnails, or OS APIs must define or extend an injectable service interface rather than calling WinRT APIs directly from ViewModels or static helpers.
