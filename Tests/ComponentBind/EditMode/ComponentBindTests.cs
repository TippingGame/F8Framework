using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace F8Framework.Tests
{
    public class ComponentBindTests
    {
        private ComponentBind binder;
        private Transform target;

        [SetUp]
        public void SetUp()
        {
            binder = new GameObject("root").AddComponent<ComponentBind>();
            var panel = new GameObject("Panel").transform;
            panel.SetParent(binder.transform);
            target = new GameObject("Accept_btn_Button_img_Slider", typeof(RectTransform), typeof(Image), typeof(Button)).transform;
            target.SetParent(panel);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(binder.gameObject);

        // Bind 会覆盖脚本并触发重编译。只执行生成前的目标、路径和标识符计算。
        private T Evaluate<T>(string method, params object[] args)
        {
            var generator = typeof(ComponentBind).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(generator, method);
            return (T)generator.Invoke(binder, args);
        }

        [Test]
        public void ConventionBindingDeduplicatesAliasesAndIgnoresAbsentComponents()
        {
            var matches = Evaluate<List<(string type, string key)>>("GetConventionBindTargets", target);
            CollectionAssert.AreEquivalent(new[] { typeof(Button).FullName, typeof(Image).FullName }, matches.Select(m => m.type));
        }

        [Test]
        public void BindAllFindsUnnamedUIButSkipsOrdinaryTransforms()
        {
            target.name = "Confirm";
            var matches = Evaluate<List<(string type, string key)>>("GetAllUIBindTargets", target);
            CollectionAssert.Contains(matches, (typeof(Button).FullName, "Button"));
            CollectionAssert.Contains(matches, (typeof(Image).FullName, "Image"));
            Assert.IsFalse(matches.Any(m => m.type == typeof(Transform).FullName || m.type == typeof(GameObject).FullName));
        }

        [Test]
        public void ChildPathStartsBelowRoot()
        {
            Assert.AreEqual("Panel/" + target.name, Evaluate<string>("GetChildPath", target, binder.transform));
        }

        [TestCase("12-确认 btn!", "_12确认btn")]
        [TestCase("ok_按钮(1)", "ok_按钮1")]
        public void IdentifiersAreValidForGeneratedFields(string name, string expected)
        {
            Assert.AreEqual(expected, Evaluate<string>("RemoveSpecialCharacters", name));
        }
    }
}
