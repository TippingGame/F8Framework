using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace F8Framework.Automation
{
    [Serializable]
    internal sealed class F8TestReport
    {
        [Serializable]
        internal sealed class Case
        {
            public string module, mode, name, status, message, stackTrace;
            public double seconds;
        }

        public string scope, started, finished;
        public int passed, failed, skipped, inconclusive;
        public List<string> errors = new List<string>();
        public List<Case> cases = new List<Case>();

        internal bool Success => passed > 0 && failed + skipped + inconclusive + errors.Count == 0;
        internal string Summary => $"共 {cases.Count} 条    通过 {passed}    失败 {failed}    跳过 {skipped}    未定 {inconclusive}";

        internal void AddResults(TestMode mode, string[] assemblies, ITestResultAdaptor root)
        {
            var missing = new HashSet<string>(assemblies);
            Visit(root, null);
            foreach (string assembly in missing)
                errors.Add($"{mode} 未执行任何用例，请检查程序集 {assembly} 及其平台设置。");
            if (root.TestStatus == TestStatus.Failed && root.FailCount == 0)
                errors.Add($"{mode} 执行异常。{root.Message}");

            void Visit(ITestResultAdaptor node, string assembly)
            {
                if (node.Test.IsSuite)
                {
                    if (node.Test.IsTestAssembly || node.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                        assembly = node.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                            ? Path.GetFileNameWithoutExtension(node.Name) : node.Name;
                    if (node.Children != null)
                        foreach (var child in node.Children) Visit(child, assembly);
                    return;
                }

                if (assembly == null && assemblies.Length == 1) assembly = assemblies[0];
                missing.Remove(assembly);
                var module = F8TestMenu.Modules.FirstOrDefault(m => m.assembly == assembly);
                cases.Add(new Case
                {
                    module = module.name ?? assembly, mode = mode.ToString(), name = node.FullName,
                    status = node.TestStatus.ToString(), seconds = node.Duration,
                    message = node.Message, stackTrace = node.StackTrace
                });
                switch (node.TestStatus)
                {
                    case TestStatus.Passed: passed++; break;
                    case TestStatus.Failed: failed++; break;
                    case TestStatus.Skipped: skipped++; break;
                    default: inconclusive++; break;
                }
            }
        }
    }

    // Unity 2021 的 TestRunnerApi 一次执行一种模式。跨域重载时从 SessionState 恢复队列和结果。
    [InitializeOnLoad]
    internal sealed class F8TestRunner : IErrorCallbacks
    {
        internal const string Latest = "Library/F8Tests/Reports/latest.json";
        private const string Key = "F8Framework.Automation.Active";
        private const string External = "F8Framework.Automation.External";

        [Serializable]
        private sealed class Run
        {
            public F8TestReport report = new F8TestReport();
            public string[] edit, play;
            public TestMode mode;
            public bool queued;
            public string[] Assemblies => mode == TestMode.EditMode ? edit : play;
        }

        private static Run run;
        internal static F8TestReport Report { get; private set; }
        internal static bool Running => run != null;
        internal static string Progress => run == null ? "" : $"{run.report.scope}   ·   {run.mode} 执行中";
        internal static bool CanStart => !Running && !EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling && !EditorApplication.isUpdating && !SessionState.GetBool(External, false);

        static F8TestRunner()
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new F8TestRunner());
            UnityEngine.Object.DestroyImmediate(api);
            string json = SessionState.GetString(Key, "");
            if (json.Length == 0) return;
            run = JsonUtility.FromJson<Run>(json);
            Report = run.report;
            if (run.queued) EditorApplication.update += Execute;
        }

        internal static void Start(TestMode? mode = null, string module = null)
        {
            if (!CanStart)
            {
                Debug.LogWarning("[F8 自测] 编辑器正在运行、编译或测试，请在空闲时启动。");
                return;
            }

            string[] Assemblies(TestMode target) => F8TestMenu.Modules
                .Where(m => m.mode == target && (!mode.HasValue || mode == target) &&
                            (module == null || module == m.name))
                .Select(m => m.assembly).Distinct().ToArray();

            run = new Run { edit = Assemblies(TestMode.EditMode), play = Assemblies(TestMode.PlayMode) };
            run.mode = run.edit.Length > 0 ? TestMode.EditMode : TestMode.PlayMode;
            Report = run.report;
            Report.scope = module ?? mode?.ToString() ?? "全部模块";
            Report.started = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            if (run.Assemblies.Length == 0)
            {
                Finish("没有匹配的测试程序集。");
                return;
            }
            Queue();
        }

        private static void Queue()
        {
            run.queued = true;
            SessionState.SetString(Key, JsonUtility.ToJson(run));
            EditorApplication.update += Execute;
        }

        private static void Execute()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            EditorApplication.update -= Execute;
            if (run == null || !run.queued) return;
            run.queued = false;
            SessionState.SetString(Key, JsonUtility.ToJson(run));
            Debug.Log($"[F8 自测] 开始 {Progress}   {string.Join(", ", run.Assemblies)}");
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            try
            {
                api.Execute(new ExecutionSettings(new Filter { testMode = run.mode, assemblyNames = run.Assemblies }));
            }
            catch (Exception e) { Finish(e.ToString()); }
            finally { UnityEngine.Object.DestroyImmediate(api); }
        }

        public void RunStarted(ITestAdaptor testsToRun)
        {
            if (!Running) SessionState.SetBool(External, true);
        }

        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }

        public void RunFinished(ITestResultAdaptor result)
        {
            SessionState.EraseBool(External);
            if (!Running || run.queued) return;
            try
            {
                Report.AddResults(run.mode, run.Assemblies, result);
                if (run.mode == TestMode.EditMode && run.play.Length > 0)
                {
                    run.mode = TestMode.PlayMode;
                    Queue();
                    return;
                }
            }
            catch (Exception e) { Report.errors.Add(e.ToString()); }
            Finish();
        }

        public void OnError(string message)
        {
            SessionState.EraseBool(External);
            if (Running) Finish(message);
        }

        internal static void Finish(string error = null)
        {
            EditorApplication.update -= Execute;
            SessionState.EraseString(Key);
            run = null;
            if (!string.IsNullOrEmpty(error)) Report.errors.Add(error);
            Report.finished = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Latest));
                File.WriteAllText(Latest, JsonUtility.ToJson(Report, true));
            }
            catch (IOException e) { Report.errors.Add(e.Message); }

            string message = $"[F8 自测] {Report.scope}   {Report.Summary}   {Latest}";
            if (Report.Success) Debug.Log(message);
            else Debug.LogWarning(message + "\n" + string.Join("\n", Report.errors));
        }
    }
}
