using System;
using System.Linq;
using System.Reflection;
using F8Framework.Automation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace F8Framework.Tests
{
    public class AutomationTests
    {
        [Test]
        public void EveryFrameworkTestAssemblyHasOneMenuRegistrationInTheCorrectMode()
        {
            var names = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetName().Name)
                .Where(n => n.StartsWith("F8Framework.", StringComparison.Ordinal) &&
                            (n.EndsWith(".Editor.Tests", StringComparison.Ordinal) ||
                             n.EndsWith(".EditModeTests", StringComparison.Ordinal) ||
                             n.EndsWith(".PlayModeTests", StringComparison.Ordinal)));
            CollectionAssert.AreEquivalent(names, F8TestMenu.Modules.Select(m => m.assembly));
            foreach (var module in F8TestMenu.Modules)
            {
                var mode = module.assembly.EndsWith(".PlayModeTests", StringComparison.Ordinal)
                    ? TestMode.PlayMode : TestMode.EditMode;
                Assert.AreEqual(mode, module.mode, module.assembly);
            }
        }

        [Test]
        public void EachModuleHasOneRunnableMenuEntry()
        {
            const string prefix = "开发工具/自动化测试/各模块测试/";
            var menu = typeof(F8TestMenu).GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                .SelectMany(method => method.GetCustomAttributes<MenuItem>())
                .Where(item => !item.validate && item.menuItem.StartsWith(prefix, StringComparison.Ordinal))
                .Select(item => item.menuItem.Substring(prefix.Length));
            CollectionAssert.AreEquivalent(F8TestMenu.Modules.Select(m => m.name).Distinct(), menu);
        }

        [TestCase(0, 0, 0, 0, false)]
        [TestCase(2, 0, 0, 0, true)]
        [TestCase(2, 1, 0, 0, false)]
        [TestCase(2, 0, 1, 0, false)]
        [TestCase(2, 0, 0, 1, false)]
        public void SuccessRequiresAtLeastOnePassAndNoOtherOutcomes(int passed, int failed, int skipped,
            int inconclusive, bool expected)
        {
            var report = new F8TestReport
            {
                passed = passed, failed = failed, skipped = skipped, inconclusive = inconclusive
            };
            Assert.AreEqual(expected, report.Success);
            report.errors.Add("missing assembly");
            Assert.IsFalse(report.Success);
        }

        [Test]
        public void JsonRoundTripPreservesCaseDetailsAndDiagnostics()
        {
            var report = new F8TestReport { scope = "全部模块", passed = 1, failed = 1 };
            report.cases.Add(new F8TestReport.Case
            {
                module = "测试", mode = "PlayMode", name = "fixture.case", status = "Failed",
                message = "expected\nactual", stackTrace = "stack", seconds = 0.125
            });
            report.errors.Add("runner diagnostic");
            var restored = JsonUtility.FromJson<F8TestReport>(JsonUtility.ToJson(report));
            Assert.AreEqual(report.scope, restored.scope);
            Assert.AreEqual(report.Summary, restored.Summary);
            Assert.AreEqual("测试", restored.cases.Single().module);
            Assert.AreEqual("expected\nactual", restored.cases.Single().message);
            Assert.AreEqual("stack", restored.cases.Single().stackTrace);
            CollectionAssert.AreEqual(report.errors, restored.errors);
        }
    }
}
