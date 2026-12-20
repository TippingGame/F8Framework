---
name: f8-features-referencepool-workflow
description: Use when implementing or troubleshooting ReferencePool feature workflows — C# object pooling via IReference interface in F8Framework.
---

# ReferencePool Feature Workflow

> **⚠️ IMPORTANT**: Before using this feature, you **MUST** formally initialize F8Framework in the launch sequence. Ensure `ModuleCenter.Initialize(this);` has run first.


## Use this skill when

- The task is about C# object pooling (not GameObject pooling).
- The user asks about reducing GC allocation for frequently created/destroyed objects.

## Path resolution

1. Prefer project source at Assets/F8Framework.
2. For usage docs, read: Assets/F8Framework/Tests/ReferencePool/README.md

## Sources of truth

- Runtime module: Assets/F8Framework/Runtime/ReferencePool
- Test docs: Assets/F8Framework/Tests/ReferencePool

## Key classes and interfaces

| Class | Role |
|-------|------|
| `ReferencePool` | Static pool manager. Add, Acquire, Release, Remove. |
| `IReference` | Interface for poolable objects. Must implement `Clear()`. |

## API quick reference

```csharp
using F8Framework.Core;

public sealed class AssetInfo : IReference
{
    public string Path;
    public void Clear() => Path = null;
    public static int Inspect(string path)
    {
        var info = ReferencePool.Acquire<AssetInfo>();
        try
        {
            info.Path = path;
            return info.Path.Length;
        }
        finally
        {
            ReferencePool.Release(info);
        }
    }
}
```

Use `ReferencePool.Add<AssetInfo>(50)` for optional warm-up. Verify the return count even when `Inspect(null)` throws. To trim unused instances, call `ReferencePool.RemoveAll<AssetInfo>()` when the feature shuts down.

## Workflow

1. Implement `IReference` on classes that are frequently allocated.
2. Implement `Clear()` to reset all fields to default values.
3. Optionally pre-populate with `Add<T>(count)`.
4. Use `Acquire<T>()` instead of `new T()`.
5. Use `Release(obj)` instead of letting GC collect.
6. Use `RemoveAll<T>()` if idle references need to be trimmed.

For generic acquisition use a concrete reference type with a public parameterless constructor. Never retain the released instance in animation callbacks, saves or message payloads. Reuse temporary scan buffers and copy presentation snapshots before releasing. Keep `Clear()` free of exceptions. A failed reset prevents the reference from being returned.

Test two consecutive acquisitions of the same type. Verify fresh fields and compare `UsingReferenceCount` in `ReferencePool.GetAllReferencePoolInfos()` before and after the operation. `RemoveAll<T>()` trims idle objects only. It cannot reclaim an outstanding lease.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| Stale data | `Clear()` doesn't reset all fields | Reset all fields in `Clear()` |
| Double release | Releasing same object twice | Track released state or null reference after release |

## Cross-module dependencies

- Used internally by various F8 modules for object reuse.

## Output checklist

- `IReference` implemented with proper `Clear()`.
- Pool size appropriate for use case.
- Validation status and remaining risks.
