#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using AssetService = F8Framework.Core.AssetManager;

namespace F8Framework.AssetManager.PlayModeTests
{
    // 使用独立的索引和内存配置。测试不写入用户的 F8GameConfig 或 F8EditorConfig。
    public abstract class AssetTestContext
    {
        protected AssetService assets;
        protected ResourcesManager resources;
        protected AssetBundleManager bundles;
        private Dictionary<string, string[]> oldResources;
        private Dictionary<string, AssetBundleMap.AssetMapping> oldBundles;
        private readonly Stack<Action> restore = new Stack<Action>();

        protected void OverrideField(Type owner, string name, object temporary)
        {
            var field = owner.GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(field, owner.Name + "." + name);
            var original = field.GetValue(null);
            restore.Push(() => field.SetValue(null, original));
            field.SetValue(null, temporary);
        }

        [UnitySetUp]
        public IEnumerator CreateManagers()
        {
            oldResources = ResourceMap.Mappings;
            oldBundles = AssetBundleMap.Mappings;
            ResourceMap.Mappings = new Dictionary<string, string[]> { ["GameVersion"] = new[] { "GameVersion" } };
            AssetBundleMap.Mappings = new Dictionary<string, AssetBundleMap.AssetMapping>();
            var game = ScriptableObject.CreateInstance<F8GameConfig>();
            var editor = ScriptableObject.CreateInstance<F8EditorConfig>();
            restore.Push(() => UnityEngine.Object.DestroyImmediate(game));
            restore.Push(() => UnityEngine.Object.DestroyImmediate(editor));
            OverrideField(typeof(F8GamePrefs), "_config", game);
            OverrideField(typeof(F8EditorPrefs), "_config", editor);
            assets = new AssetService();
            resources = new ResourcesManager();
            bundles = new AssetBundleManager();
            yield return PrepareAssets();
        }

        protected virtual IEnumerator PrepareAssets() { yield break; }

        protected IEnumerator WaitUntilDone(Func<bool> condition)
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!condition() && Time.realtimeSinceStartup < deadline)
            {
                bundles?.OnUpdate();
                yield return null;
            }
            Assert.IsTrue(condition(), "The asynchronous operation timed out after 10 seconds.");
        }

        [TearDown]
        public void RestoreManagers()
        {
            try
            {
                bundles?.OnTermination();
                resources?.OnTermination();
                assets?.OnTermination();
            }
            finally
            {
                ResourceMap.Mappings = oldResources;
                AssetBundleMap.Mappings = oldBundles;
                while (restore.Count != 0) restore.Pop()();
            }
        }
    }

    public class AssetManagerPlayModeTests : AssetTestContext
    {
        [UnityTest]
        public IEnumerator UnloadAsyncWaitsForResourcesAndCompletesOnceAcrossRoutes()
        {
            AssetBundleMap.Mappings["GameVersion"] = new AssetBundleMap.AssetMapping
            {
                AbName = "unused", AssetPath = new[] { "unused" }
            };
            yield return CheckUnloadOrder();
        }

        [UnityTest]
        public IEnumerator EditorUnloadAsyncWaitsForResources()
        {
            assets.IsEditorMode = true;
            yield return CheckUnloadOrder();
        }

        private IEnumerator CheckUnloadOrder()
        {
            var events = new List<string>();
            var loader = assets.LoadAsync<TextAsset>("GameVersion", value =>
            {
                if (value != null) events.Add("load");
            }, mode: AssetService.AssetAccessMode.RESOURCE);

            assets.UnloadAsync("GameVersion", true, () =>
            {
                events.Add(resources.GetResourceLoader("GameVersion") == null ? "unload" : "premature");
            });
            Assert.IsEmpty(events);
            yield return WaitUntilDone(() => events.Count >= 2);
            CollectionAssert.AreEqual(new[] { "load", "unload" }, events);
            Assert.IsFalse(((IEnumerator)loader).MoveNext());
        }

        [Test]
        public void UnknownNameIsASingleNoOpInBothModes()
        {
            int count = 0;
            assets.UnloadAsync("F8Test_NoSuchAsset", true, () => count++);
            Assert.AreEqual(1, count);
            assets.IsEditorMode = true;
            assets.UnloadAsync("F8Test_NoSuchAsset", true, () => count++);
            assets.Unload("F8Test_NoSuchAsset", true);
            Assert.AreEqual(2, count);
        }

        [Test]
        public void InvalidLoadReturnsCompletedHandle()
        {
            int count = 0;
            LogAssert.Expect(LogType.Error, "Resource找不到指定资源可用的索引：F8Test_NoSuchAsset");
            var loader = assets.LoadAsync<TextAsset>("F8Test_NoSuchAsset", value =>
            {
                if (value == null) count++;
            }, mode: AssetService.AssetAccessMode.RESOURCE);
            Assert.AreEqual(1, count);
            Assert.IsTrue(loader.GetAwaiter().IsCompleted);
            Assert.IsFalse(((IEnumerator)loader).MoveNext());
        }

        [UnityTest]
        public IEnumerator DefaultReleaseCompletesAfterLoadAndKeepsCacheUntilCleanup()
        {
            var events = new List<string>();
            var loader = assets.LoadAsync<TextAsset>("GameVersion", asset =>
            {
                if (asset != null) events.Add("load");
            });
            assets.UnloadAsync("GameVersion", callback: () => events.Add("released"));
            Assert.IsEmpty(events);
            yield return WaitUntilDone(() => loader.IsCompleted);
            CollectionAssert.AreEqual(new[] { "load", "released" }, events);
            Assert.AreEqual(0, resources.GetResourceLoader("GameVersion").RefCount);
            Assert.IsTrue(loader.GetAssetObject<TextAsset>() != null);
            resources.UnloadUnused();
            Assert.IsNull(resources.GetResourceLoader("GameVersion"));
        }

        [UnityTest]
        public IEnumerator CachedReadRetainsAndOnlyFinalReleaseClears()
        {
            var loader = assets.LoadAsync<TextAsset>("GameVersion");
            yield return WaitUntilDone(() => loader.LoaderSuccess);
            TextAsset cached = null;
            Assert.AreSame(loader, assets.LoadAsync<TextAsset>("GameVersion", value => cached = value));
            Assert.AreSame(loader.GetAssetObject<TextAsset>(), cached);
            int callbacks = 0;
            assets.UnloadAsync("GameVersion", true, () => callbacks++);
            Assert.AreEqual(1, resources.GetResourceLoader("GameVersion").RefCount);
            assets.UnloadAsync("GameVersion", true, () => callbacks++);
            Assert.AreEqual(2, callbacks);
            Assert.IsNull(resources.GetResourceLoader("GameVersion"));
        }

        [UnityTest]
        public IEnumerator DirectoryWaitersFinishWhenOneMemberIsReleasedEarly()
        {
            ResourceMap.Mappings["ResourceMap"] = new[] { "ResourceMap" };
            ResourceMap.Mappings["F8Tests" + AssetService.DirSuffix] = new[] { "GameVersion", "ResourceMap" };
            int completed = 0;
            var directory = assets.LoadDirAsync("F8Tests", () => completed++);
            directory.GetAwaiter().OnCompleted(() => completed++);
            directory.GetAwaiter().OnCompleted(() => completed++);
            assets.Unload("GameVersion", true);
            yield return WaitUntilDone(() => completed == 3);
            Assert.AreEqual(2, directory.Loaders.Count);
            Assert.IsFalse(((IEnumerator)directory).MoveNext());
            Assert.IsNull(resources.GetResourceLoader("GameVersion"));
            Assert.IsTrue(resources.GetResourceLoader("ResourceMap").ResouceObject != null);
        }

        [UnityTest]
        public IEnumerator UnloadUnusedAsyncWaitsForPendingResources()
        {
            int loaded = 0;
            int unloaded = 0;
            assets.LoadAsync<TextAsset>("GameVersion", value =>
            {
                if (value != null) loaded++;
            });
            assets.Unload("GameVersion");
            assets.UnloadUnusedAsync(true, () => unloaded = loaded == 1 &&
                resources.GetResourceLoader("GameVersion") == null ? 1 : -1);
            yield return WaitUntilDone(() => unloaded != 0);
            Assert.AreEqual(1, unloaded);
        }
    }
}
#endif
