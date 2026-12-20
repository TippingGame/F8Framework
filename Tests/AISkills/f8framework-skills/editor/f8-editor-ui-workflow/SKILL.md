---
name: f8-editor-ui-workflow
description: Use when working with UI editor tools — sprite slicing, atlas tools, safe area setup, BaseView template creation, and UI utility components in F8Framework.
---

# UI Editor Workflow



## Use this skill when

- The task involves UI editor tools like sprite slicing, atlas management, or template creation.
- The user asks about nine-patch auto-slicing, atlas cutting, or image size optimization.

## Path resolution

1. Editor code: Assets/F8Framework/Editor/UI

## Sources of truth

- Editor module: Assets/F8Framework/Editor/UI
- Test docs: Assets/F8Framework/Tests/UI/README.md

## Key editor features

| Feature | Description |
|---------|-------------|
| **Nine-Patch Auto-Slice** | Automatically cuts middle uniform color area to reduce image size |
| **Atlas Slice** | Cuts sprite atlas (requires Read/Write enabled, compression None, pre-sliced in Sprite Editor) |
| **Image Size to 4x** | Sets image dimensions to multiples of 4 (optimal for compression) |
| **Collect Chinese Text** | Scans selected prefabs or folders, adds localization components and writes a timestamped CSV |
| **Create BaseView Template** | Right-click → F8 UI → Create BaseView code template |

## Workflow

1. Create UI prefab in `AssetBundles` or `Resources`.
2. Use `Assets/（F8UI界面管理功能）` to generate a BaseView or BaseItem. Both templates also exist as `Editor/UI/*Template.cs.txt` for noninteractive generation.
3. Attach generated script to prefab root.
4. Use Inspector component binding to auto-generate code.
5. Use editor tools for image optimization:
   - Nine-patch auto-slice for large uniform images
   - Size-to-4x for compression optimization
   - Atlas slice for pre-sliced sprite sheets
6. Review the generated `Assets/Asset/Localization收集的中文_*.csv` before merging strings into the localization table. TMP scanning depends on `LOCALIZER_TMP`. The command also edits prefabs, so scope the selection carefully.

### Noninteractive checks

- `Slicer.Slice(readableTexture, SliceOptions.Default)` returns a new texture and a border. Assert dimensions and `Border.ToVector4()`, then destroy temporary textures. The menu version overwrites selected image files, skips existing borders, and defaults to backups disabled.
- `ImageResize4.GetFourSize(width, height)` previews alignment. `ExTex` writes PNG bytes to the original path and finishes with Read/Write disabled. Use a staged PNG when checking it.
- Atlas export writes sibling files named after sprites. Check for duplicate names and existing outputs first. Refresh and reload exported assets to verify the actual result.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| Atlas slice fails | Read/Write not enabled or not pre-sliced | Enable Read/Write, set compression to None, slice in Sprite Editor |
| BaseView already exists | Duplicate script generation | Reuse the existing project class or choose an unused name |

## Output checklist

- BaseView template created and attached.
- Image optimization tools applied.
- Localization text collected if applicable.
