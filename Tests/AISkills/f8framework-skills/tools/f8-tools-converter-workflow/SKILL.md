---
name: f8-tools-converter-workflow
description: Use F8Framework Util.Converter for Base64, hexadecimal, digit adjustment, byte counts and UTF-8 conversion.
---

# Converter Tools Workflow



## Use this skill when

- The task involves type conversions between common data formats.
- The user needs UTF-8, Base64, hex, byte-size display, or decimal digit helpers.

## Path resolution

1. Source: Assets/F8Framework/Runtime/Utility/Converter.cs (~5KB)

## Sources of truth

- Source file: Assets/F8Framework/Runtime/Utility/Converter.cs

## Workflow

1. Import `F8Framework.Core`. Call `Util.Converter` directly. It does not parse vectors or colors.
2. For Base64 text use the UTF-8 pair below. Invalid Base64 raises `FormatException`. Define the error path in your caller.
3. `ConvertToHexString(byte[])` and `ConvertToHexString(string)` return lower-case hex. `Convert2String(byte[])` decodes UTF-8.
4. Use `FormatBytes(long, int decimals = 2)` for UI display. `RetainInt32` and `RetainInt64` pad digits by multiplying or truncate them from the right. Validate the numeric range before using them.

```csharp
string text = "挑战 7";
string encoded = Util.Converter.EncodeToBase64(text);
if (Util.Converter.DecodeFromBase64(encoded) != text)
    throw new System.IO.InvalidDataException("Base64 mismatch");
```

## Output checklist

- Conversion method identified.
- Input/output types verified.
- Fallback handling documented.
