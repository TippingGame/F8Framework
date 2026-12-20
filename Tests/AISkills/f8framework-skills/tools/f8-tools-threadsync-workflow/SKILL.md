---
name: f8-tools-threadsync-workflow
description: Use when working with ThreadSync tools — Unity main thread synchronization and thread-safe operations in F8Framework.
---

# ThreadSync Tools Workflow



## Use this skill when

- The task involves thread synchronization or main thread dispatch.
- The user needs to safely access Unity APIs from worker threads.

## Path resolution

1. Source: Assets/F8Framework/Runtime/Utility/UnityThread/

## Sources of truth

- Source directory: Assets/F8Framework/Runtime/Utility/UnityThread

## Key capabilities

- Main thread action queue
- Thread-safe Unity API access
- Synchronization context management
- Background-to-main thread dispatch

## Workflow

1. Import `F8Framework.Core`. Capture `UnityThreadSync.Instance` on the Unity main thread. Its first initialization creates a GameObject and stores the current SynchronizationContext.
2. Call `PostToUnityThread(Action<object>)` on that captured instance from a worker. The callback runs later on Unity's thread. Use a timeout while verifying dispatch.
3. `SendToUnityThread` blocks the sender. Avoid waiting synchronously on that worker from Unity.
4. Use a coroutine-only implementation on targets without managed threads.

```csharp
// Run on Unity's main thread in play mode.
var dispatcher = UnityThreadSync.Instance;
int main = System.Threading.Thread.CurrentThread.ManagedThreadId;
var task = System.Threading.Tasks.Task.Run(() =>
    dispatcher.PostToUnityThread(_ =>
        UnityEngine.Debug.Assert(System.Threading.Thread.CurrentThread.ManagedThreadId == main)));
```

Observe worker exceptions separately. Task completion means the callback was queued. Verify that it actually ran before finishing the test.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| Crash from background thread | Direct Unity API access | Dispatch to main thread first |
| Action not executing | First use from a worker, or a blocked Unity loop | Capture UnityThreadSync.Instance on the active main thread and keep pumping frames |
| WebGL thread crash | Multi-threading not supported | Avoid threads on WebGL |

## Output checklist

- Thread model determined.
- Main thread dispatch properly configured.
- Unity API access only on main thread.
