#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Access = F8Framework.Core.AssetManager.AssetAccessMode;

namespace F8Framework.AssetManager.PlayModeTests
{
    public partial class AssetBundleLoaderPlayModeTests
    {
        [UnityTest]
        public IEnumerator CatalogHandlesKeepTypedResultsUntilTheirOwnRelease()
        {
            var handles = new List<(string key, AssetHandle<Object> request)>();
            foreach (var pair in Samples)
            {
                handles.Add((pair.Key, assets.LoadHandleAsync(pair.Key, pair.Value.Type)));
                handles.Add((pair.Key, assets.LoadHandleAsync("Res" + pair.Key, pair.Value.Type)));
            }
            yield return WaitUntilDone(() => handles.TrueForAll(entry => entry.request.IsCompleted));
            for (int i = handles.Count - 1; i >= 0; --i)
            {
                var (key, request) = handles[i];
                Assert.AreEqual(Samples[key].Type, request.AssetType);
                CheckAsset(key, request.Result);
                var copy = assets.LoadHandle(request.AssetName, request.AssetType);
                Assert.AreSame(request.Result, copy.Result);
                request.Release(true);
                CheckAsset(key, copy.Result);
                copy.Release(true);
            }
            yield return DrainLoaders();
        }

        [Test]
        public void InvalidRuntimeTypeIsRejectedBeforeAcquiringAReference()
        {
            int calls = 0;
            var invalid = assets.LoadHandleAsync("Root", typeof(string), h =>
            {
                if (h.Status == AssetHandleStatus.Failed) calls++;
            });
            Assert.AreEqual(1, calls);
            StringAssert.Contains("System.String", invalid.Error);
            Assert.IsEmpty(bundles.GetAssetBundleLoaders());
            Assert.IsEmpty(resources.GetResourceLoaders());
        }

        [UnityTest]
        public IEnumerator MixedHandleReleaseStorm([ValueSource(nameof(Seeds))] int seed)
        {
            bool rootUsesNodeBundle = RootUsesNodeBundle();
            string[] keys = { "Root", "Node", "Branch", "Leaf", "Second", "Triangle", "Bytes", "ResBytes" };
            var random = new System.Random(seed);
            var names = new List<string>();
            var pending = new List<AssetHandle<Object>>();
            var notified = new HashSet<AssetHandle<Object>>();
            var errors = new List<string>();
            int started = 0;
            for (int step = 0; step < 160; step++)
            {
                if (names.Count == 0 || random.Next(100) < 55)
                {
                    string name = keys[random.Next(keys.Length)];
                    var type = Samples[name == "ResBytes" ? "Bytes" : name].Type;
                    started++;
                    var handle = assets.LoadHandleAsync(name, type, current =>
                    {
                        if (!notified.Add(current)) errors.Add("duplicate " + name);
                        if (!current.IsReleased && (current.Result == null || !type.IsInstanceOfType(current.Result)))
                            errors.Add("invalid " + name);
                    });
                    names.Add(name);
                    pending.Add(handle);
                }
                else
                {
                    int index = random.Next(names.Count);
                    var handle = pending[index];
                    handle.Release(true);
                    handle.Dispose();
                    names.RemoveAt(index);
                    pending.RemoveAt(index);
                }
                if (step % 7 == 0) assets.Unload(keys[random.Next(keys.Length)], true);
                if (step % 11 == 10) { bundles.OnUpdate(); yield return null; }
                CheckOwners(names, rootUsesNodeBundle, seed, step);
                int expected = 0;
                foreach (string key in names) if (key == "ResBytes") expected++;
                int actual = resources.GetResourceLoader(ResourceMap.Mappings["ResBytes"][0])?.RefCount ?? 0;
                if (expected != actual) Assert.Fail($"seed {seed}, step {step}, ResBytes: {actual} != {expected}");
            }
            yield return WaitUntilDone(() => pending.TrueForAll(h => h.IsCompleted));
            foreach (var handle in pending)
            {
                if (!handle.IsSuccess || handle.Result == null) errors.Add("lost " + handle.AssetName);
                handle.Release(true);
            }
            yield return DrainLoaders();
            Assert.AreEqual(started, notified.Count, "seed " + seed);
            Assert.IsEmpty(errors, string.Join(", ", errors));
        }

        [UnityTest]
        public IEnumerator HandlesKeepResultsForDifferentAssetsInOneBundle()
        {
            AssetBundleMap.Mappings["Text"] = new AssetBundleMap.AssetMapping
            {
                AbName = Main, AssetPath = new[] { Note }
            };
            var prefab = assets.LoadHandleAsync<GameObject>(Main);
            var note = assets.LoadHandleAsync<TextAsset>("Text");
            yield return WaitUntilDone(() => prefab.IsCompleted && note.IsCompleted);
            Assert.IsTrue(prefab.IsSuccess && note.IsSuccess);
            var value = prefab.Result;
            Assert.IsNotNull(value.GetComponent<BoxCollider>());
            Assert.IsTrue(note.Result != null);
            var same = assets.LoadHandleAsync<GameObject>(Main);
            Assert.AreSame(value, same.Result);
            Assert.AreEqual(3, bundles.GetAssetBundleLoader(MainPath).TotalParentRefCount);
            prefab.Release(true);
            prefab.Release(true);
            prefab.Dispose();
            Assert.IsTrue(prefab.IsReleased);
            Assert.IsNull(prefab.Result);
            Assert.AreEqual(2, bundles.GetAssetBundleLoader(MainPath).TotalParentRefCount);
            same.Release(true);
            Assert.IsTrue(note.Result != null);
            note.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator SameNameHandlesAndLegacyUnloadCannotConsumeEachOther()
        {
            ResourceMap.Mappings["Root"] = ResourceMap.Mappings["ResBytes"];
            var prefab = assets.LoadHandleAsync<GameObject>("Root", mode: Access.ASSET_BUNDLE);
            var bytes = assets.LoadHandleAsync<TextAsset>("Root", mode: Access.RESOURCE);
            int released = 0;
            assets.UnloadAsync("Root", true, () => released++);
            yield return WaitUntilDone(() => prefab.IsCompleted && bytes.IsCompleted && released == 1);
            CheckAsset("Root", prefab.Result);
            CheckAsset("Bytes", bytes.Result);
            Assert.AreSame(bytes.Result, assets.Load<TextAsset>("Root", mode: Access.RESOURCE));
            assets.Unload("Root", true);
            Assert.AreEqual(1, resources.GetResourceLoader(ResourceMap.Mappings["ResBytes"][0]).RefCount);
            Assert.AreEqual(1, bundles.GetAssetBundleLoader(Output + "/" + GraphBundle).TotalParentRefCount);
            bytes.Release(true);
            Assert.IsEmpty(resources.GetResourceLoaders());
            CheckAsset("Root", prefab.Result);
            prefab.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator RemoveMappingsBeforeReleasingHandlesUsesOriginalLoaders()
        {
            var original = assets.LoadHandle<GameObject>("Root");
            var originalBytes = assets.LoadHandle<TextAsset>("ResBytes");
            AssetBundleMap.Mappings["Root"] = AssetBundleMap.Mappings["Node"];
            ResourceMap.Mappings["ResBytes"] = ResourceMap.Mappings["ResJson"];
            var changed = assets.LoadHandle<GameObject>("Root");
            var changedBytes = assets.LoadHandle<TextAsset>("ResBytes");
            ResourceMap.Mappings.Remove("ResBytes");
            AssetBundleMap.Mappings.Remove("Root");
            original.Release(true);
            originalBytes.Release(true);
            CheckAsset("Node", changed.Result);
            CheckAsset("Json", changedBytes.Result);
            Assert.IsNull(bundles.GetAssetBundleLoader(Output + "/" + GraphBundle));
            Assert.AreEqual(1, resources.GetResourceLoaders().Count);
            changed.Release(true);
            changedBytes.Release(true);
            yield return DrainLoaders();
        }

        private static async Task<AssetHandle<T>> WaitForHandle<T>(AssetHandle<T> handle)
        {
            return await handle;
        }

        [UnityTest]
        public IEnumerator EarlyHandleReleaseCompletesAwaitersOnceWhileSiblingLoads()
        {
            int released = 0, resumed = 0;
            var cancelled = assets.LoadHandleAsync<GameObject>("Root", h =>
            {
                if (h.IsReleased && h.Result == null) released++;
            });
            var reader = assets.LoadHandleAsync<GameObject>("Root");
            var cancelledTask = WaitForHandle(cancelled);
            var readerTask = WaitForHandle(reader);
            Assert.IsFalse(cancelled.IsCompleted);
            Assert.IsTrue(((IEnumerator)reader).MoveNext());
            cancelled.SetOnCompleted(() => resumed++);
            cancelled.Release(true);
            cancelled.Dispose();
            Assert.AreEqual(1, released);
            Assert.AreEqual(1, resumed);
            Assert.AreEqual(AssetHandleStatus.Released, cancelled.Status);
            Assert.IsFalse(((IEnumerator)cancelled).MoveNext());
            yield return WaitUntilDone(() => readerTask.IsCompleted && cancelledTask.IsCompleted);
            Assert.AreSame(cancelled, cancelledTask.Result);
            Assert.AreSame(reader, readerTask.Result);
            CheckAsset("Root", reader.Result);
            Assert.AreEqual(1f, reader.Progress);
            Assert.IsNull(reader.Error);
            Assert.IsNull(cancelled.Result);
            Assert.AreEqual(1, released);
            Assert.AreEqual(1, resumed);
            Assert.AreEqual(1, bundles.GetAssetBundleLoader(Output + "/" + GraphBundle).TotalParentRefCount);
            reader.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator LastHandleMayReleaseBeforeTheUnderlyingRead()
        {
            var resource = assets.LoadHandleAsync<AudioClip>("ResClip");
            var prefab = assets.LoadHandleAsync<GameObject>("Root");
            resource.Release(true);
            prefab.Release(true);
            yield return resource;
            yield return prefab;
            yield return DrainLoaders();
            Assert.IsTrue(resource.IsReleased && prefab.IsReleased);
            Assert.IsNull(prefab.Result);
            Assert.IsNull(resource.Result);
        }

        [UnityTest]
        public IEnumerator HandleFailureRollsBackOnlyTheFailedRequest()
        {
            var first = assets.LoadHandleAsync<TextAsset>("ResBytes");
            var bad = assets.LoadHandleAsync<GameObject>("ResBytes");
            var good = assets.LoadHandleAsync<GameObject>(Main);
            LogAssert.Expect(LogType.Error, "加载资产对象失败，请检查类型：UnityEngine.AudioClip，路径：" + Prefab);
            var wrong = assets.LoadHandleAsync<AudioClip>(Main);
            yield return WaitUntilDone(() => first.IsCompleted && bad.IsCompleted && good.IsCompleted && wrong.IsCompleted);
            Assert.AreEqual(AssetHandleStatus.Failed, bad.Status);
            Assert.AreEqual(AssetHandleStatus.Failed, wrong.Status);
            StringAssert.Contains("ResBytes", bad.Error);
            StringAssert.Contains("AudioClip", wrong.Error);
            Assert.IsNull(wrong.Result);
            bad.Release(true);
            wrong.Dispose();
            CheckAsset("Bytes", first.Result);
            Assert.IsTrue(good.Result != null);
            Assert.AreEqual(1, resources.GetResourceLoader(ResourceMap.Mappings["ResBytes"][0]).RefCount);
            Assert.AreEqual(1, bundles.GetAssetBundleLoader(MainPath).TotalParentRefCount);
            first.Release(true);
            good.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator FailedHandleCanRetryInsideItsCallback()
        {
            AssetHandle<TextAsset> retry = null;
            var bad = assets.LoadHandleAsync<GameObject>("ResBytes", h =>
            {
                if (h.Status == AssetHandleStatus.Failed) retry = assets.LoadHandleAsync<TextAsset>("ResBytes");
            });
            yield return WaitUntilDone(() => retry != null && retry.IsCompleted);
            CheckAsset("Bytes", retry.Result);
            Assert.AreEqual(1, resources.GetResourceLoader(ResourceMap.Mappings["ResBytes"][0]).RefCount);
            bad.Dispose();
            retry.Release(true);
            yield return DrainLoaders();
        }

        [Test]
        public void InvalidPathAndSynchronousTypeMismatchAreTerminal()
        {
            ResourceMap.Mappings["Missing"] = Array.Empty<string>();
            int callbacks = 0;
            var missing = assets.LoadHandleAsync<TextAsset>("Missing", h =>
            {
                if (h.IsCompleted && !h.IsSuccess) callbacks++;
            });
            Assert.AreEqual(1, callbacks);
            Assert.AreEqual(AssetHandleStatus.Failed, missing.Status);
            StringAssert.Contains("Missing", missing.Error);
            var failed = assets.LoadHandle<GameObject>("ResClip");
            Assert.AreEqual(AssetHandleStatus.Failed, failed.Status);
            Assert.IsEmpty(resources.GetResourceLoaders());
            LogAssert.Expect(LogType.Error, "加载资产对象失败，请检查类型：UnityEngine.AudioClip，路径：" + Prefab);
            var mismatch = assets.LoadHandle<AudioClip>(Main);
            Assert.AreEqual(AssetHandleStatus.Failed, mismatch.Status);
            Assert.IsEmpty(bundles.GetAssetBundleLoaders());
        }

        [UnityTest]
        public IEnumerator CachedHandleCallbackCanReleaseAndReacquire()
        {
            var root = assets.LoadHandle<GameObject>("Root");
            AssetHandle<GameObject> nested = null;
            var closed = assets.LoadHandleAsync<GameObject>("Root", current =>
            {
                current.Release(true);
                nested = assets.LoadHandle<GameObject>("Root");
            });
            Assert.IsTrue(closed.IsReleased);
            Assert.IsNotNull(nested);
            Assert.AreSame(root.Result, nested.Result);
            Assert.AreEqual(2, bundles.GetAssetBundleLoader(Output + "/" + GraphBundle).TotalParentRefCount);
            root.Release(true);
            CheckAsset("Root", nested.Result);
            nested.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator ThrowingHandleListenerCannotBlockLaterWaiters()
        {
            var handle = assets.LoadHandleAsync<TextAsset>("ResBytes");
            int resumed = 0;
            LogAssert.Expect(LogType.Exception, new Regex("InvalidOperationException: F8 handle listener"));
            handle.SetOnCompleted(() => throw new InvalidOperationException("F8 handle listener"));
            handle.SetOnCompleted(h => { if (h.IsSuccess) resumed++; });
            yield return handle;
            Assert.AreEqual(1, resumed);
            handle.SetOnCompleted(() => resumed++);
            Assert.AreEqual(2, resumed);
            handle.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator SubAssetAndCollectionHandlesHaveIsolatedResults()
        {
            var first = assets.LoadHandleAsync<Sprite>("Leaf", subAssetName: "Top");
            var second = assets.LoadHandleAsync<Sprite>("Second", subAssetName: "Top");
            var batch = assets.LoadSubHandleAsync<Sprite>("Leaf");
            var all = assets.LoadAllHandleAsync<Texture2D>("Second");
            yield return WaitUntilDone(() => first.IsCompleted && second.IsCompleted && batch.IsCompleted && all.IsCompleted);
            Assert.AreNotSame(first.Result, second.Result);
            Assert.AreSame(batch.Result["Top"], first.Result);
            Assert.AreEqual("Second", second.Result.texture.name);
            var copy = assets.LoadSubHandle<Sprite>("Leaf");
            var other = assets.LoadAllHandle<Texture2D>("Leaf");
            batch.Result.Clear();
            all.Result.Clear();
            Assert.AreEqual(2, copy.Result.Count);
            Assert.AreSame(first.Result, copy.Result["Top"]);
            Assert.IsTrue(other.Result.ContainsKey(Samples["Second"].Path.ToLowerInvariant()));
            first.Release(true);
            all.Release(true);
            copy.Release(true);
            batch.Release(true);
            second.Release(true);
            Assert.IsTrue(other.Result[Samples["Leaf"].Path.ToLowerInvariant()] != null);
            other.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator EmptyTypedBatchRollsBackWithoutAffectingAnotherHandle()
        {
            var reader = assets.LoadSubHandle<Sprite>("ResLeaf");
            var empty = assets.LoadAllHandleAsync<AudioClip>("ResLeaf");
            Assert.AreEqual(AssetHandleStatus.Failed, empty.Status);
            Assert.IsNull(empty.Result);
            Assert.IsNotEmpty(empty.Error);
            Assert.AreEqual(1, resources.GetResourceLoader(ResourceMap.Mappings["ResLeaf"][0]).RefCount);
            resources.Unload(reader.Result["Top"], true);
            Assert.IsTrue(reader.Result["Bottom"] != null);
            reader.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator ReentrantUnloadCannotConsumeCachedHandleOrItsDependency()
        {
            AssetHandle<GameObject> next = null;
            int callbacks = 0;
            assets.LoadAsync<GameObject>(Main, _ =>
            {
                assets.UnloadAsync(Main, true, () =>
                {
                    callbacks++;
                    assets.Unload(Main, true);
                });
                next = assets.LoadHandle<GameObject>(Main);
            });
            yield return WaitUntilDone(() => next != null && callbacks == 1);
            Assert.IsTrue(next.IsSuccess);
            Assert.AreEqual(1, bundles.GetAssetBundleLoader(MainPath).TotalParentRefCount);
            Assert.AreEqual(1, bundles.GetAssetBundleLoader(Output + "/" + Shared).TotalParentRefCount);
            Assert.IsTrue(next.Result.GetComponent<BoxCollider>().sharedMaterial != null);
            next.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator PreviousUnloadCallbackCannotReleaseTheNewHandle()
        {
            int callbacks = 0;
            assets.LoadAsync<GameObject>(Main);
            assets.UnloadAsync(Main, true, () =>
            {
                callbacks++;
                assets.Unload(Main, true);
            });
            // 复用仍在加载的包时，上一轮卸载通知可能在本轮入口返回前同步执行。
            var next = assets.LoadHandleAsync<GameObject>(Main);
            yield return WaitUntilDone(() => next.IsCompleted && callbacks > 0);
            var main = bundles.GetAssetBundleLoader(MainPath);
            int count = main?.TotalParentRefCount ?? 0;
            bool available = next.IsSuccess && next.Result != null;
            next.Release(true);
            yield return DrainLoaders();
            Assert.AreEqual(1, callbacks);
            Assert.IsTrue(available);
            Assert.AreEqual(1, count);
        }

        [UnityTest]
        public IEnumerator HandlesSurviveNativeUnloadAndSynchronousConflict()
        {
            var old = assets.Load<GameObject>(Main);
            assets.UnloadAsync(Main, true);
            var sync = assets.LoadHandle<GameObject>(Main);
            Assert.AreEqual(AssetHandleStatus.Failed, sync.Status);
            var reload = assets.LoadHandleAsync<GameObject>(Main);
            sync.Dispose();
            yield return WaitUntilDone(() => reload.IsCompleted);
            Assert.IsTrue(old == null);
            Assert.IsTrue(reload.Result != null);
            Assert.AreEqual(1, bundles.GetAssetBundleLoader(MainPath).TotalParentRefCount);
            reload.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator EditorHandlesKeepTheirOwnResultsWhenCacheChanges()
        {
            assets.IsEditorMode = true;
            string path = Samples["Leaf"].Path;
            AssetBundleMap.Mappings["Leaf"].AssetPath = new[] { path };
            var cache = AssetDatabaseManager.Instance.GetEditorLoaders();
            cache.TryGetValue(path, out var previous);
            cache.Remove(path);
            try
            {
                var legacy = assets.Load<Texture2D>("Leaf");
                Assert.IsTrue(legacy != null);
                var top = assets.LoadHandleAsync<Sprite>("Leaf", subAssetName: "Top");
                var bottom = assets.LoadHandle<Sprite>("Leaf", "Bottom");
                var sheet = assets.LoadSubHandleAsync<Sprite>("Leaf");
                Assert.IsTrue(top.IsCompleted && bottom.IsCompleted && sheet.IsCompleted);
                Assert.AreEqual("Top", top.Result.name);
                Assert.AreEqual("Bottom", bottom.Result.name);
                bottom.Release(true);
                top.Dispose();
                Assert.AreEqual(2, sheet.Result.Count);
                Assert.IsTrue(sheet.Result["Top"] != null);
                sheet.Release(true);
                Assert.IsTrue(cache[path].LoaderSuccess);
                Assert.AreSame(legacy, assets.GetAssetObject<Texture2D>("Leaf"));
            }
            finally
            {
                cache.Remove(path);
                if (previous != null) cache[path] = previous;
                assets.IsEditorMode = false;
            }
            yield break;
        }

        [UnityTest]
        public IEnumerator HandleKeepsRequestedPathIfMappingArrayChangesDuringTheRead()
        {
            var path = AssetBundleMap.Mappings[Main].AssetPath;
            var pending = assets.LoadHandleAsync<GameObject>(Main);
            path[0] = Note;
            var next = assets.LoadHandleAsync<TextAsset>(Main);
            yield return WaitUntilDone(() => pending.IsCompleted && next.IsCompleted);
            Assert.IsTrue(pending.IsSuccess, pending.Error);
            Assert.IsTrue(next.IsSuccess, next.Error);
            Assert.IsNotNull(pending.Result.GetComponent<BoxCollider>());
            Assert.IsTrue(next.Result != null);
            pending.Release(true);
            next.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator ShutdownRejectsNewHandlesCreatedByReleaseCallbacks()
        {
            var pending = assets.LoadHandleAsync<GameObject>("Root");
            AssetHandle<TextAsset> nested = null;
            pending.SetOnCompleted(() => nested = assets.LoadHandle<TextAsset>("ResBytes"));
            assets.OnTermination();
            assets = null;
            yield return WaitUntilDone(() => bundles.IsUnloadFinished());
            bundles.UnloadUnused();
            Assert.IsNotNull(nested);
            Assert.AreEqual(AssetHandleStatus.Failed, nested.Status);
            Assert.IsNotEmpty(nested.Error);
            Assert.IsEmpty(resources.GetResourceLoaders());
            yield return DrainLoaders();
        }

        [UnityTest]
        public IEnumerator ModuleShutdownReleasesPendingAndCompletedHandles()
        {
            var completed = assets.LoadHandle<TextAsset>("ResBytes");
            var pending = assets.LoadHandleAsync<GameObject>("Root");
            int resumes = 0;
            pending.SetOnCompleted(() => resumes++);
            assets.OnTermination();
            assets = null;
            Assert.IsTrue(completed.IsReleased && pending.IsReleased);
            Assert.IsNull(completed.Result);
            Assert.AreEqual(1, resumes);
            yield return WaitUntilDone(() => bundles.IsUnloadFinished());
            resources.UnloadUnused();
            bundles.UnloadUnused();
            yield return DrainLoaders();
            Assert.AreEqual(1, resumes);
        }
    }
}
#endif
