---
name: f8-features-fsm-workflow
description: Use when implementing or troubleshooting FSM feature workflows — finite state machines, state transitions, blackboard data, and FSM groups in F8Framework.
---

# FSM Feature Workflow

> **⚠️ IMPORTANT**: Before using this feature, you **MUST** formally initialize F8Framework in the launch sequence. Ensure `ModuleCenter.Initialize(this);` has run first, then create the required module, for example `FF8.FSM = ModuleCenter.CreateModule<FSMManager>();`.


## Use this skill when

- The task is about state machine construction, transition flow, and update loop.
- The user asks about FSMState, FSMSwitch, blackboard, or FSM groups.
- Troubleshooting state transition failures or update loop issues.

## Path resolution

1. Prefer project source at Assets/F8Framework.
2. If F8Framework is installed as a package, use Packages/com.tippinggame.f8framework.
3. For usage docs, read: Assets/F8Framework/Tests/FSM/README.md

## Sources of truth

- Runtime module: Assets/F8Framework/Runtime/FSM
- Test docs: Assets/F8Framework/Tests/FSM

## Key classes and interfaces

| Class | Role |
|-------|------|
| `FSMManager` | Core module. Access via `FF8.FSM`. Creates, finds, destroys FSMs. |
| `IFSM<T>` | FSM interface. Owner type `T` is the owner object type. |
| `FSMState<T>` | Abstract state base. Override lifecycle methods. |
| `FSMSwitch<T>` | Abstract transition condition. Override `SwitchFunction()`. |
| `Blackboard` | Key-value data store shared across states in a FSM. |
| `FSMBase` | Non-generic base class for FSM collections. |

## API quick reference

### Complete switch and blackboard example

Create this object after the launcher initializes FSMManager, call `Signal()`, then check `IsReady` after the next module update. `Reset()` re-enters the default state immediately. Dispose before module teardown.

```csharp
using System;
using F8Framework.Core;
using F8Framework.Launcher;

public sealed class Readiness : IDisposable
{
    private readonly string id = "Readiness." + Guid.NewGuid().ToString("N");
    private IFSM<Readiness> machine;

    public Readiness()
    {
        var waiting = new Waiting();
        waiting.AddSwitch(new Signaled(), typeof(Ready));
        machine = FF8.FSM.CreateFSM(id, this, "Loading", new Blackboard(), waiting, new Ready());
        machine.DefaultState = waiting;
        machine.ChangeToDefaultState();
    }

    public bool IsReady => machine?.CurrentState is Ready;
    public void Signal() => machine.Blackboard.SetValue("done", true);
    public void Reset() => machine.ChangeState<Waiting>();

    public void Dispose()
    {
        if (machine == null) return;
        FF8.FSM.DestoryFSM<Readiness>(id);
        machine = null;
    }

    private abstract class State : FSMState<Readiness>
    {
        public override void OnStateUpdate(IFSM<Readiness> fsm) { }
        public override void OnStateLateUpdate(IFSM<Readiness> fsm) { }
        public override void OnStateFixedUpdate(IFSM<Readiness> fsm) { }
        public override void OnStateExit(IFSM<Readiness> fsm) { }
    }
    private sealed class Waiting : State
    {
        public override void OnStateEnter(IFSM<Readiness> fsm) => fsm.Blackboard.SetValue("done", false);
    }
    private sealed class Ready : State
    {
        public override void OnStateEnter(IFSM<Readiness> fsm) { }
    }
    private sealed class Signaled : FSMSwitch<Readiness>
    {
        public override bool SwitchFunction(IFSM<Readiness> fsm) => fsm.Blackboard.GetValue<bool>("done");
    }
}
```

### Additional APIs

- Blackboard keys support `HasValue`, `RemoveValue` and `Clear`. Subscribe with `RegisterValueChanged<T>(Action<string,T>)` and `RegisterValueRemoved(Action<string>)`. Pair them with `UnregisterValueChanged<T>` and `UnregisterValueRemoved` when exiting.
- Look up machines with `FF8.FSM.GetFSM<Readiness>(id)`, `HasFSM<Readiness>(id)` or `GetAllFSMs()`. A named group's members can be inspected with `PeekFSMGroup("Loading", out var group)` and moved with `SetFSMGroup<Readiness>(id, groupName)`.
- `RemoveFSMGroup` removes an index and detaches its members. The machines continue running. Reserve `DestoryAllFSM` for global teardown.

## Workflow

1. Define states by inheriting `FSMState<T>` with desired owner type.
2. Define transition conditions by inheriting `FSMSwitch<T>`.
3. Wire switches to states with `state.AddSwitch(switch, targetStateType)`.
4. Create FSM via `FF8.FSM.CreateFSM<T>()` passing all states.
5. Set default state and call `ChangeToDefaultState()`.
6. Use Blackboard for shared data across states.
7. Use FSM groups for managing related FSMs together.

### Lifecycle checks for automation

- Pass `new Blackboard()` explicitly when states read shared data. The short creation overloads leave `Blackboard` null. State classes are keyed by type, so each type can appear once per machine.
- `ChangeState<T>()` changes synchronously. Re-entering the same state calls exit then enter again. This works for resetting an idle hint timer when each move restarts its countdown. Cancel the previous timer in `OnStateExit`.
- Automatic switches are evaluated before the current state's update when `ModuleCenter.Update()` runs. Test delayed transitions by advancing the player loop. An immediate assertion after setting a flag can be too early.
- On teardown call `DestoryFSM<T>(name)` once and discard your handle. Machines return to `ReferencePool` and may be reused. A stale reference can later belong to a different owner.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| State not changing | Switch condition never returns true | Debug `SwitchFunction` logic |
| Null owner | Owner destroyed before FSM | Destroy FSM when owner is destroyed |
| Duplicate FSM name | Same name used for multiple FSMs | Use unique names per FSM |

## Cross-module dependencies

- None — FSM is self-contained. Can reference any module from within states.

## Output checklist

- States and switches defined.
- FSM created with correct owner type.
- Blackboard data flow documented.
- Validation status and remaining risks.
