---
name: f8-tools-assembly-reflection-workflow
description: Use when working with Assembly Reflection tools — type discovery, reflection utilities, and assembly scanning in F8Framework.
---

# Assembly Reflection Tools Workflow



## Use this skill when

- The task involves runtime type discovery, reflection, or assembly scanning.
- The user needs to find types by attribute, interface, or name pattern.

## Path resolution

1. Source: Assets/F8Framework/Runtime/Utility/Assembly.cs (~60KB)

## Sources of truth

- Source file: Assets/F8Framework/Runtime/Utility/Assembly.cs

## Key capabilities

- Scan all loaded assemblies for types
- Find types implementing specific interfaces
- Find types with specific attributes
- Type name and namespace queries
- Cached reflection for performance

## Workflow

1. Import `F8Framework.Core`. Query a fully qualified type name, e.g. `Util.Assembly.GetType(typeof(MyConfig).FullName)`. Guard the null result. For nested types, use `FullName` to preserve the CLR separator.
2. To find implementations only in one assembly use `Util.Assembly.GetDerivedTypes<IMyService>(typeof(MyService).Assembly)`.
3. This helper captures a snapshot of loaded assemblies. After loading additional assemblies, refresh with `Util.Assembly.SetDomainAssemblies(System.AppDomain.CurrentDomain.GetAssemblies())`. The name lookup iterates the snapshot on every call.
4. For AOT builds preserve types referenced only by reflection. Check that the expected type and member resolve in a player build.

## Output checklist

- Reflection query defined.
- Assembly scanning scope appropriate.
- Cache behavior understood.
