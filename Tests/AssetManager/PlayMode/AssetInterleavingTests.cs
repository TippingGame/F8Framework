#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Access = F8Framework.Core.AssetManager.AssetAccessMode;
using AssetService = F8Framework.Core.AssetManager;

namespace F8Framework.AssetManager.PlayModeTests
{
    public partial class AssetBundleLoaderPlayModeTests
    {
        // 仅给 Tracker 注册本用例的管理器，避免启动业务模块并改写配置或更新队列。
        private void RegisterTrackerOwner()
        {
            var field = typeof(ModuleCenter).GetField("_coms", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(field);
            var list = (IList)Activator.CreateInstance(field.FieldType);
            var wrapper = field.FieldType.GetGenericArguments()[0];
            list.Add(Activator.CreateInstance(wrapper, assets, 0));
            OverrideField(typeof(ModuleCenter), "_coms", list);
        }

        private IEnumerator DrainLoaders()
        {
            yield return WaitUntilDone(() => bundles.GetAssetBundleLoaders().Count == 0 &&
                resources.GetResourceLoaders().Count == 0);
            Assert.IsTrue(bundles.IsUnloadFinished());
        }

        [UnityTest]
        public IEnumerator NestedCallbacksRetainTransitiveDependenciesAfterParentRelease()
        {
            var order = new List<string>();
            Material material = null;
            Texture referencedTexture = null;
            Sprite sprite = null;
            assets.LoadAsync<GameObject>("Root", prefab =>
            {
                if (prefab != null)
                {
                    referencedTexture = prefab.GetComponentInChildren<MeshRenderer>().sharedMaterial.mainTexture;
                    order.Add("root");
                }
                assets.LoadAsync<Material>("Branch", value =>
                {
                    material = value;
                    order.Add("material");
                    assets.LoadAsync<TextAsset>("ResBytes", bytes =>
                    {
                        if (bytes != null) order.Add("resource");
                        assets.LoadAsync<Sprite>("Leaf", item =>
                        {
                            sprite = item;
                            order.Add("sprite");
                        }, "Top");
                        assets.Unload("ResBytes", true);
                    });
                });
                assets.UnloadAsync("Root", true, () => order.Add("released"));
            });
            yield return WaitUntilDone(() => order.Count >= 5);
            CollectionAssert.AreEqual(new[] { "root", "material", "resource", "sprite" },
                order.Where(e => e != "released"));
            CheckAsset("Branch", material);
            Assert.AreEqual("Top", sprite.name);
            // Unity 打包时可为材质和精灵生成不同的贴图实例，分别检查两条引用的存活和来源。
            Assert.AreSame(referencedTexture, material.mainTexture);
            Assert.AreEqual("Leaf", material.mainTexture.name);
            Assert.AreSame(assets.GetAssetObject<Texture2D>("Leaf"), sprite.texture);
            assets.Unload("Branch", true);
            Assert.IsTrue(sprite.texture != null);
            assets.Unload("Leaf", true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator SameNamedSpritesFromDifferentPathsDoNotAlias()
        {
            Sprite first = null, second = null;
            int callbacks = 0;
            assets.LoadAsync<Sprite>("Leaf", sprite => { first = sprite; callbacks++; }, "Top");
            assets.LoadAsync<Sprite>("Second", sprite => { second = sprite; callbacks++; }, "Top");
            yield return WaitUntilDone(() => callbacks == 2);
            Assert.AreEqual("Top", first.name);
            Assert.AreEqual("Top", second.name);
            Assert.AreNotSame(first, second);
            Assert.AreNotSame(first.texture, second.texture);
            Assert.AreSame(first, assets.Load<Sprite>("Leaf", "Top"));
            Assert.AreSame(second, assets.GetAssetObject<Sprite>("Second", "Top"));
            Assert.AreSame(first.texture, assets.Load<Texture2D>("Leaf"));
            Assert.AreSame(second.texture, assets.Load<Texture2D>("Second"));
            foreach (string key in new[] { "Leaf", "Second", "Leaf", "Leaf", "Second" }) assets.Unload(key, true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator SubAssetCollectionsAreScopedToTheRequestedPath()
        {
            var first = assets.LoadSub<Sprite>("Leaf");
            Dictionary<string, Sprite> second = null;
            assets.LoadSubAsync<Sprite>("Second", callback: result => second = result);
            yield return WaitUntilDone(() => second != null);
            CollectionAssert.AreEquivalent(new[] { "Top", "Bottom" }, first.Keys);
            CollectionAssert.AreEquivalent(new[] { "Top", "Bottom" }, second.Keys);
            Assert.AreNotSame(first["Top"].texture, second["Top"].texture);
            var again = assets.LoadSub<Sprite>("Leaf");
            Assert.AreSame(first["Bottom"], again["Bottom"]);
            assets.Unload("Leaf", true);
            assets.Unload("Leaf", true);
            assets.Unload("Second", true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator MainTextureAndSpritesCanFinishInEitherOrder()
        {
            Texture2D main = null;
            Sprite top = null, bottom = null;
            int completed = 0;
            assets.LoadAsync<Sprite>("Leaf", o => { top = o; completed++; }, "Top");
            assets.LoadAsync<Texture2D>("Leaf", o => { main = o; completed++; });
            assets.LoadAsync<Sprite>("Leaf", o => { bottom = o; completed++; }, "Bottom");
            yield return WaitUntilDone(() => completed == 3);
            Assert.IsTrue(main && top && bottom);
            Assert.AreSame(main, top.texture);
            Assert.AreSame(main, bottom.texture);
            Assert.AreNotSame(top, bottom);
            for (int i = 0; i < 3; i++) assets.Unload("Leaf", true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator ReusingTrackerAfterClosingAnOwnerSuppressesOnlyItsOldCallback()
        {
            RegisterTrackerOwner();
            var tracker = new AssetLoadTracker();
            int stale = 0, fresh = 0;
            tracker.LoadAsync<GameObject>("Root", _ => stale++);
            tracker.ReleaseAll(true);
            tracker.LoadAsync<GameObject>("Root", value => { if (value != null) fresh++; });
            yield return WaitUntilDone(() => fresh + stale > 0 || !bundles.GetAssetBundleLoaders().Any());
            Assert.AreEqual(0, stale);
            Assert.AreEqual(1, fresh);
            CheckAsset("Root", assets.GetAssetObject<GameObject>("Root"));
            tracker.ReleaseAll(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator ReleasingPendingTrackerItemDoesNotReleaseItsSibling()
        {
            RegisterTrackerOwner();
            var tracker = new AssetLoadTracker();
            int closed = 0, visible = 0;
            tracker.LoadAsync<GameObject>("Root", _ => closed++);
            tracker.LoadAsync<GameObject>("Node", prefab => { if (prefab != null) visible++; });
            tracker.Release("Root", true);
            yield return WaitUntilDone(() => visible == 1 && bundles.IsUnloadFinished());
            Assert.AreEqual(0, closed);
            Assert.IsNull(bundles.GetAssetBundleLoader(Output + "/" + GraphBundle));
            CheckAsset("Node", assets.GetAssetObject<GameObject>("Node"));
            tracker.ReleaseAll(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator TrackerFailureDoesNotLeakOrReleaseAnotherOwner()
        {
            RegisterTrackerOwner();
            var tracker = new AssetLoadTracker();
            var independent = assets.Load<TextAsset>("ResBytes");
            int misses = 0;
            tracker.LoadAsync<GameObject>("ResBytes", obj => { if (obj == null) misses++; });
            yield return WaitUntilDone(() => misses == 1);
            tracker.ReleaseAll(true);
            Assert.IsNull(tracker.Load<GameObject>("ResBytes"));
            tracker.ReleaseAll(true);
            Assert.AreEqual(1, resources.GetResourceLoader(ResourceMap.Mappings["ResBytes"][0]).RefCount);
            Assert.AreSame(independent, assets.GetAssetObject<TextAsset>("ResBytes"));
            assets.Unload("ResBytes", true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator TwoOwnersMayLoadTheSameNameFromDifferentSources()
        {
            RegisterTrackerOwner();
            ResourceMap.Mappings["Root"] = ResourceMap.Mappings["ResBytes"];
            var ui = new AssetLoadTracker();
            var config = new AssetLoadTracker();
            var prefab = ui.Load<GameObject>("Root", mode: Access.ASSET_BUNDLE);
            var bytes = config.Load<TextAsset>("Root", mode: Access.RESOURCE);
            ui.ReleaseAll(true);
            Assert.IsTrue(prefab == null);
            Assert.IsTrue(bytes != null);
            Assert.AreSame(bytes, assets.GetAssetObject<TextAsset>("Root", mode: Access.RESOURCE));
            config.ReleaseAll(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator TrackerDirectoryAndNestedLoadCanCloseInOneCallback()
        {
            RegisterTrackerOwner();
            var tracker = new AssetLoadTracker();
            AssetBundleMap.Mappings["Panel" + AssetService.DirSuffix] = new AssetBundleMap.AssetMapping
            {
                AbName = GraphBundle, AssetPath = new[] { "Root", "Branch", "Leaf", "Root" }
            };
            int opens = 0, abandoned = 0;
            var directory = tracker.LoadDirAsync("Panel", () =>
            {
                opens++;
                tracker.LoadAsync<AudioClip>("Clip", _ => abandoned++);
                tracker.ReleaseAll(true);
            });
            yield return WaitUntilDone(() => opens == 1);
            yield return DrainLoaders();
            Assert.AreEqual(0, abandoned);
            Assert.IsTrue(directory.LoaderSuccess);
        }

        [UnityTest]
        public IEnumerator ClosingUiAndAudioWhileSharingMediaPreservesIndependentReader()
        {
            RegisterTrackerOwner();
            var go = new GameObject("F8 owner test");
            var item = go.AddComponent<BaseItem>();
            var audio = new AudioMusic { MusicSource = go.AddComponent<AudioSource>() };
            var tween = ModuleCenter.CreateModule<Tween>();
            int late = 0;
            AudioClip retained = null;
            try
            {
                audio.MusicSource.mute = true;
                audio.Load("Clip");
                item.LoadAssetAsync<AudioClip>("Clip", _ => late++);
                assets.LoadAsync<AudioClip>("Clip", o => retained = o);
                item.ClearAssetLoadTracker(true);
                audio.UnloadAll(true);
                yield return WaitUntilDone(() => retained != null);
                Assert.IsNull(audio.MusicSource.clip);
                Assert.AreEqual(0, late);
                Assert.AreEqual(1, bundles.GetAssetBundleLoader(Output + "/" + MediaBundle).TotalParentRefCount);
                assets.Unload("Clip", true);
                yield return DrainLoaders();
            }
            finally
            {
                item.ClearAssetLoadTracker(true);
                audio.UnloadAll(true);
                if (tween != null) ModuleCenter.DestroyModule<Tween>();
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void UntypedSubAssetReadDoesNotHideThePrimaryFromSubsequentLoadAll()
        {
            var item = assets.Load("Leaf", "Top");
            Assert.IsInstanceOf<Sprite>(item);
            var all = assets.LoadAll("Leaf");
            Assert.IsInstanceOf<Texture2D>(all[Samples["Leaf"].Path.ToLowerInvariant()]);
            Assert.AreSame(item, assets.LoadSub<Sprite>("Leaf")["Top"]);
            for (int i = 0; i < 3; i++) assets.Unload("Leaf", true);
            Assert.IsEmpty(bundles.GetAssetBundleLoaders());
        }

        [Test]
        public void ThrowingWarmCallbackDoesNotOrphanItsTrackerReference()
        {
            RegisterTrackerOwner();
            var owner = new AssetLoadTracker();
            var original = assets.Load<TextAsset>("ResBytes");
            Assert.Throws<InvalidOperationException>(() => owner.LoadAsync<TextAsset>("ResBytes", _ =>
            {
                owner.ReleaseAll(true);
                throw new InvalidOperationException("cached callback");
            }));
            Assert.AreEqual(1, resources.GetResourceLoader(ResourceMap.Mappings["ResBytes"][0]).RefCount);
            Assert.AreSame(original, assets.GetAssetObject<TextAsset>("ResBytes"));
            assets.Unload("ResBytes", true);
            Assert.IsEmpty(resources.GetResourceLoaders());
        }

        [UnityTest]
        public IEnumerator DifferentSpriteNamesShareOneNativeRequest()
        {
            var loader = (AssetBundleLoader)assets.LoadAsync<Texture2D>("Leaf");
            yield return WaitUntilDone(() => loader.IsCompleted);
            int completed = 0;
            for (int i = 0; i < 32; i++)
            {
                string name = i % 2 == 0 ? "Top" : "Bottom";
                assets.LoadAsync<Sprite>("Leaf", sprite =>
                {
                    if (sprite != null && sprite.name == name) completed++;
                }, name);
            }
            var counter = typeof(AssetBundleLoader).GetField("assetLoadRequestCount", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(counter);
            int requests = (int)counter.GetValue(loader);
            yield return WaitUntilDone(() => loader.IsCompleted);
            Assert.AreEqual(1, requests);
            Assert.AreEqual(32, completed);
            for (int i = 0; i < 33; i++) assets.Unload("Leaf", true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator CachedCollectionAndSubAssetReadsDoNotReissueNativeRequests()
        {
            var all = assets.LoadAll("Leaf");
            var first = assets.LoadSub<Sprite>("Leaf");
            Assert.AreEqual(2, first.Count);
            int callbacks = 0;
            var same = assets.LoadAllAsync("Leaf", result => { if (result == all) callbacks++; });
            var sub = assets.LoadSubAsync<Sprite>("Leaf", callback: values =>
            {
                if (values["Top"] == first["Top"]) callbacks++;
            });
            bool synchronous = same.IsCompleted && sub.IsCompleted && callbacks == 2;
            yield return WaitUntilDone(() => callbacks == 2);
            Assert.IsTrue(synchronous);
            Assert.AreEqual(4, bundles.GetAssetBundleLoader(Output + "/" + TextureBundle).TotalParentRefCount);
            for (int i = 0; i < 4; i++) assets.Unload("Leaf", true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator MixedCollectionAndIndividualReadsCanReleaseBeforeExpansion()
        {
            var events = new List<string>();
            assets.LoadAllAsync("Leaf", collection =>
            {
                if (collection[Samples["Second"].Path.ToLowerInvariant()] is Texture2D) events.Add("all");
            });
            assets.LoadSubAsync<Sprite>("Second", callback: sprites =>
            {
                if (sprites["Top"].texture.name == "Second") events.Add("second");
            });
            assets.LoadAsync<Sprite>("Leaf", value =>
            {
                if (value != null && value.texture.name == "Leaf") events.Add("first");
            }, "Top");
            assets.Unload("Second", true);
            assets.Unload("Leaf", true);
            assets.UnloadAsync("Leaf", true, () => events.Add("unloaded"));
            yield return DrainLoaders();
            CollectionAssert.AreEqual(new[] { "all", "second", "first", "unloaded" }, events);
        }

        [Test]
        public void ReleasingOneSpriteByObjectPreservesTheOtherReadersOfItsSheet()
        {
            var first = assets.LoadSub<Sprite>("ResLeaf");
            var second = assets.LoadSub<Sprite>("ResLeaf");
            var path = ResourceMap.Mappings["ResLeaf"][0];
            Assert.AreSame(first["Bottom"], second["Bottom"]);
            resources.Unload(first["Bottom"], true);
            Assert.AreEqual(1, resources.GetResourceLoader(path).RefCount);
            Assert.IsTrue(second["Bottom"] != null && second["Top"] != null);
            resources.Unload(second["Top"], true);
            Assert.IsEmpty(resources.GetResourceLoaders());
        }

        [UnityTest]
        public IEnumerator ResourcesKeepBothMainTextureAndSpriteByType()
        {
            Sprite sprite = null;
            Texture2D texture = null;
            int completed = 0;
            assets.LoadAsync<Sprite>("ResLeaf", value => { sprite = value; completed++; });
            assets.LoadAsync<Texture2D>("ResLeaf", value => { texture = value; completed++; });
            yield return WaitUntilDone(() => completed == 2);
            Assert.IsTrue(sprite != null && texture != null);
            Assert.AreSame(sprite, assets.GetAssetObject<Sprite>("ResLeaf"));
            Assert.AreSame(texture, assets.GetAssetObject<Texture2D>("ResLeaf"));
            var top = assets.Load<Sprite>("ResLeaf", "Top");
            Assert.AreEqual("Top", top.name);
            Assert.AreEqual(2, assets.LoadSub<Sprite>("ResLeaf").Count);
            for (int i = 0; i < 4; i++) assets.Unload("ResLeaf", true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator WarmTrackerCallbackCanCloseAndReopenItself()
        {
            RegisterTrackerOwner();
            var owner = new AssetLoadTracker();
            var original = assets.Load<GameObject>("Root");
            int callbacks = 0;
            owner.LoadAsync<GameObject>("Root", value =>
            {
                if (ReferenceEquals(value, original)) callbacks++;
                owner.ReleaseAll(true);
                owner.LoadAsync<GameObject>("Root", item => { if (item == original) callbacks++; });
            });
            Assert.AreEqual(2, callbacks);
            Assert.AreEqual(2, bundles.GetAssetBundleLoader(Output + "/" + GraphBundle).TotalParentRefCount);
            owner.ReleaseAll(true);
            CheckAsset("Root", original);
            assets.Unload("Root", true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator ClosingOwnerDuringBatchSuppressesCallbacksButDrainsAllWaiters()
        {
            RegisterTrackerOwner();
            var owner = new AssetLoadTracker();
            int stale = 0, waiters = 0;
            var all = owner.LoadAllAsync<Texture2D>("Leaf", _ => stale++);
            var sub = owner.LoadSubAsync<Sprite>("Second", callback: _ => stale++);
            all.SetOnCompleted(() => waiters++);
            sub.SetOnCompleted(() => waiters++);
            owner.ReleaseAll(true);
            owner.ReleaseAll(true);
            yield return DrainLoaders();
            Assert.AreEqual(0, stale);
            Assert.AreEqual(2, waiters);
        }

        [UnityTest]
        public IEnumerator CollectionReleaseThenReacquireRefreshesEveryDependency()
        {
            Material first = assets.Load<Material>("Branch");
            assets.UnloadAsync("Branch", true);
            int completed = 0;
            var second = assets.LoadAsync<GameObject>("Root", value =>
            {
                if (value != null) completed++;
            });
            yield return WaitUntilDone(() => second.IsCompleted && completed == 1);
            Assert.IsTrue(first == null);
            CheckAsset("Root", assets.GetAssetObject<GameObject>("Root"));
            assets.Unload("Root", true);
            yield return DrainLoaders();
        }

        private void CheckOwners(List<string> held, bool rootUsesNodeBundle, int seed, int step)
        {
            // Unity 6 会内联嵌套预制体。除这条可变的边外，手工核算每个包的引用数。
            int root = 0, node = 0, branch = 0, textures = 0, mesh = 0;
            foreach (string key in held)
            {
                if (key == "Root") root++;
                if (key == "Node") node++;
                if (key == "Branch") branch++;
                if (key == "Leaf" || key == "Second") textures++;
                if (key == "Triangle") mesh++;
            }
            void Expect(string bundle, int count)
            {
                var loader = bundles.GetAssetBundleLoader(Output + "/" + bundle);
                int actual = loader?.TotalParentRefCount ?? 0;
                if (actual != count) Assert.Fail($"seed {seed}, step {step}, {bundle}: {actual} != {count}");
            }
            Expect(GraphBundle, root);
            Expect("f8node", (rootUsesNodeBundle ? root : 0) + node);
            Expect(BranchBundle, root + node + branch);
            Expect("f8shader", root + node + branch);
            Expect("f8mesh", root + node + mesh);
            Expect(TextureBundle, root + node + branch + textures);
        }

        private static readonly int[] Seeds = { 17, 73, 301, 498, 1337, 2048, 7654, 8191 };

        private static bool RootUsesNodeBundle()
        {
            var manifestBundle = AssetBundle.LoadFromFile(Output + "/" + URLSetting.GetPlatformName());
            try
            {
                var manifest = manifestBundle.LoadAsset<AssetBundleManifest>("AssetBundleManifest");
                return manifest.GetAllDependencies(GraphBundle).Contains("f8node");
            }
            finally { manifestBundle.Unload(true); }
        }

        [UnityTest]
        public IEnumerator MixedLoadReleaseStorm([ValueSource(nameof(Seeds))] int seed)
        {
            const int operations = 160;
            bool rootUsesNodeBundle = RootUsesNodeBundle();
            string[] keys = { "Root", "Node", "Branch", "Leaf", "Clip", "Bytes", "ResBytes", "ResClip", "Triangle", "Second" };
            var random = new System.Random(seed);
            var held = new List<string>();
            int started = 0, completed = 0, released = 0, requestedReleases = 0;
            var errors = new List<string>();
            var seen = new HashSet<int>();
            for (int step = 0; step < operations; step++)
            {
                if (held.Count == 0 || random.Next(100) < 53)
                {
                    int id = step;
                    string key = keys[random.Next(keys.Length)];
                    string sample = key.StartsWith("Res", StringComparison.Ordinal) ? key.Substring(3) : key;
                    var type = Samples[sample].Type;
                    held.Add(key);
                    started++;
                    assets.LoadAsync(key, type, value =>
                    {
                        completed++;
                        if (!seen.Add(id)) errors.Add($"duplicate {seed}/{id}");
                        if (value == null || !type.IsInstanceOfType(value)) errors.Add($"{seed}/{id} {key}");
                    });
                }
                else
                {
                    int index = random.Next(held.Count);
                    string key = held[index];
                    held.RemoveAt(index);
                    if (random.Next(2) == 0) assets.Unload(key, true);
                    else
                    {
                        requestedReleases++;
                        assets.UnloadAsync(key, true, () => released++);
                    }
                }
                if (step % 11 == 10) { bundles.OnUpdate(); yield return null; }
                CheckOwners(held, rootUsesNodeBundle, seed, step);
            }
            foreach (string key in held)
            {
                requestedReleases++;
                assets.UnloadAsync(key, true, () => released++);
            }
            yield return DrainLoaders();
            Assert.IsEmpty(errors, string.Join(", ", errors));
            Assert.AreEqual(started, completed, "Load callback count, seed " + seed);
            Assert.AreEqual(requestedReleases, released, "Unload callback count, seed " + seed);
        }
    }
}
#endif
