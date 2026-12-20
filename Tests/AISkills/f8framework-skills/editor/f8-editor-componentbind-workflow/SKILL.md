---
name: f8-editor-componentbind-workflow
description: Use when working with ComponentBind editor tools — auto-generating component reference code from UI hierarchies in F8Framework.
---

# ComponentBind Editor Workflow



## Use this skill when

- The task involves auto-binding UI component references in code.
- The user asks about component naming conventions for auto-generation.
- Troubleshooting null component references or binding code issues.

## Path resolution

1. Editor code: Assets/F8Framework/Editor/ComponentBind
2. Runtime config: Assets/F8Framework/Runtime/ComponentBind/DefaultCodeBindNameTypeConfig.cs

## Sources of truth

- Runtime module: Assets/F8Framework/Runtime/ComponentBind
- Editor module: Assets/F8Framework/Editor/ComponentBind

## Naming conventions

Component references are auto-generated based on child GameObject naming:

| Format | Example | Generated Field |
|--------|---------|----------------|
| `SimpleName_ComponentType` | `Title_Text` | `Text Title_Text_Text` |
| `Name_ComboType` | `Btn_Button_Image` | `Button Btn_Button_Image_Button` and `Image Btn_Button_Image_Image` |
| `Name_Type[index]` | `Item_Image[0]` | Individual field and `Image[] Item_Image_Image` |

### Rules
- Only allows: letters, digits, underscores, and Chinese characters
- A leading digit gets an underscore prefix. The generated name combines the **entire** normalized child name with the matched key. Alias keys such as `btn` and `img` retain their case.
- Combo types separated by underscore: `Button_Image`
- Arrays supported: `Image[0]`, `Image[1]`
- Matching checks each underscore-delimited token for a registered substring and requires a matching component. Test for accidental matches such as `go`. Sparse arrays allocate through the highest index, leaving holes.

## Workflow

1. Create UI hierarchy with properly named child GameObjects.
2. Attach a project-owned BaseView or BaseItem subclass to the root. Keep two lines containing `// Auto-generated component bindings below` in its source. The generator rewrites the block between them.
3. Choose `Bind()` for naming conventions, or `BindAllUIComponents()` to discover mapped UI types without naming hints. Both are editor-only methods. The root is skipped and the search stops below nested BaseItem objects.
4. Run the chosen generator once, wait for compilation and script reload, reacquire the component and run it again to assign references. Save the prefab or scene, reopen it and assert that fields point to the expected objects. Never trigger regeneration from every domain reload.
5. Add new type mappings in `DefaultCodeBindNameTypeConfig.cs` if needed.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| Field not generated | Naming convention wrong | Check name format: `Name_Type` |
| Null reference at runtime | Hierarchy changed after generation | Regenerate bindings |
| Custom type not recognized | Not in DefaultCodeBindNameTypeConfig | Add type mapping |

## Cross-module dependencies

- **UI**: Works with BaseView UI panel system.

## Output checklist

- Child objects named with correct convention.
- Binding code generated.
- References validated at runtime.
