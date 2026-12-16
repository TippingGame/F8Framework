#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using F8Framework.AssetManager.PlayModeTests;
using F8Framework.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class UITests : AssetTestContext
    {
        private enum ScreenId { Inventory = 17, Dialog, Notice, Popup }
        private const string Prefab = "F8TestInventory";
        private UIManager ui;

        protected override IEnumerator PrepareAssets()
        {
            // 使用本地测试预制体和临时索引，不依赖项目的资源构建和正在编辑的场景。
            var path = AssetDatabase.GUIDToAssetPath("153bb3bddb034d7419dae57310100c30");
            Assert.IsNotEmpty(path);
            AssetBundleMap.Mappings[Prefab] = new AssetBundleMap.AssetMapping
            {
                AbName = "fixture", AssetPath = new[] { path }
            };
            assets.IsEditorMode = true;
            ui = ModuleCenter.CreateModule<UIManager>();
            ui.Initialize(new Dictionary<ScreenId, UIConfig>
            {
                [ScreenId.Inventory] = new UIConfig(LayerType.UI, Prefab),
                [ScreenId.Dialog] = new UIConfig(LayerType.Dialog, Prefab),
                [ScreenId.Notice] = new UIConfig(LayerType.Notify, Prefab),
                [ScreenId.Popup] = new UIConfig(LayerType.PopUp, Prefab)
            });
            yield break;
        }

        [UnityTearDown]
        public IEnumerator RemoveUI()
        {
            ModuleCenter.DestroyModule<UIManager>();
            yield return null;
        }

        [Test]
        public void CanvasConfigurationAffectsOnlySpecifiedLayer()
        {
            Assert.AreEqual(6, ui.GetComponentsInChildren<LayerUI>().Length);
            ui.SetCanvas(LayerType.UI, sortOrder: 215, pixelPerfect: true);
            var canvas = ui.transform.Find("LayerUI").GetComponent<Canvas>();
            Assert.AreEqual(215, canvas.sortingOrder);
            Assert.IsTrue(canvas.pixelPerfect);
            Assert.AreEqual(300, ui.transform.Find("LayerPopUp").GetComponent<Canvas>().sortingOrder);
        }

        [Test]
        public void OpenAndCloseUseStableIdentityAndOrderedCallbacks()
        {
            var events = new List<string>();
            var callbacks = new UICallbacks(
                (args, id) => events.Add("added " + args[0] + id),
                (args, id) => events.Add("removed " + args[0] + id),
                () => events.Add("closing"));
            string guid = ui.Open(ScreenId.Inventory, new object[] { "item" }, callbacks);
            Assert.IsNotEmpty(guid);
            Assert.IsTrue(ui.Has(17));
            Assert.AreSame(ui.GetByGuid(guid), ui.GetByUIid(17)[0]);
            Assert.AreEqual("", ui.Open(17));
            CollectionAssert.AreEqual(new[] { 17 }, ui.GetCurrentUIids());
            ui.Close(ScreenId.Inventory);
            Assert.IsFalse(ui.Has(17));
            Assert.IsEmpty(ui.GetCurrentUIs());
            CollectionAssert.AreEqual(new[] { "added item17", "closing", "removed item17" }, events);
        }

        [UnityTest]
        public IEnumerator CachedReopenUsesSameObjectAndDestroyRemovesIt()
        {
            var original = ui.GetByGuid(ui.Open(17));
            Assert.IsNotNull(original);
            ui.Close(17);
            Assert.IsFalse(original.activeSelf);
            var loader = ui.OpenAsync(17);
            yield return WaitUntilDone(() => loader.LoaderSuccess);
            Assert.AreSame(original, ui.GetByGuid(loader.Guid));
            Assert.IsTrue(original.activeSelf);
            ui.Close(17, true);
            yield return null;
            Assert.IsTrue(original == null);
            Assert.IsEmpty(ui.GetCurrentUIs());
        }

        [UnityTest]
        public IEnumerator AsyncOpenAndClearAffectOnlyRequestedLayer()
        {
            var loader = ui.OpenAsync(ScreenId.Inventory);
            yield return WaitUntilDone(() => loader.LoaderSuccess);
            Assert.IsTrue(ui.Has(ScreenId.Inventory));
            ui.Clear(LayerType.Dialog, true);
            Assert.IsTrue(ui.Has(17));
            ui.Clear(LayerType.UI, true);
            Assert.IsFalse(ui.Has(17));
            Assert.IsEmpty(ui.GetCurrentUIids());
        }

        [Test]
        public void ClosingOneNotificationByGuidKeepsOtherInstancesAndLayersOpen()
        {
            string popup = ui.Open(ScreenId.Popup);
            string first = ui.ShowNotify(ScreenId.Notice, "one");
            string second = ui.ShowNotify(ScreenId.Notice, "two");
            Assert.AreNotEqual(first, second);
            Assert.AreEqual(2, ui.GetByUIid(ScreenId.Notice).Count);
            var remaining = ui.GetByGuid(second);
            ui.Close(ScreenId.Notice, true, first);
            Assert.IsNotNull(remaining);
            Assert.AreSame(remaining, ui.GetByGuid(second));
            Assert.AreEqual(1, ui.GetByUIid(ScreenId.Notice).Count);
            ui.Clear(LayerType.Notify, true);
            Assert.IsFalse(ui.Has(ScreenId.Notice));
            Assert.IsNotNull(ui.GetByGuid(popup));
        }

        [UnityTest]
        public IEnumerator DialogRequestWaitsForPreviousCloseAndUsesItsOwnArguments()
        {
            var events = new List<string>();
            var callbacks = new UICallbacks(
                (args, id) => events.Add("open " + args[0]),
                (args, id) => events.Add("close " + args[0]));
            ui.Open(ScreenId.Dialog, new object[] { "one" }, callbacks);
            var next = ui.OpenAsync(ScreenId.Dialog, new object[] { "two" }, callbacks);
            Assert.IsFalse(next.LoaderSuccess);
            CollectionAssert.AreEqual(new[] { "open one" }, events);
            ui.Close(ScreenId.Dialog);
            yield return WaitUntilDone(() => next.LoaderSuccess);
            CollectionAssert.AreEqual(new[] { "open one", "close one", "open two" }, events);
            Assert.AreEqual(1, ui.GetByUIid(ScreenId.Dialog).Count);
        }

        [UnityTest]
        public IEnumerator ClearingDialogQueueReleasesWaitersWithoutShowingPendingViews()
        {
            int opened = 0;
            var callbacks = new UICallbacks((args, id) => opened++);
            ui.Open(ScreenId.Dialog, null, callbacks);
            var waiter = ui.OpenAsync(ScreenId.Dialog, null, callbacks);
            ui.Clear(LayerType.Dialog, true);
            yield return WaitUntilDone(() => waiter.LoaderSuccess);
            yield return null;
            Assert.AreEqual(1, opened);
            Assert.IsFalse(ui.Has(ScreenId.Dialog));
            ui.Open(ScreenId.Dialog, null, callbacks);
            Assert.AreEqual(2, opened);
        }

        [Test]
        public void UnconfiguredIdsDoNotCreateViews()
        {
            Assert.IsNull(ui.Open(404));
            Assert.IsNull(ui.OpenAsync(404));
            Assert.IsFalse(ui.Has(404));
            Assert.IsEmpty(ui.GetCurrentUIs());
        }
    }

    public class RedDotTests
    {
        [Test]
        public void CountsPropagateToAncestorsWithoutDoubleCounting()
        {
            var dots = new UIRedDot();
            dots.AddRedDotCfg("root");
            dots.AddRedDotCfg("mail", "root");
            dots.AddRedDotCfg("unread", 2, "mail");
            dots.AddRedDotCfg("tasks", 3, "root");
            dots.Init();
            Assert.AreEqual(5, dots.GetCount("root"));
            dots.Change("unread", 1);
            dots.Change("unread", 1);
            Assert.AreEqual(4, dots.GetCount("root"));
            dots.Change("tasks", 0);
            dots.Change("unread", 0);
            Assert.IsFalse(dots.GetState("root"));
            Assert.AreEqual(0, dots.GetCount("root"));
        }

        [Test]
        public void UnboundIndicatorIsNotActivatedAgain()
        {
            var dots = new UIRedDot();
            var indicator = new GameObject("indicator");
            try
            {
                dots.AddRedDotCfg("mail");
                dots.Init();
                dots.Binding("mail", indicator);
                Assert.IsFalse(indicator.activeSelf);
                dots.Change("mail", true);
                Assert.IsTrue(indicator.activeSelf);
                dots.UnBinding("mail", indicator);
                dots.Change("mail", false);
                dots.Change("mail", true);
                Assert.IsFalse(indicator.activeSelf);
            }
            finally { Object.DestroyImmediate(indicator); }
        }
    }
}
#endif
