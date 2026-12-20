---
name: f8-features-timer-workflow
description: Use when implementing or troubleshooting Timer feature workflows — Timer, FrameTimer, server time sync, extensions, pause/resume in F8Framework.
---

# Timer Feature Workflow

> **⚠️ IMPORTANT**: Before using this feature, you **MUST** formally initialize F8Framework in the launch sequence. Ensure `ModuleCenter.Initialize(this);` has run first, then create the required module, for example `FF8.Timer = ModuleCenter.CreateModule<TimerManager>();`.


## Use this skill when

- The task is about timers, frame-based timers, delayed actions, or server time sync.
- The user asks about pause/resume, repeat actions, or application focus handling.

## Path resolution

1. Prefer project source at Assets/F8Framework.
2. For usage docs, read: Assets/F8Framework/Tests/Timer/README.md

## Sources of truth

- Runtime module: Assets/F8Framework/Runtime/Timer
- Test docs: Assets/F8Framework/Tests/Timer

## Key classes and interfaces

| Class | Role |
|-------|------|
| `TimerManager` | Core module. Access via `FF8.Timer`. |

## API quick reference

### Complete owner-scoped example

Attach this script to a GameObject and call `Begin()` after timer initialization. Keep the host enabled and verify the three ticks and one completion in the log. Disable the host early to verify cancellation.

```csharp
using F8Framework.Core;
using F8Framework.Launcher;
using UnityEngine;

public sealed class PanelTimer : MonoBehaviour
{
    private TimerManager timers;
    private int id, frameId;
    public void Begin()
    {
        Cancel();
        timers = FF8.Timer;
        id = timers.AddTimer(this, 1f, 1f, 3,
            () => LogF8.Log("tick"),
            () => { id = 0; LogF8.Log("done"); },
            ignoreTimeScale: false);
        frameId = timers.AddTimerFrame(this, 5f, 5f, 1, null,
            () => { frameId = 0; LogF8.Log("five frames"); });
    }

    private void OnDisable() => Cancel();
    public void Cancel()
    {
        if (id != 0) timers.RemoveTimer(id);
        if (frameId != 0) timers.RemoveTimer(frameId);
        id = frameId = 0;
    }
}
```

### Other overloads

- For an unscaled one-shot use `FF8.Timer.AddTimer(this, 1f, onComplete, ignoreTimeScale: true)`. For a frame delay use `FF8.Timer.AddTimerFrame(this, 5f, onComplete)`.
- The extension `this.AttachTimerF8(1f, onComplete: onComplete, onUpdate: onTick, ignoreTimeScale: true)` invokes the tick before completion. Other MonoBehaviour helpers include `DelayTimerF8`, `IntervalTimerF8`, `RepeatTimerF8` and `UntilTimerF8`.
- `Pause(id)`, `Resume(id)` and `Restart(id)` operate on one timer. Omitting the ID or passing zero affects every timer. `RemoveTimer(id)` marks an entry for later removal.
- Call `FF8.Timer.AddListenerApplicationFocus()` once after MessageManager initialization when all timers should stop on focus loss.
- Pass UTC Unix milliseconds to `SetServerTime(long)` before using `GetServerTime()`. `GetTime()` returns a long in wall-clock milliseconds since initialization, independent of time scale.

## Workflow

Check both `Runtime/Timer/TimerManager.cs` and `Runtime/Extensions/F8Exts/F8TimerExts.cs` before choosing a positional overload.

- `AddTimer(owner, 12f, onComplete)` fires once after 12 scaled seconds. Keep the returned ID and call `RemoveTimer(id)` when leaving the state, including when the owner survives or is pooled.
- In the full overload, `delay` controls the first tick. Zero schedules it on the first update, even when scaled delta time is zero. The example above ticks at 1, 2 and 3 seconds. A long frame can deliver several ticks.
- The second argument of `AddTimer(duration, bool, callback)` is `isLoop`. In `AttachTimerF8`, the completion callback precedes the update callback and the first boolean also selects looping. Use named arguments.
- Infinite timers call their tick callback. `RemoveTimer` cancels without running the completion callback, including when the `UntilTimerF8` condition becomes true. Perform essential cleanup explicitly.

1. Choose timer type: time-based (`AddTimer`) or frame-based (`AddTimerFrame`).
2. Use extension methods for common patterns (delay, interval, repeat, until).
3. Pass `this` as owner for auto-cleanup when MonoBehaviour is destroyed.
4. Use `ignoreTimeScale: true` for UI timers that should work during pause.
5. Set up `AddListenerApplicationFocus()` for mobile pause handling.
6. For online games, sync with `SetServerTime()`.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| Timer continues after object destroyed | Missing owner reference | Pass `this` as owner |
| Timer not ticking during pause | `ignoreTimeScale` is false | Set `ignoreTimeScale: true` |
| Server time drift | Network latency | Re-sync periodically |

## Cross-module dependencies

- **Event**: Uses ApplicationFocus event for auto-pause.

## Output checklist

- Timer type and pattern selected.
- Owner set for auto-cleanup.
- TimeScale handling configured.
- Validation status and remaining risks.
