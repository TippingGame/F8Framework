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
        public void ResourcesLoadAllReturnsMainObjectWithoutFalseError()
        {
            var values = assets.LoadAll("GameVersion");
            Assert.IsInstanceOf<TextAsset>(values["GameVersion"]);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator CoroutineOverloadsLoadAndRetainTheSameResource()
        {
            yield return assets.LoadAsyncCoroutine<TextAsset>("GameVersion");
            var loader = resources.GetResourceLoader("GameVersion");
            Assert.IsNotNull(loader);
            Assert.IsTrue(loader.GetAssetObject<TextAsset>() != null);
            yield return assets.LoadAsyncCoroutine("GameVersion", typeof(TextAsset));
            Assert.AreEqual(2, loader.RefCount);
            assets.Unload("GameVersion", true);
            assets.Unload("GameVersion", true);
            Assert.IsNull(resources.GetResourceLoader("GameVersion"));
        }

        [UnityTest]
        public IEnumerator IncompatibleReadDoesNotReplaceTheSuccessfulCache()
        {
            var current = assets.Load<TextAsset>("GameVersion");
            UnityEngine.Object value = current;
            var handle = assets.LoadAsync("GameVersion", typeof(GameObject), obj => value = obj);
            Assert.AreSame(current, assets.GetAssetObject<TextAsset>("GameVersion"));
            yield return WaitUntilDone(() => handle.IsCompleted);
            Assert.IsNull(value);
            Assert.AreSame(current, assets.GetAssetObject<TextAsset>("GameVersion"));
        }

        [Test]
        public void RuntimeTypeLookupNeverReturnsAnIncompatibleCachedAsset()
        {
            var current = assets.Load<TextAsset>("GameVersion");
            Assert.IsTrue(current != null);
            Assert.IsNull(resources.GetAssetObject("GameVersion", typeof(GameObject), null, out _));
            Assert.AreSame(current, resources.GetAssetObject("GameVersion", typeof(UnityEngine.Object), null, out _));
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

        [Test]
        public void SoftReleaseByObjectAndFinalReleaseByLoaderUseTheSameCount()
        {
            var value = assets.Load<TextAsset>("GameVersion");
            var loader = resources.GetResourceLoader("GameVersion");
            resources.Unload(value);
            Assert.AreEqual(0, loader.RefCount);
            Assert.AreSame(value, assets.Load("GameVersion"));
            resources.Unload(loader, true);
            Assert.IsNull(resources.GetResourceLoader("GameVersion"));
        }

        [UnityTest]
        public IEnumerator ThrowingWaiterDoesNotSuppressTheNextWaiterOrUnload()
        {
            var events = new List<string>();
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("InvalidOperationException: F8 waiter"));
            var loader = assets.LoadAsync<TextAsset>("GameVersion");
            loader.SetOnCompleted(() => throw new InvalidOperationException("F8 waiter"));
            loader.SetOnCompleted(() => events.Add("waiter"));
            assets.UnloadAsync("GameVersion", true, () => events.Add("unload"));
            yield return WaitUntilDone(() => events.Contains("unload"));
            CollectionAssert.AreEqual(new[] { "waiter", "unload" }, events);
            Assert.IsNull(resources.GetResourceLoader("GameVersion"));
        }

        [Test]
        public void EmptySingleAssetPathDoesNotCreateOrRetainALoader()
        {
            ResourceMap.Mappings["NoPath"] = Array.Empty<string>();
            Assert.IsNull(assets.Load<TextAsset>("NoPath"));
            Assert.IsNull(assets.Load("NoPath", typeof(TextAsset)));
            Assert.IsNull(assets.Load("NoPath"));
            var loader = assets.LoadAsync("NoPath");
            Assert.IsTrue(loader.IsCompleted);
            Assert.IsEmpty(resources.GetResourceLoaders());
        }

        [Test]
        public void EmptyCollectionLookupCompletesOnceWithoutIndexingAnEmptyPath()
        {
            ResourceMap.Mappings["NoPath"] = Array.Empty<string>();
            int callbacks = 0;
            Assert.IsNull(assets.GetAssetObject<TextAsset>("NoPath"));
            Assert.IsNull(assets.GetAllAssetObject("NoPath"));
            Assert.IsNull(assets.GetAllAssetObject<TextAsset>("NoPath"));
            Assert.AreEqual(0f, assets.GetLoadProgress("NoPath"));
            Assert.IsNull(assets.LoadAll<TextAsset>("NoPath"));
            Assert.IsNull(assets.LoadSub<TextAsset>("NoPath"));
            var all = assets.LoadAllAsync<TextAsset>("NoPath", values => { if (values == null) callbacks++; });
            var sub = assets.LoadSubAsync<TextAsset>("NoPath", callback: values => { if (values == null) callbacks++; });
            Assert.IsTrue(all.IsCompleted && sub.IsCompleted);
            Assert.AreEqual(2, callbacks);
            Assert.IsEmpty(resources.GetResourceLoaders());
        }

        [Test]
        public void InvalidSceneResourceTerminatesWithoutStartingSceneActivation()
        {
            ResourceMap.Mappings["NoScene"] = Array.Empty<string>();
            var scene = assets.LoadSceneAsync("NoScene", mode: AssetService.AssetAccessMode.RESOURCE);
            int finished = 0;
            scene.SetOnCompleted(() => finished++);
            Assert.IsTrue(scene.IsCompleted);
            Assert.IsFalse(scene.LoaderSuccess);
            Assert.AreEqual(1, finished);
            Assert.IsFalse(scene.SceneObject.IsValid());
            int unloaded = 0;
            Assert.IsNull(assets.UnloadSceneAsync("NoScene", mode: AssetService.AssetAccessMode.RESOURCE,
                callback: () => unloaded++));
            Assert.AreEqual(1, unloaded);
        }

        [Test]
        public void EmptyAndFullyCachedDirectoriesNotifyExactlyOnce()
        {
            ResourceMap.Mappings["Empty" + AssetService.DirSuffix] = Array.Empty<string>();
            ResourceMap.Mappings["Cached" + AssetService.DirSuffix] = new[] { "", "GameVersion", null, "GameVersion" };
            assets.Load<TextAsset>("GameVersion");
            int completed = 0;
            var empty = assets.LoadDirAsync("Empty", () => completed++);
            Assert.IsTrue(empty.LoaderSuccess);
            Assert.AreEqual(1, completed);
            var cached = assets.LoadDirAsync("Cached", () => completed++);
            Assert.IsTrue(cached.LoaderSuccess);
            Assert.AreEqual(2, completed);
            Assert.AreEqual(2, cached.Loaders.Count);
            Assert.AreEqual(3, resources.GetResourceLoader("GameVersion").RefCount);
        }

        [UnityTest]
        public IEnumerator MixedTypesInOneFrameDoNotShareAnIncompatibleResult()
        {
            int misses = 0;
            int hits = 0;
            var loader = assets.LoadAsync<GameObject>("GameVersion", o => { if (o == null) misses++; });
            assets.LoadAsync<TextAsset>("GameVersion", o => { if (o != null) hits++; });
            assets.LoadAsync<TextAsset>("GameVersion", o => { if (o != null) hits++; });
            yield return WaitUntilDone(() => loader.IsCompleted);
            Assert.AreEqual(1, misses);
            Assert.AreEqual(2, hits);
            Assert.IsNotNull(loader.GetAssetObject<TextAsset>());
            Assert.AreEqual(3, resources.GetResourceLoader("GameVersion").RefCount);
        }

        [UnityTest]
        public IEnumerator FailedReadCanRetryInsideCallbackWithoutCompletingNewWaiterEarly()
        {
            var order = new List<string>();
            var first = assets.LoadAsync<GameObject>("GameVersion", value =>
            {
                if (value == null) order.Add("miss");
                var retry = assets.LoadAsync<TextAsset>("GameVersion", item =>
                {
                    if (item != null) order.Add("hit");
                });
                retry.SetOnCompleted(() => order.Add("second waiter"));
            });
            first.SetOnCompleted(() => order.Add("first waiter"));
            yield return WaitUntilDone(() => order.Count >= 4);
            CollectionAssert.AreEqual(new[] { "miss", "first waiter", "hit", "second waiter" }, order);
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
