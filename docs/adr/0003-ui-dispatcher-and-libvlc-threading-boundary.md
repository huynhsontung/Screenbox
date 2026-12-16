# ADR-0003: UI DispatcherQueue vs. LibVLC Native Callback Threading

- **Status**: Accepted
- **Date**: 2026-11-29 *(retroactive)*
- **Related**: `VlcMediaPlayer`, `PlayQueueCoordinator`

## Context

LibVLC invokes events such as `EndReached` on its own native threads while holding internal input locks. Calling `VlcPlayer.Stop()` or `VlcPlayer.Play()` synchronously from those callbacks deadlocks LibVLC. Conversely, scheduling async lambdas onto `DispatcherQueue.TryEnqueue` in `PlayQueueCoordinator` blurred UI marshalling with background work and caused re-entrancy and dispatcher hang issues.

## Decision

1. **Reserve `DispatcherQueue.TryEnqueue` for synchronous UI marshalling only**: Pass synchronous `Action` delegates strictly to update UI-bound collections and observable properties. Do not pass `async` lambdas to `DispatcherQueue.TryEnqueue`.
2. **Escape LibVLC native callbacks with `Task.Run`**: In pure playback classes (`VlcMediaPlayer`) with no UI dependency, offload re-entrant player calls from native event callbacks using `Task.Run` (e.g., `Task.Run(Replay)` inside `VlcPlayer_EndReached`).
3. **Use standard `async Task` pipelines in Coordinators**: Consolidate async playback/navigation flows into awaited `async Task` methods with `CancellationTokenSource` cancellation, keeping `async void` strictly at top-level event/message boundaries with `try`/`catch` logging.

## Alternatives Considered

- **Marshalling LibVLC `Replay()` through `DispatcherQueue`**: Introduces unnecessary UI-thread coupling into `VlcMediaPlayer` and breaks when no UI dispatcher is present (e.g., tests or background playback).
- **Calling `Stop()`/`Play()` directly inside `VlcPlayer_EndReached`**: Deadlocks LibVLC's internal input thread.

## Consequences

- **Positive**: Eliminates LibVLC callback deadlocks and dispatcher hangs while keeping `VlcMediaPlayer` free of UI threading dependencies.
- **Tradeoffs / Guardrails**: Never "simplify" `Task.Run(...)` inside LibVLC native event handlers back into synchronous calls, and keep `DispatcherQueue.TryEnqueue` blocks short and synchronous.
