---
name: f8-editor-event-workflow
description: Use when working with Event editor tools — event system monitor window for debugging active listeners in F8Framework.
---

# Event Editor Workflow



## Use this skill when

- The task involves debugging event listeners or tracking event dispatch in Editor.
- The user asks about the Event System Monitor window.

## Path resolution

1. Editor code: Assets/F8Framework/Editor/Event

## Sources of truth

- Editor module: Assets/F8Framework/Editor/Event
- Test docs: Assets/F8Framework/Tests/Event/README.md

## Key editor features

| Feature | Description |
|---------|-------------|
| **Event System Monitor** | Editor window showing all registered listeners, their event IDs, and subscriber objects |

## Workflow

1. Start Play Mode with `MessageManager` initialized. Toggle `开发工具/事件系统监视器`. The window has no live event list in Edit Mode.
2. View all active event listener registrations.
3. Identify event IDs and which objects are listening.
4. Debug event dispatch issues by verifying listener presence.
5. Detect potential memory leaks from unremoved listeners. Filter by numeric ID or callback text. `仅有效` tests whether an event has any callable listener, so inspect individual handles too. Toggle the panel twice and compare listener counts.
6. The toolbar action `清空所有` clears the live manager, including framework listeners. For diagnostics use refresh and filters, then fix the registration lifecycle in code. For a windowless test check `ShouldDisplayEvent` with one valid handle, one invalid handle and a search query. This verifies filtering only. Verify actual delivery in Play Mode.

## Output checklist

- Event monitor opened and reviewed.
- Listener registrations verified.
- Dead listeners identified and cleaned.
