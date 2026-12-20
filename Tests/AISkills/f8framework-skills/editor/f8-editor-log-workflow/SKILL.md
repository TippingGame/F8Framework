---
name: f8-editor-log-workflow
description: Use when working with Log editor tools — LogViewer setup, debug command registration, and log editor settings in F8Framework.
---

# Log Editor Workflow



## Use this skill when

- The task involves setting up LogViewer in a scene or configuring log display.
- The user asks about runtime debug console or cheat codes.

## Path resolution

1. Editor code: Assets/F8Framework/Editor/Log

## Sources of truth

- Editor module: Assets/F8Framework/Editor/Log
- Test docs: Assets/F8Framework/Tests/Log/README.md

## Key editor features

| Feature | Description |
|---------|-------------|
| **LogViewer** | Runtime debug console with command system and system stats |
| **Activation** | PC: tilde key `~` / Mobile: five-finger long press 1 second |
| **Command System** | Register custom debug commands at runtime |
| **System Stats** | Shows device info, FPS, memory usage |

## Workflow

1. Use the configured prefab at `Runtime/Log/Extensions/Prefabs/LogViewer.prefab` under the framework root. An empty GameObject with a bare LogViewer is insufficient. Initialization expects a Viewer on child 0 and its configured subviews.
2. Register a uniquely named method with `Function.Instance.AddCommand(this, nameof(MyCommand), new object[] { 7 })` for a method accepting one integer, or omit the array for a parameterless command. Validate the resolved `methodInfo` before use. Repeated registration appends duplicates.
3. Pair `Function.Instance.AddCheatKeyCallback(callback)` with `RemoveCheatKeyCallback(callback)` on teardown.
4. LogViewer appears at runtime via keyboard/touch activation.
5. Use LogViewer to execute commands, view logs, and check system status.

The editor-side file `Editor/Log/OpenAssetLogLine.cs` handles Console double-click navigation. It requires a positive line, a C# asset, focus on the Console and a selected stack containing `LogF8.cs`. Unity 6000.3+ uses `EntityId` while older versions use an integer ID. For a noninteractive test validate the prefab, invoke a test command with an isolated `new Function()`, and assert that line zero declines navigation without launching an IDE.

## Output checklist

- LogViewer added to scene or loadable as asset.
- Debug commands registered.
- Activation method documented for target platform.
