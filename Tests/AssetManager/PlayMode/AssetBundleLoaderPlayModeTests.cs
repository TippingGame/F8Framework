#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using F8Framework.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using AssetService = F8Framework.Core.AssetManager;
#if UNITY_6000_0_OR_NEWER
using F8TestPhysicsMaterial = UnityEngine.PhysicsMaterial;
#else
using F8TestPhysicsMaterial = UnityEngine.PhysicMaterial;
#endif

namespace F8Framework.AssetManager.PlayModeTests
{
    public partial class AssetBundleLoaderPlayModeTests : AssetTestContext, IPrebuildSetup
    {
        // 通过文件夹 GUID 查找测试素材，兼容 Assets 和 Package Manager 安装路径。
        private static string Fixtures => AssetDatabase.GUIDToAssetPath("e558215c96639834396fdd5dcb8288bf") + "/";
        private const string Main = "f8probe";
        private const string Shared = "f8shared";
        private const string Scenes = "f8scenes";
        private const string ProbeScene = "ActivationProbe";
        private static string Output => "Library/F8Tests/AssetBundles/" + URLSetting.GetPlatformName();
        private static string MainPath => Output + "/" + Main;
        private static string Prefab => (Fixtures + "Probe.prefab").ToLowerInvariant();
        private static string Note => (Fixtures + "Note.txt").ToLowerInvariant();

        // 在进入 PlayMode 前构建测试包。不会改动业务包名、资源索引或 StreamingAssets。
        public void Setup()
        {
            // 含场景的包不能直接构建到 Library，先在独立的临时目录构建，再复制运行时需要的文件。
            string staging = Path.Combine(Path.GetTempPath(), "F8Tests-" + Guid.NewGuid().ToString("N"));
            string platform = URLSetting.GetPlatformName();
            string output = Path.Combine(staging, platform);
            Directory.CreateDirectory(output);
            try
            {
                CleanupResources();
                var builds = Builds();
                var result = BuildPipeline.BuildAssetBundles(output, builds, BuildAssetBundleOptions.UncompressedAssetBundle | BuildAssetBundleOptions.StrictMode,
                    EditorUserBuildSettings.activeBuildTarget);
                if (result == null || result.GetAllDependencies(Main).Length != 1)
                    throw new InvalidOperationException("Failed to build F8 test bundles or resolve their dependencies.");

                Directory.CreateDirectory(Output);
                File.Copy(Path.Combine(output, platform), Path.Combine(Output, platform), true);
                foreach (var build in builds)
                    File.Copy(Path.Combine(output, build.assetBundleName), Path.Combine(Output, build.assetBundleName), true);
                PrepareResources();
            }
            finally
            {
                Directory.Delete(staging, true);
            }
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
            AssetBundleMap.Mappings[ProbeScene] = new AssetBundleMap.AssetMapping
            {
                AbName = Scenes, AssetPath = new[] { (Fixtures + ProbeScene + ".unity").ToLowerInvariant() }
            };
            RegisterSamples();
            yield return bundles.LoadAssetBundleManifest();
        }

        private AssetBundleLoader StartLoad(AssetBundleLoader.OnLoadFinished callback = null, string path = null)
        {
            var info = new AssetService.AssetInfo(AssetService.AssetTypeEnum.ASSET_BUNDLE, Main,
                new[] { path ?? Prefab }, Output + "/", Main);
            return bundles.LoadAsync(Main, null, info, loadCallback: callback);
        }

        [UnityTest]
        public IEnumerator ManualSceneActivationDispatchesOneCallbackAndOneWaiter()
        {
            var host = new GameObject("F8 scene test");
            OverrideField(typeof(Util.Unity), "coroutineHelper", host.AddComponent<CoroutineHelper>());
            int callbacks = 0, waiters = 0;
            Scene result = default;
            var loader = assets.LoadSceneAsync(ProbeScene, LoadSceneMode.Additive, false, scene =>
            {
                result = scene;
                callbacks++;
            });
            loader.SetOnCompleted(() => waiters++);
            try
            {
                yield return WaitUntilDone(() => loader.Progress >= 0.95f || loader.IsCompleted);
                bool premature = loader.IsCompleted || callbacks > 0 || waiters > 0;
                // 暂停激活时发起其他包和 Resources 读取；完成前即释放，不能阻塞场景激活。
                int completed = 0, released = 0;
                assets.LoadAsync<GameObject>("Root", obj => { if (obj != null) completed++; });
                assets.LoadAsync<AudioClip>("ResClip", clip => { if (clip != null) completed++; });
                assets.UnloadAsync("Root", true, () => released++);
                assets.UnloadAsync("ResClip", true, () => released++);
                loader.AllowSceneActivation();
                loader.AllowSceneActivation();
                yield return WaitUntilDone(() => loader.IsCompleted && released == 2);
                yield return null;
                Assert.AreEqual(2, completed);
                Assert.IsEmpty(resources.GetResourceLoaders());
                Assert.IsFalse(premature);
                Assert.IsTrue(loader.LoaderSuccess);
                Assert.AreEqual(1, callbacks);
                Assert.AreEqual(1, waiters);
                Assert.AreEqual(ProbeScene, result.name);
                Assert.IsTrue(result.isLoaded);
            }
            finally
            {
                loader.AllowSceneActivation();
                UnityEngine.Object.DestroyImmediate(host);
                var scene = SceneManager.GetSceneByName(ProbeScene);
                if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            }
            yield return WaitUntilDone(() => !SceneManager.GetSceneByName(ProbeScene).IsValid());
            assets.Unload(ProbeScene, true);
            Assert.IsEmpty(bundles.GetAssetBundleLoaders());
        }

        private static readonly string[] EarlySceneOperations = { "activate", "unload", "unloadAtGate" };

        [UnityTest]
        public IEnumerator SceneCommandsDuringLoad([ValueSource(nameof(EarlySceneOperations))] string command)
        {
            var host = new GameObject("F8 scene command test");
            OverrideField(typeof(Util.Unity), "coroutineHelper", host.AddComponent<CoroutineHelper>());
            var events = new List<string>();
            var loader = assets.LoadSceneAsync(ProbeScene, LoadSceneMode.Additive, false,
                scene => events.Add(scene.isLoaded && scene.name == ProbeScene ? "loaded" : "invalid"));
            loader.SetOnCompleted(() => events.Add("resumed"));
            bool earlyUnload = command != "activate";
            try
            {
                if (command == "unloadAtGate")
                    yield return WaitUntilDone(() => loader.Progress >= 0.95f || loader.IsCompleted);
                if (earlyUnload)
                {
                    assets.UnloadSceneAsync(ProbeScene, true, callback: () => events.Add("released"));
                    assets.UnloadScene(ProbeScene, true, callback: () => events.Add("joined"));
                }
                else loader.AllowSceneActivation();

                // 回归失败时也要解锁 Unity 的原生队列，避免阻塞后续测试。
                yield return WaitUntilDone(() => loader.Progress >= 0.95f || loader.IsCompleted);
                float deadline = Time.realtimeSinceStartup + 5f;
                while (!loader.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                bool stalled = !loader.IsCompleted;
                if (stalled) loader.AllowSceneActivation();
                yield return WaitUntilDone(() => loader.IsCompleted);
                if (!earlyUnload)
                    assets.UnloadSceneAsync(ProbeScene, true, callback: () => events.Add("released"));
                yield return WaitUntilDone(() => events.Contains("released"));
                Assert.IsFalse(stalled, command);
                CollectionAssert.AreEqual(earlyUnload
                    ? new[] { "loaded", "resumed", "released", "joined" }
                    : new[] { "loaded", "resumed", "released" }, events);
                Assert.IsFalse(SceneManager.GetSceneByName(ProbeScene).IsValid());
                Assert.IsEmpty(bundles.GetAssetBundleLoaders());
            }
            finally
            {
                loader.AllowSceneActivation();
                UnityEngine.Object.DestroyImmediate(host);
                var scene = SceneManager.GetSceneByName(ProbeScene);
                if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            }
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

        [UnityTest, Category("F8Performance")]
        public IEnumerator CachedAssetOperationsPreserveReferences()
        {
            var loader = StartLoad();
            yield return WaitUntilDone(() => loader.LoaderSuccess);
            AssetHotPathBenchmarks.Run(assets, bundles, MainPath);
        }

        [UnityTest]
        public IEnumerator LoadAllPreservesEachPathAndItsActualType()
        {
            Dictionary<string, UnityEngine.Object> result = null;
            var loader = assets.LoadAllAsync(Main, values => result = values);
            yield return WaitUntilDone(() => result != null);
            Assert.IsTrue(loader.IsCompleted);
            Assert.IsInstanceOf<GameObject>(result[Prefab]);
            Assert.IsInstanceOf<TextAsset>(result[Note]);
            Assert.AreSame(result[Note], result["Note"]);
            Assert.AreSame(result[Prefab], result["Probe"]);
        }

        [UnityTest]
        public IEnumerator TypedBatchFiltersOtherTypesAndRetainsEachCall()
        {
            var prefabs = assets.LoadAll<GameObject>(Main);
            Assert.IsNotNull(prefabs[Prefab]);
            Assert.IsFalse(prefabs.ContainsKey(Note));
            Dictionary<string, TextAsset> notes = null;
            var loader = assets.LoadAllAsync<TextAsset>(Main, result => notes = result);
            yield return WaitUntilDone(() => loader.IsCompleted);
            Assert.IsNotNull(notes[Note]);
            Assert.IsFalse(notes.ContainsKey(Prefab));
            Assert.AreEqual(2, bundles.GetAssetBundleLoader(MainPath).TotalParentRefCount);
        }

        [Test]
        public void SynchronousLoadAllIndexesPathsAndPreservesSharedDependency()
        {
            var result = assets.LoadAll(Main);
            Assert.IsInstanceOf<GameObject>(result[Prefab]);
            Assert.IsInstanceOf<TextAsset>(result[Note]);
            var value = assets.Load<GameObject>(Main);
            Assert.AreSame(result[Prefab], value);
            Assert.AreEqual(2, bundles.GetAssetBundleLoader(Output + "/" + Shared).TotalParentRefCount);
            assets.Unload(Main, true);
            Assert.IsTrue(value.GetComponent<BoxCollider>().sharedMaterial != null);
            assets.Unload(Main, true);
            Assert.IsEmpty(bundles.GetAssetBundleLoaders());
        }

        [UnityTest]
        public IEnumerator SyncLoadJoinsPendingLocalBundleWithoutInvalidatingAsyncResult()
        {
            GameObject completed = null;
            var loader = assets.LoadAsync<GameObject>(Main, obj => completed = obj);
            var sync = assets.Load<GameObject>(Main);
            yield return WaitUntilDone(() => completed != null);
            Assert.AreSame(sync, completed);
            Assert.AreSame(sync, loader.GetAssetObject<GameObject>());
            Assert.AreEqual(2, bundles.GetAssetBundleLoader(MainPath).TotalParentRefCount);
        }

        private static void RegisterDirectory()
        {
            AssetBundleMap.Mappings["Memo"] = new AssetBundleMap.AssetMapping { AbName = Main, AssetPath = new[] { Note } };
            AssetBundleMap.Mappings["Both" + AssetService.DirSuffix] = new AssetBundleMap.AssetMapping
            {
                AbName = Main, AssetPath = new[] { Main, "", "Memo" }
            };
        }

        [Test]
        public void SyncDirectoryReadsEveryPathWithinTheSameBundle()
        {
            RegisterDirectory();
            var directory = assets.LoadDir("Both");
            Assert.AreEqual(2, directory.Loaders.Count);
            var root = bundles.GetAssetBundleLoader(MainPath);
            Assert.IsTrue(root.TryGetAsset(Prefab, out var prefab) && prefab is GameObject);
            Assert.IsTrue(root.TryGetAsset(Note, out var memo) && memo is TextAsset);
            Assert.AreEqual(2, root.TotalParentRefCount);
            assets.Unload(Main, true);
            assets.Unload("Memo", true);
            Assert.IsEmpty(bundles.GetAssetBundleLoaders());
        }

        [UnityTest]
        public IEnumerator DirectoryCoroutineYieldsAndRetainsEachMember()
        {
            RegisterDirectory();
            int steps = 0;
            foreach (var item in assets.LoadDirAsyncCoroutine("Both"))
            {
                steps++;
                var loader = item as BaseLoader;
                if (loader != null) yield return WaitUntilDone(() => loader.IsCompleted);
            }
            var root = bundles.GetAssetBundleLoader(MainPath);
            Assert.AreEqual(2, steps);
            Assert.AreEqual(2, root.TotalParentRefCount);
            Assert.IsTrue(root.TryGetAsset(Note, out var memo) && memo is TextAsset);
            Assert.AreEqual(2, bundles.GetAssetBundleLoader(Output + "/" + Shared).TotalParentRefCount);
        }

        [Test]
        public void CachedReadSelectsRequestedAssetAfterReadingASibling()
        {
            RegisterDirectory();
            var prefab = assets.Load<GameObject>(Main);
            var note = assets.Load("Memo", typeof(TextAsset));
            Assert.IsInstanceOf<TextAsset>(note);
            Assert.AreSame(note, assets.Load("Memo"));
            var loader = assets.LoadAsync<GameObject>(Main);
            Assert.IsTrue(loader.IsCompleted);
            Assert.AreSame(prefab, loader.GetAssetObject<GameObject>());
            Assert.AreEqual(4, bundles.GetAssetBundleLoader(MainPath).TotalParentRefCount);
        }

        [UnityTest]
        public IEnumerator SyncReadDuringNativeUnloadDoesNotReopenOrRetainTheBundle()
        {
            var root = StartLoad();
            yield return WaitUntilDone(() => root.LoaderSuccess);
            var dependency = bundles.GetAssetBundleLoader(Output + "/" + Shared);
            int releases = 0;
            bundles.UnloadAsync(MainPath, true, () => releases++);
            var rejected = assets.Load<GameObject>(Main);
            int held = root.TotalParentRefCount + dependency.TotalParentRefCount;
            yield return WaitUntilDone(() => releases == 1);
            Assert.IsTrue(rejected == null);
            Assert.AreEqual(0, held);
            Assert.IsEmpty(bundles.GetAssetBundleLoaders());
            Assert.IsNotNull(assets.Load<GameObject>(Main));
        }

        [UnityTest]
        public IEnumerator GlobalExpansionOnlyCountsBundlesRequestedAsRoots()
        {
            var loader = StartLoad();
            yield return WaitUntilDone(() => loader.LoaderSuccess);
            Assert.IsTrue(bundles.IsExpandFinished(MainPath));
            Assert.AreEqual(1f, bundles.GetExpandProgress(MainPath));
            Assert.IsTrue(bundles.IsExpandFinished());
            Assert.AreEqual(1f, bundles.GetExpandProgress());
        }

        [UnityTest]
        public IEnumerator ReentrantExpansionWaitsForItsOwnAsset()
        {
            var order = new List<string>();
            AssetBundleLoader loader = null;
            loader = StartLoad(_ =>
            {
                order.Add("prefab");
                loader.ExpandAsync(Note, typeof(TextAsset), callback: () => order.Add("note"));
                loader.SetOnCompleted(() => order.Add("note waiter"));
            });
            loader.SetOnCompleted(() => order.Add("prefab waiter"));
            yield return WaitUntilDone(() => order.Count >= 4);
            CollectionAssert.AreEqual(new[] { "prefab", "prefab waiter", "note", "note waiter" }, order);
        }

        [UnityTest]
        public IEnumerator ReopeningAfterSoftUnloadNotifiesWaitersEvenOnCachedExpansion()
        {
            var loader = StartLoad();
            yield return WaitUntilDone(() => loader.LoaderSuccess);
            bundles.Unload(MainPath);
            int completed = 0;
            var reopened = StartLoad(_ => completed++);
            reopened.SetOnCompleted(() => completed++);
            yield return WaitUntilDone(() => reopened.IsCompleted);
            Assert.AreEqual(2, completed);
            Assert.IsNotNull(reopened.GetAssetObject<GameObject>());
        }

        [UnityTest]
        public IEnumerator UnloadProgressTracksPendingAndNativeUnloadThroughCompletion()
        {
            var loader = StartLoad();
            int callbacks = 0;
            bundles.UnloadAsync(MainPath, false, () => callbacks++);
            bool globalPending = !bundles.IsUnloadFinished();
            bool rootPending = !bundles.IsUnloadFinished(MainPath);
            float progress = bundles.GetUnloadProgress(MainPath);
            yield return WaitUntilDone(() => callbacks == 1);
            Assert.IsTrue(globalPending && rootPending);
            Assert.That(progress, Is.InRange(0f, 1f));
            Assert.IsTrue(loader.IsUnloadFinished);
            Assert.IsTrue(bundles.IsUnloadFinished(MainPath));
            Assert.IsTrue(bundles.IsUnloadFinished());
            Assert.AreEqual(1f, bundles.GetUnloadProgress(MainPath));
            Assert.AreEqual(1f, bundles.GetUnloadProgress());
        }

        [UnityTest]
        public IEnumerator ConcurrentReadsOfOneAssetShareNativeRequest()
        {
            int callbacks = 0;
            const int callers = 32;
            var loader = StartLoad();
            yield return WaitUntilDone(() => loader.LoaderSuccess);
            var counter = typeof(AssetBundleLoader).GetField("assetLoadRequestCount",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(counter);
            for (int i = 0; i < callers; i++)
                loader.ExpandAsync(Note, typeof(TextAsset), callback: () => callbacks++);
            int inFlight = (int)counter.GetValue(loader);
            yield return WaitUntilDone(() => callbacks == callers);
            Assert.IsInstanceOf<TextAsset>(loader.GetAssetObject(Note));
            Assert.AreEqual(1, inFlight, "Identical reads must share the same native request.");
        }

        [UnityTest]
        public IEnumerator ReleaseByLoaderPreservesGroupOwnership()
        {
            var root = StartLoad();
            var same = StartLoad();
            Assert.AreSame(root, same);
            bundles.Unload(root, true);
            Assert.AreEqual(1, root.TotalParentRefCount);
            int releases = 0;
            bundles.UnloadAsync(root, true, () => releases++);
            yield return WaitUntilDone(() => releases == 1);
            Assert.IsEmpty(bundles.GetAssetBundleLoaders());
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
