# ADR-0002: Engine-Agnostic Media Source and Playback Boundary

- **Status**: Accepted
- **Date**: 2026-11-29 *(retroactive)*
- **Related**: [`docs/PROJECT_STRUCTURE.md`](../PROJECT_STRUCTURE.md)

## Context

Previously, `MediaViewModel` and `PlayQueueCoordinator` held direct references to `LibVLCSharp.Shared` and WinRT `Windows.Storage.StorageFile`, while `PlayQueueCoordinator` managed native playback buffers and subscribed to C# events (`MediaViewModel.OptionsChanged`) across multiple sites. This tightly coupled core domain logic to LibVLC, caused native resource lifecycle bugs, and made queue and playback logic hard to unit test.

## Decision

1. **Engine-neutral core contracts**: Core domain types (`IMediaSource`, `IFileMediaSource`, `IUriMediaSource`, `IExpandableMediaSource`, `IMediaPlayer`, `IPlaybackItem : IDisposable`, `MediaTrack`, `AudioTrack`, `VideoTrack`, `SubtitleTrack`, `ChapterCue`) must have zero `LibVLCSharp` dependencies.
2. **Isolate LibVLC behind engine-specific implementations**: All `LibVLCSharp.Shared` types remain encapsulated in engine-specific playback and service implementations (`VlcMediaPlayer`, `VlcPlaybackItem`, `Vlc*TrackList` / `VlcChapterList`, `PlayerService`, `VlcMetadataService`, and `CastService` / `RendererWatcher`) behind engine-neutral interfaces.
3. **Encapsulate native buffering**: Sliding-window thumbnail prefetching and `IPlaybackItem` caching/disposal live in `PlayQueueBufferManager`, keeping `IPlayerService` and native handle ownership out of `PlayQueueCoordinator`.
4. **Decouple options updates via messaging**: Playback option changes are dispatched via `UpdateMediaOptionsMessage` (`IMessenger`) instead of C# events on `MediaViewModel`, keeping `MediaViewModel.SetOptions` a passive state store without abruptly stopping active playback.

## Alternatives Considered

- **Keeping `LibVLCSharp` references in `MediaViewModel` and `PlayQueueCoordinator`**: Faster short-term, but blocks unpackaged unit testing and couples UI/queue state to native VLC object lifetimes.
- **C# events for media option changes**: Required 5+ subscribe/unsubscribe sites in `PlayQueueCoordinator`, risking event leaks and accidental mid-playback resets.

## Consequences

- **Positive**: Core queue, playlist, and option flows are unit-testable with `TestMediaPlayer` and `UriMediaSource` without initializing LibVLC; native `Media` disposal is centralized.
- **Tradeoffs / Guardrails**: New playback capabilities must be exposed through `IMediaPlayer` / `IPlaybackItem` or engine-neutral track models rather than leaking `LibVLCSharp` types into ViewModels or Coordinators.
