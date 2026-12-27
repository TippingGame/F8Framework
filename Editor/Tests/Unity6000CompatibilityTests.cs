#if UNITY_6000_3_OR_NEWER
using System.Collections.Generic;
using F8Framework.Core.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
#if UNITY_6000_7_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif

namespace F8Framework.Tests
{
    public class Unity6000CompatibilityTests
    {
        [Test]
        public void ToolbarDocksUseOnlyTheFreeSpaceInsideTheSideSections()
        {
            var root = new VisualElement();
            var before = new VisualElement();
            var middle = new VisualElement();
            var after = new VisualElement();
            before.AddToClassList("unity-overlay-container__before-spacer-container");
            middle.AddToClassList("unity-overlay-container__middle-container");
            after.AddToClassList("unity-overlay-container__after-spacer-container");
            before.Add(new VisualElement());
            middle.Add(new VisualElement { name = "PlayMode" });
            after.Add(new VisualElement());
            root.Add(before);
            root.Add(middle);

            Assert.IsFalse(ToolbarCallback.TryInstall(root));
            Assert.AreEqual(1, before.childCount);
            root.Add(after);
            Assert.IsTrue(ToolbarCallback.TryInstall(root));
            Assert.IsTrue(ToolbarCallback.TryInstall(root));
            Assert.AreEqual(3, root.childCount);
            Assert.AreSame(middle, root[1]);
            Assert.AreEqual(1, middle.childCount);
            Assert.AreEqual(2, before.childCount);
            Assert.AreEqual(2, after.childCount);
            foreach (var dock in new[] { before[1], after[0] })
            {
                Assert.IsInstanceOf<IMGUIContainer>(dock);
                Assert.AreEqual(0f, dock.style.flexBasis.value.value);
                Assert.AreEqual(1f, dock.style.flexGrow.value);
                Assert.Greater(dock.style.height.value.value, 0f);
                Assert.AreEqual(Overflow.Hidden, dock.style.overflow.value);
            }
        }

        [Test]
        public void ToolbarSlidersShrinkAndRecoverAfterResizing()
        {
            var fps = new ToolbarFpsSlider();
            var time = new ToolbarTimeSlider();
            BaseToolbarElement[] controls = { new ToolbarSpace(), fps, time, new ToolbarSpace() };
            Assert.AreEqual(0, ToolbarInitializer.FitElements(controls, true, float.NaN));
            ToolbarInitializer.FitElements(controls, true, 80);
            Assert.AreEqual(0, fps.Width);
            Assert.AreEqual(0, time.Width);
            ToolbarInitializer.FitElements(controls, true, 176);
            Assert.AreEqual(0, fps.Width);
            Assert.Greater(time.Width, 0);
            ToolbarInitializer.FitElements(controls, true, 248);
            Assert.Greater(fps.Width, 0);
            Assert.AreEqual(fps.Width, time.Width);
            Assert.LessOrEqual(fps.Width + time.Width + 50 + 35 + 2 * ToolbarSpace.Spacing + 10, 248);
            ToolbarInitializer.FitElements(controls, true, 684);
            Assert.AreEqual(115, fps.Width);
            Assert.AreEqual(115, time.Width);
        }

        [Test]
        public void ToolbarReservesWholeButtonsBeforeTheSceneLabel()
        {
            var scene = new ToolbarSceneName();
            BaseToolbarElement[] controls =
            {
                new ToolbarSpace(), new ToolbarScreenshot(), scene, new ToolbarScreenshot { Width = 25 },
                new ToolbarSpace()
            };
            Assert.AreEqual(controls.Length, ToolbarInitializer.FitElements(controls, false, 200));
            Assert.Greater(scene.Width, 0);
            Assert.LessOrEqual(scene.Width + 32 + 25 + 2 * ToolbarSpace.Spacing + 8, 200);
            Assert.AreEqual(controls.Length, ToolbarInitializer.FitElements(controls, false, 90));
            Assert.AreEqual(0, scene.Width);
            Assert.AreEqual(3, ToolbarInitializer.FitElements(controls, false, 60));
            Assert.AreEqual(1, ToolbarInitializer.FitElements(controls, false, 40));
        }

        [Test]
        public void EntityIdRawValueRoundTripsAndResolvesTheOriginalObject()
        {
            var gameObject = new GameObject("EntityId round-trip test");
            try
            {
                EntityId original = gameObject.GetEntityId();
                ulong raw = EntityId.ToULong(original);

                Assert.AreNotEqual(0UL, raw);
                Assert.AreEqual(original, EntityId.FromULong(raw));
                Assert.AreSame(gameObject, EditorUtility.EntityIdToObject(EntityId.FromULong(raw)));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void SceneHandleRawRoundTripPreservesDictionaryIdentity()
        {
            SceneHandle original = SceneManager.GetActiveScene().handle;
            ulong raw = original.GetRawData();
            SceneHandle restored = SceneHandle.FromRawData(raw);
            var lookup = new Dictionary<SceneHandle, string> { [original] = "active scene" };

            Assert.AreEqual(original, restored);
            Assert.AreEqual("active scene", lookup[restored]);
        }

#if UNITY_6000_7_OR_NEWER
        [Test]
        public void SingletonBasesOptIntoStaticCleanupForPlayModeWithoutDomainReload()
        {
            Assert.IsTrue(System.Attribute.IsDefined(typeof(F8Framework.Core.SingletonMono<>), typeof(AutoStaticsCleanupAttribute)));
            Assert.IsTrue(System.Attribute.IsDefined(typeof(F8Framework.Core.Singleton<>), typeof(AutoStaticsCleanupAttribute)));
        }
#endif
    }
}
#endif
