---
name: f8-editor-playerprefseditor-workflow
description: Use when working with PlayerPrefsEditor tools — viewing, editing, and managing PlayerPrefs data in the Unity Editor in F8Framework.
---

# PlayerPrefsEditor Workflow



## Use this skill when

- The task involves viewing or editing PlayerPrefs data in Editor.
- The user asks about inspecting or clearing stored preferences.

## Path resolution

1. Editor code: Assets/F8Framework/Editor/PlayerPrefsEditor

## Sources of truth

- Editor module: Assets/F8Framework/Editor/PlayerPrefsEditor

## Key editor features

| Feature | Description |
|---------|-------------|
| **PlayerPrefs Viewer** | Editor window showing all stored PlayerPrefs key-value pairs |
| **Edit Values** | Modify PlayerPrefs values directly in Editor |
| **Delete Keys** | Remove specific or all PlayerPrefs entries |
| **Type Display** | Shows data type (int, float, string) for each entry |

## Workflow

1. Open `开发工具/PlayerPrefs Editor`. The window reads preferences for the current editor company/product. A standalone build may have separate data.
2. View all stored key-value pairs with types.
3. Edit values directly in the editor window.
4. Limit deletion to identified project keys. The toolbar's Delete all action includes Unity-defined keys. Use a unique temporary key in automated checks, assert the typed value, and remove it in a finally block.
5. Use to debug Audio volume/switch settings, Storage data, etc.

The window probes strings, floats, then integers. It uses `<bgTool_error_24072017>`, NaN and `int.MinValue` as missing-value sentinels. An entry that stores one of those exact values may be absent. Check with `PlayerPrefs.HasKey` and the matching typed getter when investigating a missing entry. The data model `PreferenceEntry.ValueAsString()` and the duplicate-key validator can run without opening a window or starting a registry monitor.

## Output checklist

- PlayerPrefs inspected.
- Values verified or modified.
- Stale data cleaned if needed.
