# F8Framework 自动化测试

在 Unity 编辑器退出运行模式后，打开 **开发工具 → 自动化测试**。建议修改框架后点一次 **执行全部测试**。当前项目使用 Unity 2021.3.15f1 和 Unity Test Framework 1.1.31。菜单和资源测试需要 Test Framework 1.1 或更高版本，可在 Package Manager 中安装。通过 Git URL 安装框架时，请在项目的 `Packages/manifest.json` 的 `testables` 列表中加入 `com.tippinggame.f8framework`，使 Unity 能发现包内测试。

| 菜单 | 执行范围 |
| --- | --- |
| 执行全部测试 | 依次运行已登记的 EditMode 和 PlayMode 程序集，两阶段共用一份报告 |
| 执行 EditMode 测试 | 编辑器管线与配置源、Excel 导表 |
| 执行 PlayMode 测试 | 资源加载 |
| 各模块测试 | 单独运行某个模块。灰色的「待接入」项没有测试，不计入总数 |
| 查看测试报告 | 查看最近一次 F8 自测，按名称搜索、仅看未通过的用例、重新运行或定位 JSON |
| 打开 Unity Test Runner | 在 Unity 原生窗口选中单条测试后，点击 Run Selected |

## 读报告

测试结束后，Console 会输出带有 `[F8 自测]` 的汇总。`Library/F8Tests/Reports/latest.json` 保存最近一次由 **F8 菜单或报告窗口** 启动的结果。下一次完成会覆盖它，清理 Library 也会删除它。原生 Test Runner 和 MCP 直接运行测试时各自返回结果。

报告按模块和模式分组，列出用例名称、耗时、状态及失败堆栈。缺少已登记的程序集、没有用例、运行异常会提示错误。只有全部用例通过且没有错误才算成功。部分异常分支测试会用 `LogAssert.Expect` 验证预期日志，请以报告判定结果。

## 接入新模块

1. 参考 [资源加载测试](../../Tests/AssetManager/PlayMode/README.md)，在对应模块的测试目录创建测试程序集。启用 Test Assemblies 并引用被测程序集。EditMode 测试将平台设为 Editor，PlayMode 测试保留独立的运行时测试程序集。
2. 同步逻辑用 `[Test]`，需要跨帧时用 `[UnityTest]`。等待应有超时，测试结束时释放资源并恢复改动的静态状态。
3. 在 [F8TestMenu.cs](F8TestMenu.cs) 的 `Modules` 登记模块名、模式与程序集名。程序集名不带 `.dll`。同一模块有两种模式时登记两行。全量、按模式和报告窗口的单独运行都会读取这张表。
4. 在同一文件删除对应的占位菜单及校验属性，仿照下面的例子添加正式入口。用单模块和全量测试各验证一次，确认报告出现预期用例。

以事件系统为例，假设测试程序集名为 `F8Framework.Event.PlayModeTests`，在 `Modules` 数组中加入一行。

```csharp
("事件系统", TestMode.PlayMode, "F8Framework.Event.PlayModeTests"),
```

在 `F8TestMenu` 内增加菜单方法。

```csharp
[MenuItem(Module + "事件系统", false, 13)]
private static void RunEvents() => F8TestRunner.Start(module: "事件系统");
```
