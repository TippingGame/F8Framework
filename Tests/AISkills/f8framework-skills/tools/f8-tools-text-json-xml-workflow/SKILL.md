---
name: f8-tools-text-json-xml-workflow
description: Use when working with Text/JSON/XML tools — text processing, LitJson, and XML utilities in F8Framework.
---

# Text/JSON/XML Tools Workflow



## Use this skill when

- The task involves JSON serialization/deserialization, XML parsing, or text processing.
- The user needs LitJson enhanced features or string manipulation.

## Path resolution

1. Source files:
   - Assets/F8Framework/Runtime/Utility/Text.cs (~10KB)
   - Assets/F8Framework/Runtime/Utility/LitJson.cs (~4KB)
   - Assets/F8Framework/Runtime/Utility/Xml.cs (~4KB)

## Sources of truth

- Source files: Text.cs, LitJson.cs, Xml.cs in Runtime/Utility

## Key capabilities

### Text (Text.cs)
- String formatting and manipulation
- Encoding conversion
- Text matching and searching
- String builder utilities

### LitJson (LitJson.cs)
- JSON serialization/deserialization (enhanced LitJson)
- Supports Unity types: Vector2/3/4, Quaternion, Color, Color32, Transform, GameObject, Bounds, Rect, Matrix4x4, etc.
- Dictionary key supports all basic and enum types
- HashSet support
- DateTime precision fix
- Long type fix

### XML (Xml.cs)
- `Util.Xml` serializes DTOs with XmlSerializer and reports an enum result via callbacks.

## Workflow

1. Import `F8Framework.Core`. Use the wrappers `string text = Util.LitJson.ToJson(data)` and `var loaded = Util.LitJson.ToObject<MyConfig>(text)`. Compare domain fields after a round trip, including non-ASCII text and numeric bounds.
2. `JsonMapper` directly requires a LitJson assembly reference. Prefer the F8 wrappers for typed DTOs. Keep a public parameterless constructor available and preserve reflection-only types in player builds.
3. Use `Util.Xml.SaveXmlToFile(path, data, (code, message) => ...)` and `Util.Xml.LoadXmlFromText<MyConfig>(text, (code, data, message) => ...)`. Only consume the result on `Util.Xml.ResponseCode.SUCCESS`.
4. For text use `Util.Text.GetUTF8Length(value)` or `Util.Text.IsStringValid(value)`.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| JSON serialization fails | Unsupported type | Check LitJson type support list |
| DateTime precision loss | Format or type mismatch | Compare round-tripped timestamps on the target platform |

## Output checklist

- Serialization method selected (JSON/XML/binary).
- Unity type support verified for JSON.
- Text processing patterns identified.
