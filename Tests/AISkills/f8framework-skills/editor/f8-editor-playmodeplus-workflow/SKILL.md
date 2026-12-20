---
name: f8-editor-playmodeplus-workflow
description: Use when working with PlayModePlus editor tools — editor play mode enhancements and development convenience features in F8Framework.
---

# PlayModePlus Editor Workflow



## Use this skill when

- The task involves editor play mode enhancements or development convenience.
- The user asks about editor-only quality-of-life features during play testing.

## Path resolution

1. Editor code: Assets/F8Framework/Editor/PlayModePlus

## Sources of truth

- Editor module: Assets/F8Framework/Editor/PlayModePlus

## Key editor features

| Feature | Description |
|---------|-------------|
| **Play Mode Enhancement** | Additional editor features active during Play Mode |
| **Scene selection** | Play a selected scene and remember its path |
| **Toolbar tools** | FPS/time sliders, screenshot capture, missing-reference search and build/profile shortcuts |

## Workflow

1. `ToolbarInitializer` attempts registration after an editor load. Toolbar reflection depends on editor internals. In Unity 6000.3+ check `MainToolbarWindow` availability if controls are absent. In batch mode use the manager directly.
2. Call `new PlayModeManager().GenerateSceneList()` to refresh scenes after asset changes. `sceneAssets[i]` and `displayNames[i]` are paired. Duplicate names include parent folders. Match by asset path. Discovery includes examples outside Build Settings.
3. `PlayScene()` sets the editor start scene and enters Play Mode, or stops it when already running. Use a read-only scene list check during automation. Save and restore a custom start scene if changing it. Toolbar initialization can reset the override through `EditorStartScene()`.
4. These scripts live in an editor assembly. The PlayerSettings preset tool can still modify project settings used by subsequent builds.

## Output checklist

- Expected scene path found and duplicate scene labels differentiated.
- Previous start scene preserved, or change documented.
