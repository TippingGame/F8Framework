#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Access = F8Framework.Core.AssetManager.AssetAccessMode;

namespace F8Framework.AssetManager.PlayModeTests
{
    public partial class AssetBundleLoaderPlayModeTests
    {
        private const Access Remote = Access.REMOTE_ASSET_BUNDLE;
        private LoopbackBundleServer server;

        // AssetTestContext 已隔离 F8GamePrefs。地址覆盖也在同一轮 teardown 中恢复。
        private void ConfigureHttp(string address, bool force, int offset = 0)
        {
            OverrideField(typeof(GameConfig), "_assetRemoteAddressGetter", null);
            GameConfig.SetAssetRemoteBaseAddressGetter(() => address);
            F8GamePrefs.SetBool(nameof(F8GameConfig.ForceRemoteAssetBundle), force);
            // 每轮都要命中服务器，不能让已缓存的同哈希包掩盖请求或失败。
            F8GamePrefs.SetBool(nameof(F8GameConfig.DisableUnityCacheOnWebGL), true);
            F8GamePrefs.SetInt(nameof(F8GameConfig.AssetBundleOffset), offset);
        }

        private void StartHttp(bool force = false, int offset = 0)
        {
            string platform = URLSetting.GetPlatformName();
            var names = Builds().Select(b => b.assetBundleName).Append(platform).ToArray();
            server = new LoopbackBundleServer(Output, platform, names, offset);
            ConfigureHttp(server.Address, force, offset);
        }

        [TearDown]
        public void StopHttp()
        {
            var current = server;
            server = null;
            current?.Dispose();
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator RemoteManifestAndPrefabRoundTrip()
        {
            // 默认自动启动。需要复测 npm http-server 时，仅这个用例可指定本机服务端口。
            string port = Environment.GetEnvironmentVariable("F8_TEST_HTTP_PORT");
            if (string.IsNullOrEmpty(port)) StartHttp(force: true);
            else
            {
                Assert.IsTrue(ushort.TryParse(port, out ushort number) && number > 0, "Invalid F8_TEST_HTTP_PORT");
                ConfigureHttp("http://127.0.0.1:" + number, true);
            }

            yield return bundles.LoadAssetBundleManifest();
            var request = assets.LoadHandleAsync<GameObject>(Main);
            yield return WaitUntilDone(() => request.IsCompleted);
            Assert.IsTrue(request.IsSuccess, request.Error);
            Assert.IsTrue(request.Result.GetComponent<BoxCollider>().sharedMaterial != null);
            Assert.AreEqual(2, bundles.GetAssetBundleLoaders().Count);
            foreach (var loader in bundles.GetAssetBundleLoaders().Values)
                Assert.AreEqual(AssetBundleLoader.LoaderType.REMOTE_ASYNC, loader.loadType);
            if (server != null)
            {
                Assert.AreEqual(1, server.Count(URLSetting.GetPlatformName()));
                Assert.AreEqual(1, server.Count(Main));
                Assert.AreEqual(1, server.Count(Shared));
            }
            request.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator ExplicitRemoteIncludesAllTransitiveDependencies()
        {
            StartHttp();
            var request = assets.LoadHandleAsync<GameObject>("Root", mode: Remote);
            yield return WaitUntilDone(() => request.IsCompleted);
            CheckAsset("Root", request.Result);
            var group = bundles.GetAssetBundleLoaders();
            foreach (var name in new[] { GraphBundle, BranchBundle, TextureBundle, "f8mesh", "f8shader" })
            {
                Assert.IsTrue(group.ContainsKey(server.Url(name)), "Local dependency " + name);
                Assert.AreEqual(1, server.Count(name), name);
            }
            foreach (var loader in group.Values)
                Assert.AreEqual(AssetBundleLoader.LoaderType.REMOTE_ASYNC, loader.loadType);
            request.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator RemoteAllSampleTypesShareEachNativeDownload()
        {
            StartHttp(force: true);
            var pending = Samples.Select(p => (p.Key, handle: assets.LoadHandleAsync(p.Key, p.Value.Type))).ToList();
            yield return WaitUntilDone(() => pending.All(p => p.handle.IsCompleted));
            foreach (var sample in pending) CheckAsset(sample.Key, sample.handle.Result);
            foreach (string name in Samples.Values.Select(s => s.Bundle).Distinct())
                Assert.AreEqual(1, server.Count(name), name);
            pending.Reverse();
            foreach (var sample in pending) sample.handle.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator RemoteDownloadWaitsForLastOwnerAndSurvivesLegacyUnload()
        {
            StartHttp();
            server.Hold(DataBundle);
            int completed = 0;
            var readers = new List<AssetHandle<TextAsset>>();
            for (int i = 0; i < 32; i++)
                readers.Add(assets.LoadHandleAsync<TextAsset>(i % 2 == 0 ? "Bytes" : "Json", _ => completed++, mode: Remote));
            yield return WaitUntilDone(() => server.Count(DataBundle) == 1);
            for (int i = 0; i < 31; i++) readers[i].Release(true);
            assets.Unload("Json", true);
            Assert.AreEqual(31, completed);
            Assert.IsFalse(readers[31].IsCompleted);
            Assert.AreEqual(1, bundles.GetAssetBundleLoader(server.Url(DataBundle)).TotalParentRefCount);
            server.Resume();
            yield return WaitUntilDone(() => readers[31].IsCompleted);
            CheckAsset("Json", readers[31].Result);
            Assert.AreEqual(32, completed);
            Assert.AreEqual(1, server.Count(DataBundle));
            readers[31].Release(true);
            yield return DrainLoaders();
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator RemoteUnloadWhileDownloadingCompletesAfterRead()
        {
            StartHttp();
            server.Hold(DataBundle);
            var events = new List<string>();
            var loader = assets.LoadAsync<TextAsset>("Json", value => events.Add(value ? "load" : "failed"), mode: Remote);
            yield return WaitUntilDone(() => server.Count(DataBundle) == 1);
            assets.UnloadAsync("Json", true, () => events.Add("unload"));
            Assert.IsFalse(loader.IsCompleted);
            Assert.IsEmpty(events);
            server.Resume();
            yield return DrainLoaders();
            CollectionAssert.AreEqual(new[] { "load", "unload" }, events);
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator RemoteCallbackCanNestASecondBundleAndReopenTheFirst()
        {
            StartHttp();
            AssetHandle<Sprite> nested = null;
            var first = assets.LoadHandleAsync<TextAsset>("Bytes", h =>
            {
                nested = assets.LoadHandleAsync<Sprite>("Leaf", subAssetName: "Top", mode: Remote);
                h.Release(true);
            }, mode: Remote);
            yield return WaitUntilDone(() => nested != null && nested.IsCompleted && first.IsReleased);
            Assert.AreEqual("Top", nested.Result.name);
            var reopen = assets.LoadHandleAsync<TextAsset>("Json", mode: Remote);
            yield return WaitUntilDone(() => reopen.IsCompleted);
            CheckAsset("Json", reopen.Result);
            Assert.AreEqual(2, server.Count(DataBundle));
            nested.Release(true);
            reopen.Release(true);
            yield return DrainLoaders();
        }

        private static readonly int[] RemoteOffsets = { 0, 16 };

        [UnityTest, Category("F8Remote")]
        public IEnumerator RemoteMissingBundleRollsBackAndRetries([ValueSource(nameof(RemoteOffsets))] int offset)
        {
            StartHttp(offset: offset);
            server.SetMissing(DataBundle);
            LogAssert.Expect(LogType.Error, new Regex("无法加载远程资产捆绑包 .*f8data"));
            var bad = assets.LoadHandleAsync<TextAsset>("Bytes", mode: Remote);
            yield return WaitUntilDone(() => bad.IsCompleted);
            Assert.AreEqual(AssetHandleStatus.Failed, bad.Status);
            StringAssert.Contains("404", bad.Error);
            yield return DrainLoaders();
            server.SetMissing(null);
            var retry = assets.LoadHandleAsync<TextAsset>("Bytes", mode: Remote);
            yield return WaitUntilDone(() => retry.IsCompleted);
            CheckAsset("Bytes", retry.Result);
            Assert.AreEqual(2, server.Count(DataBundle));
            retry.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator RemoteManifestFailureCanRetry([ValueSource(nameof(RemoteOffsets))] int offset)
        {
            StartHttp(force: true, offset: offset);
            string platform = URLSetting.GetPlatformName();
            server.SetMissing(platform);
            LogAssert.Expect(LogType.Error, new Regex("无法对 URI：.*错误：.*404"));
            LogAssert.Expect(LogType.Error, "AssetBundle清单加载失败：" + server.Url(platform));
            yield return bundles.LoadAssetBundleManifest();
            Assert.AreEqual(1, server.Count(platform));
            server.SetMissing(null);
            yield return bundles.LoadAssetBundleManifest();
            Assert.AreEqual(2, server.Count(platform));
            var prefab = assets.LoadHandleAsync<GameObject>(Main);
            yield return WaitUntilDone(() => prefab.IsCompleted);
            Assert.IsTrue(prefab.IsSuccess, prefab.Error);
            Assert.IsTrue(prefab.Result.GetComponent<BoxCollider>().sharedMaterial != null);
            Assert.AreEqual(1, server.Count(Shared));
            prefab.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator InterruptedRemoteDownloadDoesNotDecodePartialBytes()
        {
            StartHttp(offset: 16);
            server.SetTruncated(DataBundle);
            LogAssert.Expect(LogType.Error, new Regex("无法加载远程资产捆绑包 .*f8data"));
            int notifications = 0;
            var incomplete = assets.LoadHandleAsync<TextAsset>("Json", _ => notifications++, mode: Remote);
            yield return WaitUntilDone(() => incomplete.IsCompleted);
            Assert.AreEqual(AssetHandleStatus.Failed, incomplete.Status);
            Assert.IsNull(incomplete.Result);
            Assert.AreEqual(1, notifications);
            yield return DrainLoaders();
            server.SetTruncated(null);
            var next = assets.LoadHandleAsync<TextAsset>("Json", mode: Remote);
            yield return WaitUntilDone(() => next.IsCompleted);
            CheckAsset("Json", next.Result);
            Assert.AreEqual(2, server.Count(DataBundle));
            next.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator RemoteShutdownWhileWaitingReleasesTheDownloadAndWaiters()
        {
            StartHttp();
            server.Hold(DataBundle);
            int callbacks = 0, waiters = 0;
            var loader = (AssetBundleLoader)assets.LoadAsync<TextAsset>("Bytes", item =>
            {
                if (item == null) callbacks++;
            }, mode: Remote);
            loader.SetOnCompleted(() => waiters++);
            yield return WaitUntilDone(() => server.Count(DataBundle) == 1);
            Assert.IsFalse(loader.IsCompleted);
            bundles.OnTermination();
            bundles = null;
            yield return WaitUntilDone(() => loader.AssetBundlePath == "");
            Assert.IsFalse(loader.IsLoadInProgress);
            Assert.IsTrue(loader.IsCompleted);
            Assert.AreEqual(1, callbacks);
            Assert.AreEqual(1, waiters);
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator RemoteSubAssetsAndBatchReacquireAfterEarlyRelease()
        {
            StartHttp();
            server.Hold(TextureBundle);
            var all = assets.LoadAllHandleAsync<Texture2D>("Leaf", mode: Remote);
            var first = assets.LoadSubHandleAsync<Sprite>("Leaf", mode: Remote);
            yield return WaitUntilDone(() => server.Count(TextureBundle) == 1);
            all.Release(true);
            first.Release(true);
            var next = assets.LoadSubHandleAsync<Sprite>("Second", mode: Remote);
            var top = assets.LoadHandleAsync<Sprite>("Leaf", subAssetName: "Top", mode: Remote);
            server.Resume();
            yield return WaitUntilDone(() => next.IsCompleted && top.IsCompleted);
            Assert.IsTrue(first.IsReleased && all.IsReleased);
            Assert.AreEqual("Second", next.Result["Top"].texture.name);
            Assert.AreEqual("Leaf", top.Result.texture.name);
            Assert.AreEqual(1, server.Count(TextureBundle));
            Assert.AreEqual(1f, bundles.GetLoadProgress(server.Url(TextureBundle)));
            next.Release(true);
            top.Release(true);
            yield return DrainLoaders();
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator RemoteMissingDependencyNotifiesLegacyWaiterAndBatchOnce()
        {
            StartHttp();
            server.SetMissing(Shared);
            LogAssert.Expect(LogType.Error, new Regex("无法加载远程资产捆绑包 .*f8shared"));
            int completed = 0, waiters = 0;
            var legacy = assets.LoadAsync<GameObject>(Main, value =>
            {
                if (value == null) completed++;
            }, mode: Remote);
            legacy.SetOnCompleted(() => waiters++);
            var batch = assets.LoadAllHandleAsync<GameObject>(Main, mode: Remote);
            yield return WaitUntilDone(() => batch.IsCompleted && legacy.IsCompleted);
            Assert.AreEqual(1, completed);
            Assert.AreEqual(1, waiters);
            Assert.IsFalse(legacy.LoaderSuccess);
            Assert.AreEqual(AssetHandleStatus.Failed, batch.Status);
            Assert.IsNull(assets.GetAssetObject<GameObject>(Main, mode: Remote));
            Assert.AreEqual(1, server.Count(Main));
            Assert.AreEqual(1, server.Count(Shared));
            assets.Unload(Main, true);
            yield return DrainLoaders();
        }

        [UnityTest, Category("F8Remote")]
        public IEnumerator RemoteMissingDependencyPreventsPartialPrefabAndCanRetry()
        {
            StartHttp(force: true);
            server.SetMissing(Shared);
            LogAssert.Expect(LogType.Error, new Regex("无法加载远程资产捆绑包 .*f8shared"));
            var bad = assets.LoadHandleAsync<GameObject>(Main);
            yield return WaitUntilDone(() => bad.IsCompleted);
            Assert.AreEqual(AssetHandleStatus.Failed, bad.Status);
            Assert.IsNull(bad.Result);
            StringAssert.Contains(Shared, bad.Error);
            StringAssert.Contains("404", bad.Error);
            yield return DrainLoaders();
            server.SetMissing(null);
            var retry = assets.LoadHandleAsync<GameObject>(Main);
            yield return WaitUntilDone(() => retry.IsCompleted);
            Assert.IsTrue(retry.Result.GetComponent<BoxCollider>().sharedMaterial != null);
            Assert.AreEqual(2, server.Count(Shared));
            retry.Release(true);
            yield return DrainLoaders();
        }
    }
}
#endif
