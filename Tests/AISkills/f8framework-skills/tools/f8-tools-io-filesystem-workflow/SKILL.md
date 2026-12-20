---
name: f8-tools-io-filesystem-workflow
description: Use when working with IO/FileSystem tools — file read/write, directory operations, and path utilities in F8Framework.
---

# IO/FileSystem Tools Workflow



## Use this skill when

- The task involves file I/O, directory management, or path manipulation.
- The user needs to read/write files, copy/move/delete, or manage directories.

## Path resolution

1. Source: Assets/F8Framework/Runtime/Utility/IO.cs (~35KB)

## Sources of truth

- Source file: Assets/F8Framework/Runtime/Utility/IO.cs

## Key capabilities

- File read/write (text, bytes, streams)
- Directory creation, deletion, enumeration
- File copy, move, rename
- Path manipulation and normalization
- File existence checking
- File size and metadata queries
- Platform-specific path handling
- Recursive directory operations

## Workflow

1. Import `F8Framework.Core`. The static helpers here are nested under `Util.IO`.
2. For replacement use `Util.IO.WriteFile(byte[] context, string fileFullPath)`, which creates missing folders and truncates the destination. The text overload `WriteTextFile` uses OpenOrCreate and WriteLine. A shorter replacement can leave old bytes at the end.
3. Choose `Application.persistentDataPath` for player data or `Application.temporaryCachePath` for a disposable test. Write to a new temporary file first when a partially written result would be harmful.
4. StreamingAssets is read-only on Android. Read packaged files via `SyncStreamingAssetsLoader`.

```csharp
var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath,
                                  System.Guid.NewGuid().ToString("N") + ".json");
try
{
    Util.IO.WriteFile(System.Text.Encoding.UTF8.GetBytes("{}"), path);
    if (Util.Converter.Convert2String(Util.IO.ReadFile(path)) != "{}")
        throw new System.IO.InvalidDataException("I/O mismatch");
}
finally { System.IO.File.Delete(path); }
```

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| File write fails | Path not writable | Use `Application.persistentDataPath` |
| StreamingAssets read fails on Android | Files inside APK | Use `SyncStreamingAssetsLoader` |
| Path separator issues | Windows vs Unix paths | Use `Path.Combine()` and normalize |

## Output checklist

- File operation type identified.
- Platform-appropriate paths used.
- Error handling for I/O exceptions.
