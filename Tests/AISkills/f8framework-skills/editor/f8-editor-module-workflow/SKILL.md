---
name: f8-editor-module-workflow
description: Use when working with Module editor tools — right-click context menu for creating Module, ModuleMono, StaticModule, and ActivityModule templates in F8Framework.
---

# Module Editor Workflow



## Use this skill when

- The task involves creating new module template files via Editor context menu.
- The user asks about the right-click create module feature.

## Path resolution

1. Editor code: Assets/F8Framework/Editor/Module

## Sources of truth

- Editor module: Assets/F8Framework/Editor/Module
- Test docs: Assets/F8Framework/Tests/Module/README.md

## Key editor features

| Feature | Description |
|---------|-------------|
| **Create Module** | Right-click → F8 Module Center → Create Module template (ModuleSingleton) |
| **Create ModuleMono** | Right-click → F8 Module Center → Create ModuleMono template (ModuleSingletonMono) |
| **Create StaticModule** | Right-click → F8 Module Center → Create StaticModule template |
| **Create ActivityModule** | Right-click → F8 Module Center → Create ActivityModule template for activity state logic |

## Workflow

1. Right-click on a project folder.
2. Select `Assets/（F8模块中心功能）` and choose the desired template.
3. Name the generated script file.
4. Implement the generated lifecycle or state methods.
5. For Module and ModuleMono use `ModuleCenter.CreateModule<T>()` after initialization. Keep the refresh attributes for the update loops you need. StaticModule and ActivityModule have their own registries. Static subclasses are discovered at first initialization. Access an activity through its generated `Instance` before `ActivityModule.EnterGameAllModules()`. Pair each registry's enter and quit calls, and implement the activity conditions because the template returns false.

For unattended generation load `Editor/Module/{Module,ModuleMono,StaticModule,ActivityModule}Template.cs.txt` as TextAssets under the framework root. Expand `#SCRIPTNAME#`, `#ROOTNAMESPACEBEGIN#`, `#ROOTNAMESPACEEND#` and `#NOTRIM#`. Validate the type name and target path, check for collisions, and compile the expanded source. Avoid interactive script naming during batch runs.

## Output checklist

- Template created with correct base class.
- Interface methods populated.
- Module registered in startup code.
