using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace F8Framework.Automation
{
    internal static class F8TestMenu
    {
        private const string Root = "开发工具/自动化测试/";
        private const string Module = Root + "各模块测试/";
        private const string Assets = "资源加载";
        private const string Excel = "Excel 导表";
        private const string Pipeline = "编辑器管线与配置源";

        // 一个模块可以同时登记 EditMode、PlayMode 两个程序集。未登记的模块不会参与回归。
        internal static readonly (string name, TestMode mode, string assembly)[] Modules =
        {
            (Pipeline, TestMode.EditMode, "F8Framework.Core.Editor.Tests"),
            (Excel, TestMode.EditMode, "F8Framework.ExcelData.Editor.Tests"),
            (Assets, TestMode.PlayMode, "F8Framework.AssetManager.PlayModeTests")
        };

        [MenuItem(Root + "执行全部测试", false, 1)]
        internal static void RunAll() => F8TestRunner.Start();

        [MenuItem(Root + "执行 EditMode 测试", false, 2)]
        internal static void RunEditMode() => F8TestRunner.Start(TestMode.EditMode);

        [MenuItem(Root + "执行 PlayMode 测试", false, 3)]
        internal static void RunPlayMode() => F8TestRunner.Start(TestMode.PlayMode);

        [MenuItem(Module + Assets, false, 10)]
        private static void RunAssets() => F8TestRunner.Start(module: Assets);

        [MenuItem(Module + Excel, false, 11)]
        private static void RunExcel() => F8TestRunner.Start(module: Excel);

        [MenuItem(Module + Pipeline, false, 12)]
        private static void RunPipeline() => F8TestRunner.Start(module: Pipeline);

        [MenuItem(Module + "对象池（待接入）", false, 30)]
        [MenuItem(Module + "事件系统（待接入）", false, 31)]
        [MenuItem(Module + "定时器（待接入）", false, 32)]
        [MenuItem(Module + "UI 系统（待接入）", false, 33)]
        private static void Placeholder() => Debug.Log("[F8 自测] 此模块尚未接入自动化测试。");

        [MenuItem(Module + "对象池（待接入）", true)]
        [MenuItem(Module + "事件系统（待接入）", true)]
        [MenuItem(Module + "定时器（待接入）", true)]
        [MenuItem(Module + "UI 系统（待接入）", true)]
        private static bool DisablePlaceholder() => false;

        [MenuItem(Root + "查看测试报告", false, 35)]
        private static void ShowResults() => F8TestReportWindow.Open();

        [MenuItem(Root + "打开 Unity Test Runner", false, 36)]
        private static void OpenTestRunner() => EditorApplication.ExecuteMenuItem("Window/General/Test Runner");
    }
}
