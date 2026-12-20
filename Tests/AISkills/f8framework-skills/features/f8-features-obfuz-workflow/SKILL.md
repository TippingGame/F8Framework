---
name: f8-features-obfuz-workflow
description: Use when implementing or troubleshooting Obfuz feature workflows — code obfuscation and protection in F8Framework.
---

# Obfuz Feature Workflow

> Package setup and editor compilation run outside gameplay. Initialize F8 before using runtime modules in a game launcher.


## Use this skill when

- The task is about code obfuscation or protection using Obfuz.
- The user asks about protecting compiled assemblies from reverse engineering.
- The task includes Obfuz + HybridCLR integration or hot-update DLL obfuscation.

## Path resolution

1. Prefer project source at Assets/F8Framework.
2. For usage docs, read both:
   - `Assets/F8Framework/Tests/Obfuz/README.md`
   - `Assets/F8Framework/Tests/Obfuz/README_EN.md`
3. If docs need updates, keep the Chinese and English README files aligned.

## Sources of truth

- Test docs: `Assets/F8Framework/Tests/Obfuz`
- Launcher/build integration points:
  - `Assets/F8Framework/Editor/F8Helper/F8Helper.cs`
  - hot-update entry `LoadDll.cs` in the target project
- Resolve the separate `com.code-philosophy.obfuz` package. Inspect `Editor/Settings/AssemblySettings.cs` and `Editor/Settings/ObfuzSettings.cs` for actual field names.
- For combined builds also locate `com.code-philosophy.obfuz4hybridclr` via the project package registry or embedded sources. The extension is optional and has no fixed Assets path.

## Key settings and integration points

| Item | Guidance |
|------|----------|
| Obfuz import | Import Obfuz first from `https://github.com/focus-creative-games/obfuz.git`. |
| `AssembliesToObfuscate` | Add `Assembly-CSharp`, `F8Framework.Core`, `F8Framework.Launcher`, `F8Framework.F8ExcelDataClass`. |
| `NonObfuscatedButReferencingObfuscatedAssemblies` | Add `F8Framework.Core.Editor`, `F8Framework.Tests`, `F8Framework.ExcelData.Runtime`. Keep `F8Framework.ExcelData.Runtime` out of `AssembliesToObfuscate`. |
| HybridCLR prebuild | Replace the HybridCLR-only prebuild command with `Obfuz4HybridCLR.PrebuildCommandExt.GenerateAll();`. |
| Encryption init | For a combined hot-update build, arrange initialization in the AOT host before loading dependent assemblies. Use the generated code from the installed package. |
| API compatibility | Check the active target profile when compilation fails. The F8 integration sample recommends `.NET Framework` for compatibility issues. |

## Workflow

1. Verify package identity and version before editing the project. For Obfuz 3.1.0 the C# fields on `Obfuz.Settings.AssemblySettings` use lower camel case, `assembliesToObfuscate` and `nonObfuscatedButReferencingObfuscatedAssemblies`.
2. Validate the documented sets against assemblies in the actual build. Exclude absent tests. Check additional game modules referencing selected assemblies. Ensure the two lists are disjoint. In 3.1.0 `GetAssembliesToObfuscate()` may include `Obfuz.Runtime` automatically. `GetObfuscationRelativeAssemblyNames()` also includes non-obfuscated readers.
3. Inventory reflection, serialization and entry points used by F8. Verify preservation of required types and members using the installed package's annotation support. Check save and configuration round trips.
4. For an Obfuz-only deployment use the package's initialization and generation workflow. Keep generated secrets out of source control. For a combined HybridCLR deployment, first resolve duplicate `dnlib.dll` imports using the integration package's supported setup. Two files can have identical assembly identities and different contents. Confirm the `Obfuz4HybridCLR.Editor` extension is installed before referencing its types.
5. In combined builds the F8 `GenerateCopyHotUpdateDll` template is disabled by default. Activate the intended prebuild path only. Verify `Obfuz4HybridCLR.PrebuildCommandExt.GenerateAll()` and the output path against the installed extension. Check expected files on disk before redirecting any DLL copy.
6. Record managed compilation and settings checks separately from a real transformed player. Verify that the built player starts and that F8 configuration, reflection, saves and hot loads still work on the target.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| API compatibility errors | Compatibility level is too low | Switch `Api Compatibility Level` to `.NET Framework` |
| `F8Framework.ExcelData.Runtime` references obfuscated `F8Framework.Core` | Excel Runtime is non-obfuscated but missing from Obfuz's referencing-assembly list | Add `F8Framework.ExcelData.Runtime` to `NonObfuscatedButReferencingObfuscatedAssemblies`; do not add it to both assembly lists |
| F8Framework code breaks after obfuscation | Too many framework assemblies are obfuscated | Try setting all F8Framework assemblies to non-obfuscated first, then narrow scope |
| Real-time Excel loading fails | Obfuz affects runtime config loading path | Use `FF8.Config.RuntimeLoadAll()` for runtime Excel reload |
| `GeneratedEncryptionVirtualMachine.cs` init error | Generated file path is wrong | Fix the path in the `ObfuzSettings` window |
| HybridCLR hot-update DLL not found | F8Helper prebuild/output path not switched to Obfuz | Use `Obfuz4HybridCLR.PrebuildCommandExt.GenerateAll()` and the obfuscated output-path branch |

## Cross-module dependencies

- **HybridCLR**: Required when hot-update DLLs also need Obfuz processing.
- **Build/F8Helper**: Verify explicit integration with the prebuild pipeline before relying on F8 menu actions.
- **ExcelTool / Config**: Real-time Excel reload may need `FF8.Config.RuntimeLoadAll()` after integration.

## Output checklist

- Obfuz import path confirmed.
- Obfuscation target assemblies defined.
- Non-obfuscated referencing assemblies defined.
- HybridCLR integration points updated when applicable.
- Encryption initialization location confirmed.
- Build test passed with obfuscation.
- Validation status and remaining risks.
