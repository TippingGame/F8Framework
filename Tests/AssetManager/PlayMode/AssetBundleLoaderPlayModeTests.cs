#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using F8Framework.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using AssetService = F8Framework.Core.AssetManager;
#if UNITY_6000_0_OR_NEWER
using F8TestPhysicsMaterial = UnityEngine.PhysicsMaterial;
#else
using F8TestPhysicsMaterial = UnityEngine.PhysicMaterial;
#endif

namespace F8Framework.AssetManager.PlayModeTests
{
    public class AssetBundleLoaderPlayModeTests : AssetTestContext, IPrebuildSetup
    {
        // 通过文件夹 GUID 查找测试素材，兼容 Assets 和 Package Manager 安装路径。
        private static string Fixtures => AssetDatabase.GUIDToAssetPath("e558215c96639834396fdd5dcb8288bf") + "/";
        private const string Main = "f8probe";
        private const string Shared = "f8shared";
        private static string Output => "Library/F8Tests/AssetBundles/" + URLSetting.GetPlatformName();
        private static string MainPath => Output + "/" + Main;
        private static string Prefab => (Fixtures + "Probe.prefab").ToLowerInvariant();
        private static string Note => (Fixtures + "Note.txt").ToLowerInvariant();

        // 在进入 PlayMode 前构建两个很小的包。不会改动业务包名、资源索引或 StreamingAssets。
        public void Setup()
        {
            Directory.CreateDirectory(Output);
            var result = BuildPipeline.BuildAssetBundles(Output, new[]
            {
                new AssetBundleBuild { assetBundleName = Main, assetNames = new[] { Fixtures + "Probe.prefab", Fixtures + "Note.txt" } },
                new AssetBundleBuild { assetBundleName = Shared, assetNames = new[] { Fixtures + "Shared.physicMaterial" } }
            }, BuildAssetBundleOptions.UncompressedAssetBundle | BuildAssetBundleOptions.StrictMode,
                EditorUserBuildSettings.activeBuildTarget);
            if (result == null || result.GetAllDependencies(Main).Length != 1)
                throw new InvalidOperationException("Failed to build the test prefab and its shared dependency.");
        }

        protected override IEnumerator PrepareAssets()
        {
            OverrideField(typeof(AssetBundleHelper), "_streamingAssetsPath", Output + "/");
            string platform = URLSetting.GetPlatformName();
            AssetBundleMap.Mappings[platform] = new AssetBundleMap.AssetMapping { AbName = platform };
            AssetBundleMap.Mappings[Main] = new AssetBundleMap.AssetMapping { AbName = Main, AssetPath = new[] { Prefab } };
            AssetBundleMap.Mappings[Shared] = new AssetBundleMap.AssetMapping
            {
                AbName = Shared, AssetPath = new[] { (Fixtures + "Shared.physicMaterial").ToLowerInvariant() }
            };
            yield return bundles.LoadAssetBundleManifest();
        }

        private AssetBundleLoader StartLoad(AssetBundleLoader.OnLoadFinished callback = null, string path = null)
        {
            var info = new AssetService.AssetInfo(AssetService.AssetTypeEnum.ASSET_BUNDLE, Main,
                new[] { path ?? Prefab }, Output + "/", Main);
            return bundles.LoadAsync(Main, null, info, loadCallback: callback);
        }

        [UnityTest]
        public IEnumerator UnloadDuringBundleLoadWaitsForAssetExpansion()
        {
            var events = new List<string>();
            var loader = (AssetBundleLoader)assets.LoadAsync<GameObject>(Main, value =>
            {
                if (value != null && value.GetComponent<BoxCollider>().sharedMaterial != null) events.Add("load");
            });
            Assert.AreEqual(2, bundles.GetAssetBundleLoaders().Count);
            assets.UnloadAsync(Main, true, () => events.Add("unload"));
            Assert.IsTrue(loader.IsUnloadCalled);
            Assert.IsEmpty(events);
            // 主包先完成。此时依赖包还没有经过 OnUpdate，不能启动实际卸载。
            for (int i = 0; i < 300 && !loader.IsLoadFinished; i++)
            {
                loader.OnUpdate();
                yield return null;
            }
            bool mainAvailable = loader.AssetBundleContent != null;
            yield return WaitUntilDone(() => events.Contains("unload"));
            Assert.IsTrue(mainAvailable, "The main bundle was unloaded before its dependency finished.");
            CollectionAssert.AreEqual(new[] { "load", "unload" }, events);
            Assert.IsFalse(((IEnumerator)loader).MoveNext());
            Assert.IsEmpty(bundles.GetAssetBundleLoaders());
        }

        [UnityTest]
        public IEnumerator DirectAssetRequestAlsoDelaysUnload()
        {
            var loader = StartLoad();
            yield return WaitUntilDone(() => loader.LoaderSuccess);
            int callbacks = 0;
            loader.LoadAssetObjectAsync(Note, typeof(TextAsset), callback: asset =>
            {
                if (asset != null) callbacks++;
            });
            Assert.IsTrue(loader.IsLoadInProgress);
            bundles.Unload(MainPath, true);
            Assert.IsTrue(loader.IsUnloadCalled);
            yield return WaitUntilDone(() => bundles.GetAssetBundleLoaders().Count == 0);
            Assert.AreEqual(1, callbacks);
            Assert.IsNull(loader.AssetBundleContent);
        }

        [UnityTest]
        public IEnumerator SharedDependencySurvivesReleaseOfOneParent()
        {
            var main = StartLoad();
            var shared = (AssetBundleLoader)assets.LoadAsync<F8TestPhysicsMaterial>(Shared);
            Assert.AreEqual(2, shared.TotalParentRefCount);
            bundles.Unload(MainPath, true);
            yield return WaitUntilDone(() => main.IsUnloadFinished && shared.LoaderSuccess);
            Assert.AreEqual(1, shared.TotalParentRefCount);
            Assert.IsTrue(shared.GetAssetObject<F8TestPhysicsMaterial>() != null);
            assets.UnloadAsync(Shared, true);
            yield return WaitUntilDone(() => bundles.GetAssetBundleLoaders().Count == 0);
        }

        [UnityTest]
        public IEnumerator ConcurrentAssetsInSameBundleFinishBeforeLastRelease()
        {
            int prefab = 0, text = 0;
            var loader = StartLoad(ab =>
            {
                if (ab != null && bundles.GetAssetBundleLoader(MainPath).GetAssetObject(Prefab) != null) prefab++;
            });
            var same = StartLoad(ab =>
            {
                if (ab != null && loader.GetAssetObject(Note) != null) text++;
            }, Note);
            Assert.AreSame(loader, same);
            bundles.Unload(MainPath, true);
            Assert.AreEqual(1, loader.TotalParentRefCount);
            bundles.UnloadAsync(MainPath, true);
            yield return WaitUntilDone(() => bundles.GetAssetBundleLoaders().Count == 0);
            Assert.AreEqual(1, prefab);
            Assert.AreEqual(1, text);
        }

        [UnityTest]
        public IEnumerator ReacquiringDuringPendingUnloadKeepsDependencies()
        {
            int loaded = 0, unloaded = 0;
            var first = StartLoad(ab => { if (ab != null) loaded++; });
            bundles.UnloadAsync(MainPath, true, () => unloaded++);
            var next = StartLoad(ab => { if (ab != null) loaded++; });
            Assert.AreSame(first, next);
            yield return WaitUntilDone(() => next.LoaderSuccess);
            Assert.AreEqual(2, loaded);
            Assert.AreEqual(1, unloaded);
            Assert.AreEqual(2, bundles.GetAssetBundleLoaders().Count);
            Assert.AreEqual(1, next.TotalParentRefCount);
            bundles.Unload(MainPath, true);
            yield return WaitUntilDone(() => bundles.GetAssetBundleLoaders().Count == 0);
        }

        [UnityTest]
        public IEnumerator ReloadWhileNativeUnloadIsRunningCompletesBothOperations()
        {
            var first = StartLoad();
            yield return WaitUntilDone(() => first.LoaderSuccess);
            int unloaded = 0, loaded = 0;
            bundles.UnloadAsync(MainPath, true, () => unloaded++);
            var next = StartLoad(ab => { if (ab != null) loaded++; });
            bool premature = next.GetAwaiter().IsCompleted;
            int resumed = 0;
            next.GetAwaiter().OnCompleted(() => resumed += next.GetAssetObject<GameObject>() != null ? 1 : -1);
            yield return WaitUntilDone(() => unloaded == 1 && next.LoaderSuccess);
            Assert.IsFalse(premature, "The new awaiter must not inherit the released state of the previous request.");
            Assert.AreEqual(1, resumed);
            Assert.AreEqual(1, loaded);
            Assert.AreEqual(1, next.TotalParentRefCount);
            Assert.IsTrue(next.GetAssetObject<GameObject>() != null);
        }

        [UnityTest]
        public IEnumerator ReleasingQueuedReloadWaitsForTheNewRequest()
        {
            var first = StartLoad();
            yield return WaitUntilDone(() => first.LoaderSuccess);
            var events = new List<string>();
            bundles.UnloadAsync(MainPath, true, () => events.Add("first release"));
            var next = StartLoad(ab => events.Add(ab != null ? "reload" : "missing"));
            bundles.UnloadAsync(MainPath, true, () => events.Add("second release"));
            yield return WaitUntilDone(() => events.Count == 3 || !next.IsLoadInProgress && !next.IsUnloadCalled);
            CollectionAssert.AreEqual(new[] { "first release", "reload", "second release" }, events);
            Assert.IsEmpty(bundles.GetAssetBundleLoaders());
        }

        [UnityTest]
        public IEnumerator MissingAssetTerminatesExpansionAndUnload()
        {
            int callbacks = 0;
            var loader = StartLoad(_ => callbacks++, "not-in-bundle");
            bundles.UnloadAsync(MainPath, true);
            yield return WaitUntilDone(() => bundles.GetAssetBundleLoaders().Count == 0);
            Assert.AreEqual(1, callbacks);
            Assert.IsTrue(loader.IsCompleted);
            Assert.IsNull(loader.GetAssetObject());
        }

        [UnityTest]
        public IEnumerator RepeatedReleaseDuringLoadCompletesEachCallerOnce()
        {
            var loader = StartLoad();
            int first = 0, second = 0;
            bundles.UnloadAsync(MainPath, true, () => first++);
            bundles.UnloadAsync(MainPath, true, () => second++);
            Assert.AreEqual(0, first + second);
            yield return WaitUntilDone(() => bundles.GetAssetBundleLoaders().Count == 0);
            Assert.AreEqual(1, first);
            Assert.AreEqual(1, second);
            Assert.AreEqual(0, loader.TotalParentRefCount);
        }

        [UnityTest]
        public IEnumerator RetainCancelsPendingReleaseForWholeDependencyGroup()
        {
            var main = StartLoad();
            bundles.Unload(MainPath, true);
            int retained = bundles.Retain(MainPath);
            yield return WaitUntilDone(() => !main.IsLoadInProgress);
            Assert.AreEqual(2, retained);
            Assert.IsFalse(main.IsUnloadCalled);
            Assert.IsTrue(main.GetAssetObject<GameObject>().GetComponent<BoxCollider>().sharedMaterial != null);
            bundles.Unload(MainPath, true);
            yield return WaitUntilDone(() => bundles.GetAssetBundleLoaders().Count == 0);
        }

        [UnityTest]
        public IEnumerator TerminationDrainsLocalRequestsWithoutManagerUpdates()
        {
            int loaded = 0;
            var main = StartLoad(ab => { if (ab != null) loaded++; });
            var shared = bundles.GetAssetBundleLoader(Output + "/" + Shared);
            bundles.OnTermination();
            bundles = null;
            yield return WaitUntilDone(() => main.AssetBundlePath == "" && shared.AssetBundlePath == "");
            Assert.AreEqual(1, loaded);
            Assert.IsNull(main.AssetBundleContent);
            Assert.IsNull(shared.AssetBundleContent);
        }

        [Test]
        public void EmptyUnloadTargetsStillComplete()
        {
            int count = 0;
            bundles.UnloadAsync((AssetBundle)null, true, () => count++);
            bundles.UnloadAsync((AssetBundleLoader)null, true, () => count++);
            bundles.UnloadAsync(MainPath, true, () => count++);
            bundles.UnloadUnusedAsync(true, () => count++);
            Assert.AreEqual(4, count);
        }
    }
}
#endif
