---
name: f8framework-skills
description: Select and sequence F8Framework workflows for Unity setup, gameplay modules, editor tools, runtime utilities and builds. Use when an F8 task spans modules or its starting point is unclear.
---

# F8Framework Skills Index

Use the index to find the relevant workflows. Read each selected `<layer>/<skill-name>/SKILL.md` relative to this file, even when the host only discovers the index.

## Summary

- Total layers: `5`
- Workflows: `48` plus this index
- Layer counts:
- `foundation`: `2`
- `features`: `22`
- `editor`: `12`
- `tools`: `11`
- `build`: `1`

## Layer responsibility

- `foundation`: framework bootstrap, initial import order, launcher mounting, and cross-layer prerequisites.
- `features`: runtime module workflows, gameplay-facing APIs, lifecycle rules, and best-practice usage code.
- `editor`: menu tools, inspectors, generators, and editor-side parameter editing or authoring workflows.
- `tools`: shared low-level helpers from `Runtime/Utility`, such as serialization, coroutines, IO, crypto, text/data conversion, and reflection.
- `build`: packaging execution, release or update build entry points, output artifacts, metadata generation, and final release verification.
- Boundary rule: `editor` explains and prepares interface state, while `build` executes packaging and validates artifacts.

## Naming convention

- Unified folder rule: `f8-<layer>-<topic>-workflow`.
- `layer` must be one of: `foundation`, `features`, `editor`, `tools`, `build`.
- `topic` uses lowercase + hyphen, and should map directly to module or tool name.
- Example: `f8-features-ui-workflow`, `f8-editor-playerprefseditor-workflow`.
- One skill folder contains one `SKILL.md` and one `agents/openai.yaml`.
- Skill content stays workflow-focused; move long references into extra files only when actually needed.

## Layer index

### `foundation` (`2`)

- `f8-foundation-bootstrap-workflow`
- `f8-foundation-navigation-workflow`

### `features` (`22`)

- `f8-features-assetmanager-workflow`
- `f8-features-audio-workflow`
- `f8-features-download-workflow`
- `f8-features-event-workflow`
- `f8-features-exceltool-workflow`
- `f8-features-fsm-workflow`
- `f8-features-gameobjectpool-workflow`
- `f8-features-hotupdatemanager-workflow`
- `f8-features-hybridclr-workflow`
- `f8-features-input-workflow`
- `f8-features-localization-workflow`
- `f8-features-log-workflow`
- `f8-features-module-workflow`
- `f8-features-network-workflow`
- `f8-features-obfuz-workflow`
- `f8-features-procedure-workflow`
- `f8-features-referencepool-workflow`
- `f8-features-sdkmanager-workflow`
- `f8-features-storage-workflow`
- `f8-features-timer-workflow`
- `f8-features-tween-workflow`
- `f8-features-ui-workflow`

### `editor` (`12`)

- `f8-editor-assetmanager-workflow`
- `f8-editor-componentbind-workflow`
- `f8-editor-event-workflow`
- `f8-editor-exceltool-workflow`
- `f8-editor-f8helper-workflow`
- `f8-editor-gameobjectpool-workflow`
- `f8-editor-localization-workflow`
- `f8-editor-log-workflow`
- `f8-editor-module-workflow`
- `f8-editor-playerprefseditor-workflow`
- `f8-editor-playmodeplus-workflow`
- `f8-editor-ui-workflow`

### `tools` (`11`)

- `f8-tools-runtime-foundation-workflow`
- `f8-tools-assembly-reflection-workflow`
- `f8-tools-converter-workflow`
- `f8-tools-binaryserializer-workflow`
- `f8-tools-text-json-xml-workflow`
- `f8-tools-io-filesystem-workflow`
- `f8-tools-net-workflow`
- `f8-tools-encryption-compression-zip-workflow`
- `f8-tools-coroutine-mainthread-workflow`
- `f8-tools-streamingassets-loader-workflow`
- `f8-tools-threadsync-workflow`

### `build` (`1`)

- `f8-build-buildpkg-workflow`

## Recommended routing

- Bootstrap or first import: start from `foundation`.
- Runtime API or gameplay module work: route to `features`.
- Menu tools, inspectors, windows, generators, or authoring UI: route to `editor`.
- Shared helper primitives and low-level infrastructure: route to `tools`.
- F5 packaging, release execution, output artifacts, or update packaging: route to `build`.
- Full project flow: use `foundation` -> `editor` -> `features` or `build` as needed.

## Build boundary

- Use editor skills to explain the F5 window, panel ownership, and parameter editing.
- Use `f8-build-buildpkg-workflow` to execute packaging, generate metadata, and verify release artifacts.

## Resolve paths and verify results

The framework ships this directory under `Tests/AISkills/f8framework-skills`. When installed separately, keep its relative layout. Resolve framework examples against the Unity project in use. Look for `Assets/F8Framework` or the installed package `com.tippinggame.f8framework`. For UPM, use the package's resolved path for filesystem reads and `Packages/com.tippinggame.f8framework` for Unity asset paths.

- [Choose workflows](foundation/f8-foundation-navigation-workflow/SKILL.md)
- [Initialize the framework](foundation/f8-foundation-bootstrap-workflow/SKILL.md)

For Unity operations, prefer Unity MCP when available. Check the project root and editor state before making changes. After generation or import, wait for compilation and domain reload to finish, inspect Console errors and verify the resulting files or scene state. A menu invocation confirms only the request.

For framework tests, use the relevant module under `开发工具/自动化测试/各模块测试` or run `执行全部测试`. Wait for a fresh `Library/F8Tests/Reports/latest.json` for the requested scope, check the case count, failures, skipped or inconclusive cases and errors. For an MCP test job, poll its job ID to completion. Report any checks that could not run.
