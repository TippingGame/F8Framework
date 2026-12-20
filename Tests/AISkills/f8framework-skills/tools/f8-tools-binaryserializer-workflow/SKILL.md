---
name: f8-tools-binaryserializer-workflow
description: Use when working with BinarySerializer tools — binary serialization and deserialization utilities in F8Framework.
---

# BinarySerializer Tools Workflow



## Use this skill when

- The task involves binary serialization/deserialization of data.
- The user needs to save/load binary data formats efficiently.

## Path resolution

1. Source: Assets/F8Framework/Runtime/Utility/BinarySerializer.cs (~3KB)
2. Extended: Assets/F8Framework/Runtime/Utility/BinarySerializer/

## Sources of truth

- Source files: Assets/F8Framework/Runtime/Utility/BinarySerializer.cs and BinarySerializer/

## Key capabilities

- Serialize C# objects to binary byte arrays
- Deserialize binary data back to C# objects
- High-performance binary format for config data
- Used by ExcelTool for binary config cache

## Workflow

1. Import `F8Framework.Core` and use the nested static class `Util.BinarySerializer`.
2. Keep the original runtime type for deserialization. The payload has a null marker but no general type identifier.
3. Use these APIs serially on the main thread. `BinaryIOPool` reuses one static stream for reads and writes.
4. Verify a round trip for every DTO on target. For file I/O create the directory first, then call `Util.BinarySerializer.SerializeToFile(value, path)` and `Util.BinarySerializer.Deserialize<T>(path)`.

```csharp
int seed = 4821;
byte[] packet = Util.BinarySerializer.Serialize(seed);
if (Util.BinarySerializer.Deserialize<int>(packet) != seed)
    throw new System.IO.InvalidDataException("Seed mismatch");
```

## Output checklist

- Serialization format selected (binary vs JSON).
- Serializable types validated.
- Binary data file path configured.
