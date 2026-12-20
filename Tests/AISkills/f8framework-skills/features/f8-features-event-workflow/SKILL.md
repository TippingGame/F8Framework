---
name: f8-features-event-workflow
description: Use for F8Framework event dispatch, listener lifecycle, EventDispatcher and strongly typed event parameters with zero through seven arguments.
---

# Event Feature Workflow

> **⚠️ IMPORTANT**: Before using this feature, you **MUST** formally initialize F8Framework in the launch sequence. Ensure `ModuleCenter.Initialize(this);` has run first, then create the required module, for example `FF8.Message = ModuleCenter.CreateModule<MessageManager>();`.


## Use this skill when

- The task is about event/message dispatching and listening.
- The user asks about decoupled communication between components.
- The user needs EventDispatcher auto-cleanup on UI or entities.
- Troubleshooting event dead loops or missing callbacks.

## Path resolution

1. Prefer project source at Assets/F8Framework.
2. If F8Framework is installed as a package, use Packages/com.tippinggame.f8framework.
3. For usage docs, read: Assets/F8Framework/Tests/Event/README.md

## Sources of truth

- Runtime module: Assets/F8Framework/Runtime/Event
- Editor module: Assets/F8Framework/Editor/Event
- Test docs: Assets/F8Framework/Tests/Event

## Key classes and interfaces

| Class | Role |
|-------|------|
| `MessageManager` | Core module. Access via `FF8.Message`. Global event bus. |
| `EventDispatcher` | Subscription tracker owned by BaseView or ordinary game objects. |

## API quick reference

### Listener lifecycle

Check the project's event registry before choosing IDs. F8 reserves 10000 through 10013 for application and SDK events. Each ID has one signature across all enum types and raw integer listeners. Define a separate int-backed enum for game events.

```csharp
using F8Framework.Core;
using F8Framework.Launcher;

public enum JourneyEvent
{
    Loot = 81001,
    Ready = 81002
}

// Register after the launcher initializes FF8.Message. Pair Start and Stop once per session.
public sealed class LootCounter
{
    public int Total { get; private set; }
    public void Start()
    {
        FF8.Message.AddEventListener<JourneyEvent, int, string>(JourneyEvent.Loot, OnLoot, this);
    }
    public void Award()
    {
        FF8.Message.DispatchEvent(JourneyEvent.Loot, 3, "gold");
    }
    public void Stop()
    {
        FF8.Message.RemoveEventListener<JourneyEvent, int, string>(JourneyEvent.Loot, OnLoot, this);
    }
    private void OnLoot(int count, string item)
    {
        if (item == "gold") Total += count;
    }
}

// BaseView derives from ComponentBind and owns an EventDispatcher.
// The view's convenience methods take enums. Use EventDispatcher directly for integer IDs.
public sealed class LootPanel : BaseView
{
    protected override void OnAdded(int uiId, object[] args = null)
    {
        AddEventListener<JourneyEvent, int, string>(JourneyEvent.Loot, OnLoot);
    }
    private void OnLoot(int count, string item)
    {
        LogF8.Log(item + " +" + count);
    }
}
```

After initialization create one counter, call `Start()` then `Award()`, and expect a total of 3. Call `Stop()`, award again, and expect the same total. The view's dispatcher is cleared before `OnBeforeRemove()`. An independently owned `EventDispatcher` needs an explicit `Clear()`.

### Typed payloads and allocation limits

Use `FF8.Message.DispatchEventAsync(JourneyEvent.Loot, 3, "gold")` to spread delivery. For raw integer IDs the equivalent registration is `FF8.Message.AddEventListener<int, string>(81001, OnLoot, this)`. Register only one version per callback. The fixed-arity overloads avoid an object array for parameters. Dispatch still allocates a target queue and async dispatch can capture arguments. Profile the complete path before promising zero allocations.

## Workflow

1. Reserve a separate project range outside the IDs listed in Runtime/Event/MessageEvent.cs.
2. Choose pattern: global `FF8.Message` or `EventDispatcher` tracker.
3. For UI/entity classes, prefer `EventDispatcher` for automatic cleanup.
4. Use the strongly typed overload matching the event payload size; the event module now supports 0~7 fixed parameters.
5. To spread callback cost, use `DispatchEventAsync(...)`. One queued listener runs per coroutine step. An idle queue starts immediately and can invoke the first callback inline.
6. Supply a live owner as the last parameter to `AddEventListener`. Use exactly the same ID, callback, payload types and owner when removing it. A destroyed Unity handle skips dispatch, but the subscription can remain in the list. Explicitly remove listeners at teardown, particularly for pooled panels and ordinary C# objects. Reserve `RemoveEventListener(id)` for clearing **all** subscribers to an ID.
7. The framework has built-in dead-loop prevention.
8. Use the Event System Monitor editor window to debug active listeners.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| Event not received | Listener added after dispatch | Ensure listener registration before dispatch |
| Dead loop warning | Event A dispatches Event B which dispatches Event A | Break the cycle, use intermediate state |
| Memory leak | Listeners still referenced | Pair registration with removal, or call the owning EventDispatcher's cleanup. Test opening and closing twice. |
| Wrong callback signature | Params mismatch | Match the overload exactly: `void()`, `void(T1)`, `void(T1,T2)` ... `void(T1,T2,T3,T4,T5,T6,T7)` |

## Cross-module dependencies

- **UI**: BaseView owns an EventDispatcher for cleanup on removal.
- **Timer**: Application focus events used by Timer module.

## Output checklist

- Event ID enum defined with proper range.
- Listener pattern selected (global / EventDispatcher).
- Files changed and why.
- Validation status and remaining risks.
