---
name: adr
description: >-
  Procedures for consulting, proposing, drafting, and superseding Architecture
  Decision Records (ADRs) in docs/adr/. Use when a change introduces or alters a
  cross-cutting architectural invariant, when reviewing or preparing a PR that
  touches core boundaries, or when the user asks to document a design decision.
---

# Architecture Decision Records (ADR) Workflow

Use this skill to keep [`docs/adr/`](../../../docs/adr/README.md) accurate and lightweight without slowing down code-driven development.

---

## 1. When to Prompt the Developer for an ADR

**Prompt the developer** (do not silently create an ADR unasked unless they explicitly requested one) when a branch or PR does any of the following:

- Introduces or changes a **persistence or recovery boundary** (e.g., new SQLite table durability classification, migration/recovery policy, or disk cache contract).
- Changes **engine/platform isolation** (e.g., `LibVLCSharp` or WinRT boundary contracts in `Screenbox.Core`).
- Introduces or modifies a **threading, concurrency, or lifecycle invariant** (e.g., `DispatcherQueue` rules, native callback escaping, cancellation/disposal ownership).
- Changes **ViewModel identity, state ownership, or DI/testing seams** (e.g., container wrappers, service splitting, constructor/DI rules).
- **Contradicts or reverses** an existing accepted ADR in [`docs/adr/README.md`](../../../docs/adr/README.md).

**Skip prompting** for:
- Local bug fixes, UI/XAML tweaks, styling, localization, or self-contained features that follow existing patterns.
- Routine dependency updates, naming cleanups, or compiler/analyzer fixes.

When prompting, be specific and brief: name the invariant or existing ADR affected and offer to draft `ADR-NNNN` (or supersede `ADR-XXXX`) from the current diff.

---

## 2. Drafting a New ADR

1. Read [`docs/adr/README.md`](../../../docs/adr/README.md) to find the next sequential number (`NNNN`) and confirm no existing ADR already covers the decision.
2. Create `docs/adr/NNNN-kebab-case-title.md` following [`docs/adr/template.md`](../../../docs/adr/template.md):
   - Keep it concise (~20–50 lines).
   - Focus on **Context**, **Decision**, **Alternatives Considered** (what was rejected and why), and **Consequences / Guardrails**.
   - Avoid duplicating living subsystem documentation; link to `docs/*.md` if a subsystem guide exists.
3. Add a row for the new ADR to the index table in [`docs/adr/README.md`](../../../docs/adr/README.md).

---

## 3. Superseding an Existing ADR

Accepted ADRs are immutable point-in-time records—never rewrite an old ADR's decision in place.

1. Draft a new ADR (`NNNN`) explaining the new context, why the previous decision no longer holds, and the new decision.
2. In the old ADR, update **only** its `Status` line to:
   ```markdown
   - **Status**: Superseded by [ADR-NNNN](NNNN-new-title.md)
   ```
3. Update the old ADR's status column in [`docs/adr/README.md`](../../../docs/adr/README.md) and add the new ADR row.
