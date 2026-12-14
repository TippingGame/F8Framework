using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace F8Framework.Automation
{
    internal sealed class F8TestReportWindow : EditorWindow
    {
        private F8TestReport previous;
        private Vector2 scroll;
        private bool problemsOnly;
        private string search = "";

        internal static void Open()
        {
            var window = GetWindow<F8TestReportWindow>("F8 自动化测试");
            window.minSize = new Vector2(520, 320);
            window.Show();
        }

        private void OnEnable()
        {
            if (File.Exists(F8TestRunner.Latest))
            {
                try { previous = JsonUtility.FromJson<F8TestReport>(File.ReadAllText(F8TestRunner.Latest)); }
                catch (System.Exception error) { Debug.LogWarning($"[F8 自测] 无法读取上次报告。{error.Message}"); }
            }
        }

        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(!F8TestRunner.CanStart))
                {
                    if (GUILayout.Button("执行全部", EditorStyles.toolbarButton)) F8TestMenu.RunAll();
                    if (GUILayout.Button("EditMode", EditorStyles.toolbarButton)) F8TestMenu.RunEditMode();
                    if (GUILayout.Button("PlayMode", EditorStyles.toolbarButton)) F8TestMenu.RunPlayMode();
                    if (GUILayout.Button("单独运行", EditorStyles.toolbarDropDown))
                    {
                        var menu = new GenericMenu();
                        foreach (string name in F8TestMenu.Modules.Select(m => m.name).Distinct())
                            menu.AddItem(new GUIContent(name), false, () => F8TestRunner.Start(module: name));
                        menu.ShowAsContext();
                    }
                }
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(F8TestRunner.Running || !File.Exists(F8TestRunner.Latest)))
                    if (GUILayout.Button("定位 JSON 报告", EditorStyles.toolbarButton))
                        EditorUtility.RevealInFinder(Path.GetFullPath(F8TestRunner.Latest));
            }

            var report = F8TestRunner.Report ?? previous;
            if (report == null)
            {
                EditorGUILayout.HelpBox("还没有测试报告。点击上方按钮运行测试。", MessageType.Info);
                return;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(F8TestRunner.Running ? F8TestRunner.Progress : $"{report.scope}   ·   {report.finished}", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(report.Summary, report.Success || F8TestRunner.Running ? MessageType.Info : MessageType.Warning);
            foreach (string error in report.errors) EditorGUILayout.HelpBox(error, MessageType.Error);
            using (new EditorGUILayout.HorizontalScope())
            {
                problemsOnly = GUILayout.Toggle(problemsOnly, "仅看未通过", GUILayout.Width(95));
                EditorGUILayout.LabelField("搜索", GUILayout.Width(32));
                search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
            }

            using (var view = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = view.scrollPosition;
                foreach (var group in report.cases.GroupBy(c => (c.module, c.mode)))
                {
                    var items = group.Where(c => (!problemsOnly || c.status != "Passed") &&
                        (c.module + c.name).IndexOf(search, System.StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!items.Any()) continue;
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField($"{group.Key.module}   ·   {group.Key.mode}   ·   通过 {group.Count(c => c.status == "Passed")}/{group.Count()}", EditorStyles.boldLabel);
                    foreach (var item in items)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            EditorGUILayout.LabelField(item.status, GUILayout.Width(85));
                            EditorGUILayout.LabelField(new GUIContent(item.name, item.name), EditorStyles.wordWrappedMiniLabel);
                            EditorGUILayout.LabelField($"{item.seconds * 1000:0.0} ms", GUILayout.Width(80));
                        }
                        if (item.status != "Passed")
                            EditorGUILayout.HelpBox(item.message + "\n" + item.stackTrace,
                                item.status == "Failed" ? MessageType.Error : MessageType.Warning);
                    }
                }
            }
        }
    }
}
