using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;

[assembly: InternalsVisibleTo("F8Framework.Automation.Editor.Tests")]

namespace F8Framework.Automation
{
    internal static class F8TestMenu
    {
        private const string Root = "开发工具/自动化测试/";
        private const string ModulePath = Root + "各模块测试/";
        private const string Assets = "资源加载";
        private const string Excel = "Excel 导表";
        private const string Pipeline = "编辑器管线与配置源";
        private const string Launcher = "启动入口";
        private const string Module = "模块中心";
        private const string Singleton = "单例";
        private const string Log = "日志管理";
        private const string Event = "事件系统";
        private const string Timer = "定时器";
        private const string Tween = "补间动画";
        private const string Audio = "声音管理";
        private const string ReferencePool = "引用池";
        private const string GameObjectPool = "对象池";
        private const string Localization = "本地化";
        private const string FSM = "有限状态机";
        private const string Procedure = "流程管理";
        private const string Download = "下载管理";
        private const string UI = "UI 系统";
        private const string Input = "输入系统";
        private const string Storage = "本地存储";
        private const string SDKManager = "SDK 管理";
        private const string Network = "网络通信";
        private const string HotUpdateManager = "热更新";
        private const string ComponentBind = "组件绑定";
        private const string Common = "公共数据";
        private const string Extensions = "扩展方法";
        private const string Utility = "工具类";
        private const string EditorTools = "编辑器工具";
        private const string Automation = "自动化测试框架";
        private const string Shader = "着色器";
        private const string Coroutine = "协程任务";

        // 按程序集筛选用例。全量测试、模块菜单和报告窗口共用此表。
        internal static readonly (string name, TestMode mode, string assembly)[] Modules =
        {
            (Assets, TestMode.PlayMode, "F8Framework.AssetManager.PlayModeTests"),
            (Excel, TestMode.EditMode, "F8Framework.ExcelData.Editor.Tests"),
            (Pipeline, TestMode.EditMode, "F8Framework.Core.Editor.Tests"),
            (Launcher, TestMode.PlayMode, "F8Framework.Launcher.PlayModeTests"),
            (Module, TestMode.PlayMode, "F8Framework.Module.PlayModeTests"),
            (Singleton, TestMode.PlayMode, "F8Framework.Singleton.PlayModeTests"),
            (Log, TestMode.EditMode, "F8Framework.Log.EditModeTests"),
            (Event, TestMode.PlayMode, "F8Framework.Event.PlayModeTests"),
            (Timer, TestMode.PlayMode, "F8Framework.Timer.PlayModeTests"),
            (Tween, TestMode.EditMode, "F8Framework.Tween.EditModeTests"),
            (Audio, TestMode.PlayMode, "F8Framework.Audio.PlayModeTests"),
            (ReferencePool, TestMode.EditMode, "F8Framework.ReferencePool.EditModeTests"),
            (GameObjectPool, TestMode.PlayMode, "F8Framework.GameObjectPool.PlayModeTests"),
            (Localization, TestMode.EditMode, "F8Framework.Localization.EditModeTests"),
            (FSM, TestMode.EditMode, "F8Framework.FSM.EditModeTests"),
            (Procedure, TestMode.EditMode, "F8Framework.Procedure.EditModeTests"),
            (Download, TestMode.PlayMode, "F8Framework.Download.PlayModeTests"),
            (UI, TestMode.PlayMode, "F8Framework.UI.PlayModeTests"),
            (Input, TestMode.PlayMode, "F8Framework.Input.PlayModeTests"),
            (Storage, TestMode.EditMode, "F8Framework.Storage.EditModeTests"),
            (SDKManager, TestMode.PlayMode, "F8Framework.SDKManager.PlayModeTests"),
            (Network, TestMode.EditMode, "F8Framework.Network.EditModeTests"),
            (HotUpdateManager, TestMode.EditMode, "F8Framework.HotUpdateManager.EditModeTests"),
            (ComponentBind, TestMode.EditMode, "F8Framework.ComponentBind.EditModeTests"),
            (Common, TestMode.EditMode, "F8Framework.Common.EditModeTests"),
            (Extensions, TestMode.EditMode, "F8Framework.Extensions.EditModeTests"),
            (Utility, TestMode.EditMode, "F8Framework.Utility.EditModeTests"),
            (EditorTools, TestMode.EditMode, "F8Framework.EditorTools.EditModeTests"),
            (Automation, TestMode.EditMode, "F8Framework.Automation.Editor.Tests"),
            (Shader, TestMode.EditMode, "F8Framework.Shader.EditModeTests"),
            (Coroutine, TestMode.PlayMode, "F8Framework.Coroutine.PlayModeTests")
        };

        [MenuItem(Root + "执行全部测试", false, 1)]
        internal static void RunAll() => F8TestRunner.Start();

        [MenuItem(Root + "执行 EditMode 测试", false, 2)]
        internal static void RunEditMode() => F8TestRunner.Start(TestMode.EditMode);

        [MenuItem(Root + "执行 PlayMode 测试", false, 3)]
        internal static void RunPlayMode() => F8TestRunner.Start(TestMode.PlayMode);

        [MenuItem(ModulePath + Assets, false, 10)]
        private static void RunAssets() => F8TestRunner.Start(module: Assets);

        [MenuItem(ModulePath + Excel, false, 11)]
        private static void RunExcel() => F8TestRunner.Start(module: Excel);

        [MenuItem(ModulePath + Pipeline, false, 12)]
        private static void RunPipeline() => F8TestRunner.Start(module: Pipeline);

        [MenuItem(ModulePath + Launcher, false, 13)]
        private static void RunLauncher() => F8TestRunner.Start(module: Launcher);

        [MenuItem(ModulePath + Module, false, 14)]
        private static void RunModule() => F8TestRunner.Start(module: Module);

        [MenuItem(ModulePath + Singleton, false, 15)]
        private static void RunSingleton() => F8TestRunner.Start(module: Singleton);

        [MenuItem(ModulePath + Log, false, 16)]
        private static void RunLog() => F8TestRunner.Start(module: Log);

        [MenuItem(ModulePath + Event, false, 17)]
        private static void RunEvent() => F8TestRunner.Start(module: Event);

        [MenuItem(ModulePath + Timer, false, 18)]
        private static void RunTimer() => F8TestRunner.Start(module: Timer);

        [MenuItem(ModulePath + Tween, false, 19)]
        private static void RunTween() => F8TestRunner.Start(module: Tween);

        [MenuItem(ModulePath + Audio, false, 20)]
        private static void RunAudio() => F8TestRunner.Start(module: Audio);

        [MenuItem(ModulePath + ReferencePool, false, 21)]
        private static void RunReferencePool() => F8TestRunner.Start(module: ReferencePool);

        [MenuItem(ModulePath + GameObjectPool, false, 22)]
        private static void RunGameObjectPool() => F8TestRunner.Start(module: GameObjectPool);

        [MenuItem(ModulePath + Localization, false, 23)]
        private static void RunLocalization() => F8TestRunner.Start(module: Localization);

        [MenuItem(ModulePath + FSM, false, 24)]
        private static void RunFSM() => F8TestRunner.Start(module: FSM);

        [MenuItem(ModulePath + Procedure, false, 25)]
        private static void RunProcedure() => F8TestRunner.Start(module: Procedure);

        [MenuItem(ModulePath + Download, false, 26)]
        private static void RunDownload() => F8TestRunner.Start(module: Download);

        [MenuItem(ModulePath + UI, false, 27)]
        private static void RunUI() => F8TestRunner.Start(module: UI);

        [MenuItem(ModulePath + Input, false, 28)]
        private static void RunInput() => F8TestRunner.Start(module: Input);

        [MenuItem(ModulePath + Storage, false, 29)]
        private static void RunStorage() => F8TestRunner.Start(module: Storage);

        [MenuItem(ModulePath + SDKManager, false, 30)]
        private static void RunSDKManager() => F8TestRunner.Start(module: SDKManager);

        [MenuItem(ModulePath + Network, false, 31)]
        private static void RunNetwork() => F8TestRunner.Start(module: Network);

        [MenuItem(ModulePath + HotUpdateManager, false, 32)]
        private static void RunHotUpdateManager() => F8TestRunner.Start(module: HotUpdateManager);

        [MenuItem(ModulePath + ComponentBind, false, 33)]
        private static void RunComponentBind() => F8TestRunner.Start(module: ComponentBind);

        [MenuItem(ModulePath + Common, false, 34)]
        private static void RunCommon() => F8TestRunner.Start(module: Common);

        [MenuItem(ModulePath + Extensions, false, 35)]
        private static void RunExtensions() => F8TestRunner.Start(module: Extensions);

        [MenuItem(ModulePath + Utility, false, 36)]
        private static void RunUtility() => F8TestRunner.Start(module: Utility);

        [MenuItem(ModulePath + EditorTools, false, 37)]
        private static void RunEditorTools() => F8TestRunner.Start(module: EditorTools);

        [MenuItem(ModulePath + Automation, false, 38)]
        private static void RunAutomation() => F8TestRunner.Start(module: Automation);

        [MenuItem(ModulePath + Shader, false, 39)]
        private static void RunShader() => F8TestRunner.Start(module: Shader);

        [MenuItem(ModulePath + Coroutine, false, 40)]
        private static void RunCoroutine() => F8TestRunner.Start(module: Coroutine);

        [MenuItem(Root + "查看测试报告", false, 35)]
        private static void ShowResults() => F8TestReportWindow.Open();

        [MenuItem(Root + "打开 Unity Test Runner", false, 36)]
        private static void OpenTestRunner() => EditorApplication.ExecuteMenuItem("Window/General/Test Runner");
    }
}
