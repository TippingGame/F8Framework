---
name: f8-tools-coroutine-mainthread-workflow
description: Use when working with Coroutine/MainThread tools — coroutine utilities and main thread dispatch in F8Framework.
---

# Coroutine/MainThread Tools Workflow



## Use this skill when

- The task involves coroutine management or dispatching work to the main thread.
- The user needs to run code on the main thread from a background thread.

## Path resolution

1. Source: Assets/F8Framework/Runtime/Utility/Coroutine/

## Sources of truth

- Entry point `Runtime/Utility/Unity.cs`, host component `Runtime/Utility/Coroutine/CoroutineHelper.cs`, and worker dispatch `Runtime/Utility/UnityThread/UnityThreadSync.cs`.

## Key capabilities

- Coroutine start/stop utilities
- Main thread action dispatch from background threads
- Thread-safe Unity API access patterns
- Coroutine chaining helpers

## Workflow

1. Import `F8Framework.Core`. Call `ModuleCenter.Initialize(this)` in the active launcher first. `Util.Unity.StartCoroutine` obtains that host and adds `CoroutineHelper` on first use.
2. On the Unity thread keep the returned handle and call `Util.Unity.StopCoroutine(handle)` when its owner exits. Avoid globally stopping another feature's routines.
3. For a worker result, obtain `UnityThreadSync.Instance` **on the Unity thread first** and queue `dispatcher.PostToUnityThread(_ => ApplyResult())` from the worker.
4. Keep the coroutine-only path on targets without managed threads.

```csharp
// Invoke after bootstrap from a MonoBehaviour or procedure.
System.Collections.IEnumerator Deferred(System.Action done)
{
    yield return null;
    done();
}
var handle = Util.Unity.StartCoroutine(Deferred(() => UnityEngine.Debug.Log("next frame")));
```

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| Unity API from background thread | Thread-unsafe access | Dispatch to main thread |
| Coroutine not running | MonoBehaviour inactive | Ensure host is active |

## Output checklist

- Threading model identified (main thread only vs multi-thread).
- Main thread dispatch configured if needed.
- Coroutine host MonoBehaviour verified.
