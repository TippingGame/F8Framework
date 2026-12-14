# 资源加载系统 PlayMode 测试

在 **开发工具 → 自动化测试 → 各模块测试 → 资源加载** 启动。通过 **查看测试报告** 检查结果。也可以在 Unity Test Runner 的 PlayMode 页签选择 `F8Framework.AssetManager.PlayModeTests` 运行指定用例。全量回归和模块接入方式见[自动化测试说明](../../../Editor/Automation/README.md)。

| 测试类 | 重点 |
| --- | --- |
| ResourcesManagerPlayModeTests | 并发与引用计数、同步读取插入异步加载、等待者、按对象卸载、重复释放、回调重入和异常、批量清理、模块关闭 |
| AssetManagerPlayModeTests | 公开接口的回调顺序和次数、同名多路径、编辑器模式、无效索引、缓存命中、目录等待、默认释放和批量卸载 |
| AssetBundleLoaderPlayModeTests | 主包先完成、共享依赖、同包多资源、直接异步读取、重新持有、原生卸载中重载及再次释放、缺失资源和模块关闭 |

Resources 测试使用框架自带的 `GameVersion` 和 `ResourceMap` 文本资源。对 Resources 调用默认卸载会释放引用，零引用对象可留在缓存中。传入 `true` 或执行 `UnloadUnused` 才清理缓存。提前释放时应先完成加载通知，已释放的句柄仍应结束协程和 await 等待。

编辑器进入 PlayMode 前，`IPrebuildSetup` 会将 Fixtures 中的预制体、文本和共享物理材质打成两个小包，输出至 `Library/F8Tests/AssetBundles/<平台>`。无需业务包、网络或指定场景。测试只临时替换内存中的配置、路径和索引，结束后恢复。当前覆盖编辑器内的本地加载，远程下载与真机行为需另行验证。

# Asset Manager PlayMode Tests

In Unity Test Runner, select PlayMode and run `F8Framework.AssetManager.PlayModeTests`. The F8 automation menu can also run the resource module and display the latest report.

The tests cover public API callbacks, shared requests, early release, coroutine and await completion, reentrancy, missing assets, bundle dependencies, reloading during unload, and shutdown. Resources tests read the framework's GameVersion and ResourceMap text assets. Before PlayMode, the editor builds two small local bundles from Fixtures under Library/F8Tests. No application bundles or active scene setup are required. Remote downloads and player builds are outside this suite.
