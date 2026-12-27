# F8Framework 自动化测试

退出运行模式后，选择 **开发工具 → 自动化测试 → 执行全部测试**。运行结束后打开 **查看测试报告**。修改单个模块时，可先在 **各模块测试** 下选择对应模块，再运行全部测试，检查跨模块影响。

本项目已在 Unity 2021.3.15f1 和 Unity 6000.7.0f1 下验证，源工程使用 Unity Test Framework 1.1.31。菜单和新增的测试程序集依赖 Test Framework 1.1 或更高版本。通过 Git URL 安装 F8Framework 时，将 `com.tippinggame.f8framework` 加入项目 `Packages/manifest.json` 的 `testables` 数组，保留其他包的配置。

| 菜单 | 用法 |
| --- | --- |
| 执行全部测试 | 依次执行已登记的 EditMode 和 PlayMode 测试，合并成一份报告 |
| 执行 EditMode 测试 | 验证纯逻辑、数据处理、编辑器工具和资源导入 |
| 执行 PlayMode 测试 | 在编辑器中进入运行模式，验证对象生命周期、跨帧和组件交互 |
| 各模块测试 | 选择一个模块，执行它登记的测试程序集 |
| 查看测试报告 | 搜索用例、筛选未通过项、定位 JSON 或重新运行 |
| 打开 Unity Test Runner | 在对应模式的页签中选中单条测试，使用 Run Selected |

## 测试范围

共 31 个模块入口。下表中的链接指向各组测试源码或专项说明。

### EditMode

| 各模块测试 | 主要验证内容 |
| --- | --- |
| [Excel 导表](../../Editor/ExcelTool/Tests) | 表格格式、导表、运行时单元格解析、嵌套容器和向量 |
| [编辑器管线与配置源](../../Editor/Pipeline/Tests) | 流水线错误与重试、配置源优先级、注册替换和失败回退 |
| [日志管理](../../Tests/Log/EditMode) | 级别、格式化、日志开关及输出过滤 |
| [补间动画](../../Tests/Tween/EditMode) | 进度、插值、分组控制、完成与重播、序列回收 |
| [引用池](../../Tests/ReferencePool/EditMode) | 清理、计数、严格检查、重复归还、清理异常和重入 |
| [本地化](../../Tests/Localization/EditMode) | 语言切换、精确匹配、格式化、缺失与重复数据 |
| [有限状态机](../../Tests/FSM/EditMode) | 状态切换、分组索引与迁移、回调中销毁、初始化失败和池化复用 |
| [流程管理](../../Tests/Procedure/EditMode) | 节点注册、进入与退出顺序、活动节点移除和重复清理 |
| [本地存储](../../Tests/Storage/EditMode) | 文件与 PlayerPrefs、用户隔离、Gzip、加密与集合顺序 |
| [网络通信](../../Tests/Network/EditMode) | 模拟通道的注册、查询、轮询中移除、关闭和模块清理 |
| [热更新](../../Tests/HotUpdateManager/EditMode) | 版本比较、远程路径拼接、清单差异及下载字节数 |
| [组件绑定](../../Tests/ComponentBind/EditMode) | 命名规则、控件发现、路径、字段名和去重 |
| [公共数据](../../Tests/Common/EditMode) | 黑板消息、游戏与编辑器配置、资源清单明文和密文读写 |
| [扩展方法](../../Tests/Extensions/EditMode) | 字符串区间提取、集合索引、移除和搜索 |
| [工具类](../../Tests/Utility/EditMode) | 排序、日历边界、文本与编码、文件读写、压缩、二进制和 JSON 序列化 |
| [编辑器工具](../../Editor/Tests) | 打包参数、资产依赖、图片尺寸、场景名称与层级排序、偏好验证、本地化设置、WrapLayoutGroup 满行与零尺寸边界、运行时字段序列化意图，以及 Unity 6 的工具栏布局与缩放、EntityId / SceneHandle 身份往返和 6.7 静态清理声明 |
| [自动化测试框架](../../Editor/Automation/Tests) | 测试程序集与菜单对应关系、成功判定、JSON 报告往返 |
| [着色器](../../Tests/Shader/EditMode) | 五个内置 Shader 的导入名称、编译错误、主纹理和效果参数 |

### PlayMode

| 各模块测试 | 主要验证内容 |
| --- | --- |
| [资源加载](../../Tests/AssetManager/PlayMode/README.md) | Resources、AssetBundle、AssetDatabase、场景、多类型资源、独立句柄、嵌套依赖、加载与卸载交织、本机 HTTP 下载与失败重试 |
| [启动入口](../../Tests/Launcher/PlayMode) | FF8 懒加载、直接赋值和模块中心实例复用 |
| [模块中心](../../Tests/Module/PlayMode) | 优先级、三种轮询、回调中移除模块、活动模块条件和释放 |
| [单例](../../Tests/Singleton/PlayMode) | 普通单例、重复组件、退出回调和重新创建 |
| [事件系统](../../Tests/Event/PlayMode) | 强类型监听与移除、作用域、嵌套与异常、异步队列和销毁的监听者 |
| [定时器](../../Tests/Timer/PlayMode) | 延迟、补帧、暂停与重启、回调内增删和应用焦点 |
| [声音管理](../../Tests/Audio/PlayMode) | 音量与开关、播放进度、重复卸载时的完成回调 |
| [对象池](../../Tests/GameObjectPool/PlayMode) | 克隆与复用、父级和位置、按名称获取、销毁和延迟回收 |
| [下载管理](../../Tests/Download/PlayMode) | 文件大小查询、任务增删、取消、文件落盘、错误与下一批下载 |
| [UI 系统](../../Tests/UI/PlayMode) | 画布分层、缓存、同步和异步打开、对话框排队、按 GUID 关闭通知及红点传播 |
| [输入系统](../../Tests/Input/PlayMode) | 虚拟轴、按键边沿、切换设备和失焦复位 |
| [SDK 管理](../../Tests/SDKManager/PlayMode) | 模拟初始化、登录、登出和支付回调，核对账号状态与事件顺序 |
| [协程任务](../../Tests/Utility/PlayMode) | 延时、条件超时、取消、逐帧执行和宿主销毁时的任务回收 |

## 运行环境与隔离

- 资源加载测试在进入 PlayMode 前为类型样本、嵌套预制体、依赖和空场景构建本地 AssetBundle，另为本轮测试临时创建并清理独立 Resources 目录。测试包输出至 `Library/F8Tests/AssetBundles/<平台>`。保留框架的 GameVersion 和 ResourceMap 文本资源以及测试素材的 `.meta`。UI 用例通过 GUID 加载同一组测试预制体。
- 配置测试临时替换内存中的 ScriptableObject。存储、清单和下载测试使用独立的临时路径。PlayerPrefs 测试使用独立键，音频测试保存并恢复涉及的音量和开关键。
- 下载管理使用本地 `file://`，热更新验证下载计划。[远程资源测试](../../Tests/AssetManager/PlayMode/README.md#远程资源与本地-http) 自动启动本机 HTTP 服务，检查真实下载、并发、缺失依赖、中断及重试。网络、输入和 SDK 用例分别使用模拟通道、虚拟设备和模拟平台回调。外部服务、真实支付、原生插件、远端 CDN、真机和正式构建需要单独联调。
- 着色器测试检查资源与材质参数。各渲染管线和目标 GPU 上的画面效果仍需单独验证。

## 结果与排查

Console 的 `[F8 自测]` 汇总与 **查看测试报告** 使用同一份结果。每次从 F8 菜单或报告窗口启动的测试完成后，都会覆盖项目下的 `Library/F8Tests/Reports/latest.json`。清理 Library 会删除报告。Unity 原生 Test Runner 和 MCP 直接执行的结果分别由各自的工具返回。

成功要求至少执行一条测试，全部通过，且没有失败、跳过、未定项或执行错误。部分异常分支用 `LogAssert.Expect` 核对预期日志。排查时先查看报告中的失败信息和调用栈。若某个程序集没有用例，检查 Test Framework 版本、包的 `testables` 和程序集平台设置。

## 新增模块测试

1. 在对应目录创建独立的测试程序集，参考 [EditMode 示例](../../Tests/ReferencePool/EditMode) 或 [PlayMode 示例](../../Tests/Timer/PlayMode)。引用被测程序集，启用 Test Assemblies，保留 `F8_HAS_TEST_FRAMEWORK` 版本约束。EditMode 只包含 Editor 平台。
2. 使用 `[Test]` 和 `[TestCase]` 验证同步逻辑，跨帧用例使用 `[UnityTest]` 并限制等待时间。使用清理钩子或 `finally` 恢复静态状态，释放测试对象和文件。
3. 在 [F8TestMenu.cs](F8TestMenu.cs) 中登记模块名称、测试模式和程序集名（省略 `.dll`）。同一模块有两种模式时登记两行，共用一个 `MenuItem`，调用 `F8TestRunner.Start(module: 模块名)`。
4. 依次验证新增模块、[自动化测试框架](Tests/AutomationTests.cs)和全部测试。确认报告中的模块归属、用例数量与执行模式。
