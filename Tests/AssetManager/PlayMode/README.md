# 资源加载系统 PlayMode 测试

在 **开发工具 → 自动化测试 → 各模块测试 → 资源加载** 启动。通过 **查看测试报告** 检查结果。也可以在 Unity Test Runner 的 PlayMode 页签选择 `F8Framework.AssetManager.PlayModeTests` 运行指定用例。全量回归和模块接入方式见[自动化测试说明](../../../Editor/Automation/README.md)。

| 测试类 | 重点 |
| --- | --- |
| ResourcesManagerPlayModeTests | 同路径并发、引用计数、同步读取插入异步请求、等待者、重入、异常隔离、提前释放和关闭 |
| AssetManagerPlayModeTests | 泛型与 Type 重载、错误类型重试、空索引、全缓存目录、提前卸载、跨来源通知和无效场景 |
| AssetBundleLoaderPlayModeTests | 同包多资产、原生请求合并、依赖组、同步接管、重载、进度、类型过滤、批量索引和场景手动激活 |

### 资源类型和交织顺序

[类型样本表](AssetTypeMatrixTests.cs) 定义了三条路径共用的输入。每组样本先用 AssetBundle 和 Resources 做首次同步读取、完全释放、异步读取、再次命中和引用核对，再验证编辑器 AssetDatabase 直接读取。测试会同时加载全部样本，再按相反顺序提前释放。场景和命名切片另有专门用例。

| 类别 | 真实素材和校验 |
| --- | --- |
| 场景与对象 | 空场景的手动激活、嵌套预制体、网格、物理材质、材质到贴图和 Shader 的引用 |
| 纹理与图集 | Texture2D、Texture3D、Texture2DArray、Cubemap、RenderTexture、SpriteAtlas、两张带同名 Top 和 Bottom 切片的精灵表 |
| 媒体和动画 | 静音 AudioClip、AudioMixer、空白 VideoClip、AnimationClip、RuntimeAnimatorController、安装 com.unity.timeline 时的 TimelineAsset |
| 文字与配置 | Font、TMP_FontAsset、文本、二进制、JSON、PoolsPreset、F8GameConfig、InputActionAsset |
| 着色器 | Shader、ComputeShader 的导入和加载，不执行 GPU 画面比对 |

[交织测试](AssetInterleavingTests.cs) 覆盖 UI 和音频共用资源、回调嵌套、关窗后复用跟踪器、加载失败、同名跨来源、批量读取与单项并发、重复释放和重载。`MixedLoadReleaseStorm` 默认运行 8 个种子，每个执行 160 次操作，并在每一步独立计算依赖引用数。失败时按错误中的种子在 Unity Test Runner 中重跑对应的参数化用例。编辑器可能将嵌套预制体内联，测试从本次构建的清单确定该依赖是否存在。

### 独立句柄

[句柄用例](AssetHandleTests.cs) 通过运行时类型重载对整组素材进行并行读取和逆序释放。另测同包不同资源、同名跨来源、加载中改写索引、失败回滚、集合快照、协程与 await、监听异常、提前释放、关闭时重入，以及编辑器旧缓存隔离。

`MixedHandleReleaseStorm` 与旧接口的压力测试各运行 8 组种子，每组 160 步。句柄测试穿插旧接口按名卸载和重复释放，检查回调是否遗漏或重复，逐步核对包依赖与 Resources 引用。可在 Unity Test Runner 中按种子复现。调用方法见[独立资源句柄](../README.md#独立资源句柄)。

### 远程资源与本地 HTTP

[远程专项](RemoteAssetTests.cs) 已随资源加载模块和全量回归执行。只运行这组时，在 Unity Test Runner 的 PlayMode 中筛选 `F8Remote` 分类。默认无需安装 Node 或事先启动服务。

[本机 HTTP 服务](LoopbackBundleServer.cs) 仅绑定 `127.0.0.1` 的临时端口，按白名单提供本次生成的清单和包。用例结束时关闭监听并恢复内存中的配置。测试通过 UnityWebRequest 读取 `/Remote/<平台>/AssetBundles/<平台>/<包名>`。测试期间关闭 Unity 的包下载缓存，通过服务端 GET 次数检查实际下载。

| 场景 | 核对内容 |
| --- | --- |
| 远程清单和资源样本 | 强制远程、显式指定远程、跨包依赖、整组样本并发、按相反顺序释放 |
| 请求交织 | 暂停响应后发起 32 次读取、提前释放、保留最后一位读者、嵌套加载、批量与子资产重载 |
| 异常恢复 | 主包、依赖和清单返回 404，带偏移和普通包重试，传输中断，关闭模块时下载仍在等待 |

部分测试故意制造 HTTP 错误，使用 `LogAssert.Expect` 核对框架日志，同时断言失败、回调和引用清理。断流用例会在返回一半数据后关闭连接，Unity 可能额外打印 `Curl error 18`。仅此用例中的该条原生日志属于预期。发布包的真实 CDN、HTTPS、代理、缓存策略及 Player 需要另测。

#### 可选的 npm 联调

`RemoteManifestAndPrefabRoundTrip` 允许用独立的本机服务复测。第一次先执行默认资源测试。以下命令在项目根目录的 PowerShell 中执行，使用当前 Windows 编辑器生成的三个测试文件。请勿将它们复制到业务的 `Builds/Remote` 发布目录。

```powershell
# 仅在没有 http-server 时安装
npm install http-server -g

$site = Join-Path 'Builds' ('F8RemoteTests_' + [guid]::NewGuid().ToString('N'))
$dest = Join-Path $site 'Remote/Windows/AssetBundles/Windows'
New-Item -ItemType Directory -Path $dest -Force
foreach ($name in 'Windows', 'f8probe', 'f8shared') {
    Copy-Item -LiteralPath "Library/F8Tests/AssetBundles/Windows/$name" -Destination $dest
}
http-server $site -a 127.0.0.1 --cors -p 6789 -c-1
```

让运行测试的 Unity 进程读取环境变量 `F8_TEST_HTTP_PORT=6789`（例如在启动编辑器的终端里设置）。重新执行上述单条用例，服务日志应出现对 Windows、f8probe、f8shared 的 GET 请求。切换 Unity 版本或构建目标后需换用对应测试包。联调结束后用 Ctrl+C 停止手动启动的服务，清除环境变量并移除自行创建的临时目录。其余故障注入用例始终使用内置服务。

### 测试隔离

进入 PlayMode 前，`IPrebuildSetup` 在临时目录生成测试包，将包和清单复制到 `Library/F8Tests/AssetBundles/<平台>`。类型样本通过 `AssetDatabase.CopyAsset` 放入本轮独立的 `Assets/F8AssetTest_<随机标识>/Resources`。退出时 `IPostBuildCleanup` 安排清理，删除前同时核对 GUID 和路径。Unity 6 会等导入和搜索索引空闲，测试报告生成后临时目录可能还会保留几秒。空场景以 Additive 方式加载和卸载。测试还使用框架自带的 `GameVersion` 和 `ResourceMap` 文本，不需业务包或修改构建列表。

## 生命周期与兼容约定

- 每次获取各持有一次引用，包括缓存命中和目录中的重复项。主包和依赖一起计数。提前释放时，未完成的加载、展开和回调先走完，最后一份引用释放后才允许卸载。重新持有可以取消还没开始的卸载。
- 原生卸载已经开始时，异步读取排队重载。同步读取返回 `null` 并回滚此次引用，可等卸载完成后重试。Resources 默认释放后可保留零引用缓存，传 `true` 或调用 `UnloadUnused` 进行清理。
- 等待结束用 `IsCompleted`，使用资源前再检查结果。缓存命中可能同步回调。回调里发起的新请求拥有自己的完成通知。相同包内的多次加载仍共享一个 `AssetBundleLoader`，并发读取不同资产时应使用回调参数或按路径查询，避免用共享加载器的无参结果区分请求。
- `AssetLoadTracker` 在请求发起时记录实际来源。关闭后抑制该请求的用户回调，仍会处理结束通知和释放。复用跟踪器的下一次请求独立生效。直接按资源名调用 `FF8.Asset.Unload` 仍按兼容约定尝试所有同名来源。需要按来源隔离时，请使用各自的跟踪器或独立句柄。旧接口不能消耗句柄持有的引用。
- 附加场景（`LoadSceneMode.Additive`）还在加载时调用 `UnloadScene` 或 `UnloadSceneAsync`，框架会允许场景激活，等加载完成后再卸载。因此脚本的激活逻辑仍可能执行。此时尚无原生卸载操作可返回，返回值为 `null`，请使用卸载回调判断完成。重复卸载只释放一份资源引用，各自回调一次。手动激活可在场景包读取期间提前发出。
- Resources 的切片和主资产共享路径引用，通过 `ResourcesManager.Unload(obj)` 释放某个切片，只减少该路径的一份引用。
- `LoadSub` 按源文件返回子资源，避免跨文件的同名切片互相覆盖。`LoadAll` 以完整路径索引主资产，并保留对象名供旧调用方查找。不同路径出现同名对象时以完整路径为准。Resources 的批量读取仍使用同步的 `Resources.LoadAll`。

## 如何复测性能

运行本模块或在 Test Runner 中选择 `CachedAssetOperationsPreserveReferences`（分类 `F8Performance`）。每次覆盖 `Library/F8Tests/Reports/AssetHotPaths.json`，比较前先保存两份报告。用同一 Unity 版本、相同平台和相同 Profiler 设置进行比较。

计时使用已加载的真实主包和依赖。分别在 0 和 1024 个额外空闲加载器下执行保留与释放、按路径查询进度及空闲更新。另测同一纹理包内缓存的 LoadSub 和 LoadAll，以及 Resources 缓存命中的无回调加载与默认释放。最后三项单独记录不传回调时，创建单项句柄、命中缓存并 Dispose 的成本，包含句柄对象自身的分配。每项预热 64 次，取 7 轮的每次耗时中位数，单位为微秒。另用 `ProfilerRecorder` 记录当前线程的 `GC.Alloc` 事件数，校准失败时填 `-1`。断言检查引用和资源完整性，时间数据仅供比较，不设跨机器的硬阈值。

这些数据只反映编辑器内的缓存操作。本地 HTTP 用例验证正确性，冷启动 I/O、真实网络性能、热更新切换、真机内存和帧率需要另外验证。

# Asset Manager PlayMode Tests

In Unity Test Runner, select PlayMode and run `F8Framework.AssetManager.PlayModeTests`. The F8 automation menu can also run the resource module and display the latest report.

The tests cover public API callbacks, shared requests, early release, coroutine and await completion, reentrancy, missing assets, bundle dependencies, reloading during unload, and shutdown. Resources tests read the framework's GameVersion and ResourceMap text assets. Before PlayMode, the editor builds local bundles including an empty scene and a nested prefab graph. A temporary Resources folder is created for each run and removed after PlayMode. The matrix covers AssetBundles, Resources and AssetDatabase. Timeline is conditional on the installed package. Both the legacy and handle suites exercise eight reproducible sequences of 160 operations each. The handle tests check source isolation, independent results, failed reads, shutdown, early release and legacy unloads. No application bundles or active scene setup are required. An early additive scene unload allows activation and then unloads the scene. Use the unload callback because the native operation does not yet exist when this request is queued. The `F8Remote` category runs real UnityWebRequest downloads against a temporary loopback HTTP server. It verifies manifest and dependency downloads, early releases, retries after missing or truncated responses, and shutdown. No npm installation is required. For a separate smoke test you can set `F8_TEST_HTTP_PORT` in the editor process and serve the matching test bundles at `/Remote/<platform>/AssetBundles/<platform>/`. Only `RemoteManifestAndPrefabRoundTrip` uses the external loopback port. Live CDN behavior and player builds are outside this suite.

Run the `F8Performance` category to write `Library/F8Tests/Reports/AssetHotPaths.json`. It records warm-cache median microseconds per call and current-thread allocation events per call. A value of `-1` means the allocation counter failed calibration. Use matching editor and profiler settings when comparing runs.
