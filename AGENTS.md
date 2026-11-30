# Agent Instructions

Canonical coding guidelines live under `.github/`. Follow the rules below and read the linked files when working in their scope.

## General Workflows

Read [`.github/copilot-instructions.md`](.github/copilot-instructions.md) for git, build, test, and persistence workflows:
- **Git & PRs**: Use Conventional Commits for commits and PR titles, link related issues, and explain context/motivation/impact. On Windows, always pass `--body-file` (or `-F`) to `gh` CLI instead of inline `--body`.
- **Build & Test**: Always use Visual Studio 2026 (v18) MSBuild for `Screenbox` and `Screenbox.Core` (never `dotnet build`). Run unit tests with `dotnet run --project Screenbox.Core.Tests/Screenbox.Core.Tests.csproj`.
- **Persistence Boundaries**: `library_folders`, `media_records`, `playback_progress`, and `recent_entries` are rebuildable caches; `playlists` and `playlist_items` are durable user data and must be preserved across schema changes and recovery.

## C# and .NET (`**/*.cs`)

Read [`.github/instructions/dotnet-uwp.instructions.md`](.github/instructions/dotnet-uwp.instructions.md) before editing C# files:
- **Language & Style**: C# 14, nullable reference types (`is null` / `is not null`), `.editorconfig` formatting, and XML doc comments.
- **Layers**: Separate Views, ViewModels, Contexts (observable state holders), Coordinators (stateful resource managers), and Services (stateless business logic).
- **MVVM**: Use CommunityToolkit.Mvvm (`ObservableObject`, `ObservableRecipient`, `[ObservableProperty]`, `[RelayCommand]`, `IMessenger`).
- **Tests**: XAML-dependent tests require `[UITestMethod]` in the UWP Unit Test App; non-UI tests belong in `Screenbox.Core.Tests` (`[TestMethod]`).

## XAML and UI (`**/*.xaml`)

Read [`.github/instructions/uwp-xaml.instructions.md`](.github/instructions/uwp-xaml.instructions.md) before editing XAML files:
- **Binding**: Prefer compiled bindings (`{x:Bind}`) with explicit `Mode` (`OneWay`, `TwoWay`, `OneTime`) and `x:DataType` on templates.
- **Localization**: Use ReswPlus strongly-typed strings in `Screenbox/Strings/en-US/` from the View layer only (never from ViewModels).
- **Accessibility & UI**: Enforce WCAG contrast, `AutomationProperties`, `{ThemeResource}` vs. `{StaticResource}`, and collection virtualization (`ListView`/`GridView`, `ISupportIncrementalLoading`).

## Architecture and ADRs

- **Project Overview**: Read [`docs/PROJECT_STRUCTURE.md`](docs/PROJECT_STRUCTURE.md) for solution layout, layer dependency rules, and subsystem ownership.
- **Architecture Decision Records**: Before changing core boundaries (persistence, playback/LibVLC isolation, threading, ViewModel identity, or DI/I/O boundaries), read [`docs/adr/README.md`](docs/adr/README.md).
- **New or Superseded Decisions**: When a PR introduces a hard-to-reverse architectural invariant or contradicts an existing ADR, prompt the developer to decide whether to draft or supersede an ADR using [`docs/adr/template.md`](docs/adr/template.md).
