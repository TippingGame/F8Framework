---
name: f8-features-hybridclr-workflow
description: Use when implementing or troubleshooting HybridCLR feature workflows — C# code hot update integration in F8Framework.
---

# HybridCLR Feature Workflow

> Initialize the F8 host before runtime asset access. Package verification and editor prebuild are separate steps that run outside the gameplay lifecycle.


## Use this skill when

- The task is about C# code hot update via HybridCLR.
- The user asks about assembly hot loading, AOT metadata, or hot update code deployment.

## Path resolution

1. Prefer project source at Assets/F8Framework.
2. For usage docs, read: Assets/F8Framework/Tests/HybridCLR/README.md

## Sources of truth

- Runtime code in the separate `com.code-philosophy.hybridclr` package under `Runtime/RuntimeApi.cs`. Resolve packages via Unity Package Manager or the matching local source directory.
- Editor package entry points in `Editor/Commands/PrebuildCommand.cs` and `Editor/Installer/InstallerController.cs`. Check `Data~/hybridclr_version.json` for the native dependency tags.
- F8 integration template in `Assets/F8Framework/Editor/F8Helper/F8Helper.cs`, method `GenerateCopyHotUpdateDll`.
- Test docs: Assets/F8Framework/Tests/HybridCLR

## Key concepts

| Concept | Description |
|---------|-------------|
| HybridCLR | Open-source C# hot update solution for Unity IL2CPP. |
| Hot Update Assembly | User C# assemblies that can be updated without rebuilding the app. |
| AOT Metadata | Ahead-of-Time compiled metadata that must be supplemented for hot update types. |
| Interpreter | Runtime C# interpreter integrated into IL2CPP for executing hot update code. |

## Workflow

1. Verify the package identity and version. Installing the managed package is only the first step. Use the HybridCLR Installer for matching native IL2CPP dependencies. Never transplant a native runtime generated for a different Unity release.
2. Define a hot-update asmdef with an entry point, include it in HybridCLR settings, and keep the host and required dependencies available on the AOT side. The host must not depend statically on the hot-update assembly.
3. F8 ships the body of `GenerateCopyHotUpdateDll` commented out. Selecting that menu alone does not generate files. After package installation, implement the selected prebuild and copy steps in a project-owned editor script or enable the corresponding template. Use `HybridCLR.Editor.Commands.PrebuildCommand.GenerateAll()` for the HybridCLR-only path. A combined build has separate prerequisites in the Obfuz skill.
4. Use `HybridCLR.Editor.SettingsUtil.GetHotUpdateDllsOutputDirByTarget(target)` for hot assemblies and `GetAssembliesPostIl2CppStripDir(target)` for stripped AOT files from this build. Check each input exists and is nonempty. Copy only owned outputs to a dedicated folder.
5. Follow the F8 naming convention exactly. `My.Game.dll` becomes `My.Game.bytes`, asset key `My.Game`. AOT `mscorlib.dll` becomes `mscorlib.dllby.bytes`, key `mscorlib.dllby`. Regenerate the asset map and bundles after staging. Ensure the bytes reach the target via built-in resources or HotUpdateManager.
6. In an IL2CPP player, after F8 asset initialization and update completion, load AOT metadata before loading dependent hot DLLs. Import `F8Framework.Launcher`, `HybridCLR`, `UnityEngine` and `F8Framework.Core`. This sample uses synchronously available assets.

```csharp
#if ENABLE_IL2CPP && !UNITY_EDITOR
foreach (string aotDllName in aotDllList)
{
    var asset = FF8.Asset.Load<TextAsset>(aotDllName + "by");
    if (asset == null || asset.bytes.Length == 0)
        throw new System.IO.FileNotFoundException(aotDllName);
    var code = RuntimeApi.LoadMetadataForAOTAssembly(asset.bytes, HomologousImageMode.SuperSet);
    if (code != LoadImageErrorCode.OK)
        throw new System.InvalidOperationException(aotDllName + " " + code);
}
var patch = FF8.Asset.Load<TextAsset>(hotAssemblyName);
if (patch == null || patch.bytes.Length == 0)
    throw new System.IO.FileNotFoundException(hotAssemblyName);
System.Reflection.Assembly.Load(patch.bytes);
Util.Assembly.SetDomainAssemblies(System.AppDomain.CurrentDomain.GetAssemblies());
#endif
```

7. In the Editor look up already loaded assemblies, avoiding duplicate loads. In HybridCLR 8.11.0 the editor implementation of `LoadMetadataForAOTAssembly` unconditionally returns `OK`. Treat a managed compile or a Mono load-from-bytes test as a compatibility check only.
8. For end-to-end validation, run an IL2CPP build with matching native dependencies, log the metadata return codes, and verify an observable changed result after installing a versioned patch without replacing the player.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| TypeLoadException | Missing AOT metadata | Regenerate AOT metadata and include in build |
| Assembly load fails | DLL not found or corrupt | Verify DLL path and re-download |
| IL2CPP build fails | HybridCLR not properly installed | Reinstall HybridCLR, check Unity version compatibility |

## Cross-module dependencies

- **HotUpdateManager**: Downloads and version-manages hot update DLLs.
- **AssetManager**: Hot update DLLs can be packaged as AssetBundle resources.

## Output checklist

- HybridCLR installed and configured.
- Hot update assemblies defined.
- AOT metadata generated.
- Validation status and remaining risks.
