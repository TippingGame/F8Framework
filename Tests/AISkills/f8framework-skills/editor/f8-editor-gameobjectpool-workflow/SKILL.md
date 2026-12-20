---
name: f8-editor-gameobjectpool-workflow
description: Use when working with GameObjectPool editor tools — preload pool Inspector, PoolsPreset ScriptableObject creation in F8Framework.
---

# GameObjectPool Editor Workflow



## Use this skill when

- The task involves configuring preload pools in the Inspector.
- The user asks about PoolsPreset ScriptableObject or pool setup in Editor.

## Path resolution

1. Editor code: Assets/F8Framework/Editor/GameObjectPool

## Sources of truth

- Editor module: Assets/F8Framework/Editor/GameObjectPool
- Test docs: Assets/F8Framework/Tests/GameObjectPool/README.md

## Key editor features

| Feature | Description |
|---------|-------------|
| **Preload Pool Inspector** | Configure pool size, capacity, and prefab references visually |
| **PoolsPreset Asset** | ScriptableObject defining a set of pools to install at startup |

## Workflow

1. In the Project window use `Assets/（F8预加载对象池）/（PoolsPreset.asset）`. The editor script opens interactive naming. For unattended runs create a `ScriptableObject.CreateInstance<PoolsPreset>()` and use `AssetDatabase.CreateAsset` with a fresh path when persistence is required.
2. Each row needs an enabled flag, prefab, positive capacity and preload size. `Presets` is read-only. Edit the serialized `_poolPresets` array with `SerializedObject`. Set its row fields `_enabled`, `_prefab`, `_capacity`, `_preloadSize`, then call `ApplyModifiedProperties()`. Reopen and compare the runtime properties.
3. Install at runtime: `FF8.GameObjectPool.InstallPools(poolsPreset)`.
4. Alternatively, configure pools via code with `PopulatePool()` and `SetCapacity()`.
5. Use the Inspector to adjust pool settings visually during development. `InstallPools` skips disabled entries and clamps preload to the range 0 through capacity. Verify a spawn and despawn in Play Mode separately from the asset check.

## Output checklist

- PoolsPreset configured with appropriate prefabs.
- Pool sizes tuned for target scene.
- Inspector validation passed.
