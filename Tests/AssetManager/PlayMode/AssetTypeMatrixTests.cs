#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using F8Framework.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;
using UnityEngine.U2D;
using UnityEngine.Video;
using Object = UnityEngine.Object;
using Access = F8Framework.Core.AssetManager.AssetAccessMode;
using AssetService = F8Framework.Core.AssetManager;
#if UNITY_6000_0_OR_NEWER
using PhysicsSurface = UnityEngine.PhysicsMaterial;
#else
using PhysicsSurface = UnityEngine.PhysicMaterial;
#endif

namespace F8Framework.AssetManager.PlayModeTests
{
    public partial class AssetBundleLoaderPlayModeTests : IPostBuildCleanup
    {
        private const string ResourcesSession = "F8.AssetTests.ResourcesFolder";
        private const string TextureBundle = "f8textures";
        private const string BranchBundle = "f8branch";
        private const string GraphBundle = "f8graph";
        private const string MediaBundle = "f8media";
        private const string DataBundle = "f8data";

        // 测试发现可能在工作线程上进行。此表只存数据，路径在主线程解析。
        private sealed class Sample
        {
            public readonly string File, Bundle, ExpectedName;
            public readonly Type Type;
            public string Path => File.Length == 32 ? AssetDatabase.GUIDToAssetPath(File) : Fixtures + File;

            public Sample(string file, string bundle, Type type, string expectedName = null)
            {
                File = file;
                Bundle = bundle;
                Type = type;
                ExpectedName = expectedName;
            }
        }

        private static readonly Dictionary<string, Sample> Samples = new Dictionary<string, Sample>
        {
            ["Root"] = new Sample("Matrix/Root.prefab", GraphBundle, typeof(GameObject)),
            ["Node"] = new Sample("Matrix/Node.prefab", "f8node", typeof(GameObject)),
            ["Branch"] = new Sample("Matrix/Branch.mat", BranchBundle, typeof(Material)),
            ["Triangle"] = new Sample("Matrix/Triangle.asset", "f8mesh", typeof(Mesh)),
            ["Leaf"] = new Sample("Matrix/Leaf.png", TextureBundle, typeof(Texture2D)),
            ["Second"] = new Sample("Matrix/Second.png", TextureBundle, typeof(Texture2D)),
            ["Volume"] = new Sample("Matrix/Volume.asset", TextureBundle, typeof(Texture3D)),
            ["Array"] = new Sample("Matrix/Array.asset", TextureBundle, typeof(Texture2DArray)),
            ["CubeMap"] = new Sample("Matrix/CubeMap.asset", TextureBundle, typeof(Cubemap)),
            ["Target"] = new Sample("Matrix/Target.renderTexture", TextureBundle, typeof(RenderTexture)),
            ["Surface"] = new Sample("Shared.physicMaterial", Shared, typeof(PhysicsSurface)),
            ["Bytes"] = new Sample("Matrix/Sample.bytes", DataBundle, typeof(TextAsset)),
            ["Json"] = new Sample("Matrix/SampleConfig.json", DataBundle, typeof(TextAsset)),
            ["Settings"] = new Sample("Matrix/Preset.asset", DataBundle, typeof(PoolsPreset)),
            ["Config"] = new Sample("Matrix/Config.asset", DataBundle, typeof(F8GameConfig)),
            ["Input"] = new Sample("Matrix/Controls.inputactions", DataBundle, typeof(ScriptableObject), "InputActionAsset"),
            ["TextMesh"] = new Sample("Matrix/TypeFace.asset", "f8typeface", typeof(ScriptableObject), "TMP_FontAsset"),
            ["Clip"] = new Sample("Matrix/Silence.wav", MediaBundle, typeof(AudioClip)),
            ["Video"] = new Sample("Matrix/Blank.mp4", MediaBundle, typeof(VideoClip)),
            ["Mixer"] = new Sample("69fea273b4ba29b4a9f321f65d195741", MediaBundle, typeof(AudioMixer)),
            ["Shader"] = new Sample("142160cb4f834e1429e3a4cb585b0251", "f8shader", typeof(Shader)),
            ["Compute"] = new Sample("Matrix/Probe.compute", DataBundle, typeof(ComputeShader)),
            ["Controller"] = new Sample("b198359015f6f0044b0bb8e73f46bbb8", "f8animator", typeof(RuntimeAnimatorController)),
            ["Animation"] = new Sample("0a4f0cb42aa8cdf46bb255c43bb25ed3", "f8motion", typeof(AnimationClip)),
            ["Font"] = new Sample("c099191c7802cc840989a711cbee8507", "f8font", typeof(Font)),
            ["Atlas"] = new Sample("1db339d3fad07d14e9d5ae63ee36684b", "f8atlas", typeof(SpriteAtlas)),
#if F8_ASSET_TEST_TIMELINE
            ["Sequence"] = new Sample("Matrix/Sequence.playable", "f8sequence", typeof(UnityEngine.Playables.PlayableAsset), "TimelineAsset"),
#endif
        };

        private static IEnumerable<string> SampleNames => Samples.Keys;

        private static AssetBundleBuild[] Builds()
        {
            var result = Samples.Values.GroupBy(s => s.Bundle).Select(group => new AssetBundleBuild
            {
                assetBundleName = group.Key,
                assetNames = group.Select(s => s.Path).ToArray()
            }).ToList();
            result.Add(new AssetBundleBuild { assetBundleName = Main, assetNames = new[] { Fixtures + "Probe.prefab", Fixtures + "Note.txt" } });
            result.Add(new AssetBundleBuild { assetBundleName = Scenes, assetNames = new[] { Fixtures + ProbeScene + ".unity" } });
            return result.ToArray();
        }

        private static string ResourcePrefix => SessionState.GetString(ResourcesSession, "");

        private static void PrepareResources()
        {
            // 避免测试资源进入正式构建。使用本轮独立目录，清理时同时核对路径和 GUID。
            string name = "F8AssetTest_" + Guid.NewGuid().ToString("N");
            string guid = AssetDatabase.CreateFolder("Assets", name);
            if (string.IsNullOrEmpty(guid)) throw new IOException("Cannot create test resources.");
            SessionState.SetString(ResourcesSession, name);
            SessionState.SetString(ResourcesSession + ".guid", guid);
            try
            {
                AssetDatabase.CreateFolder("Assets/" + name, "Resources");
                string parent = "Assets/" + name + "/Resources";
                AssetDatabase.CreateFolder(parent, name);
                foreach (var pair in Samples)
                {
                    string source = pair.Value.Path;
                    string dest = parent + "/" + name + "/" + pair.Key + Path.GetExtension(source);
                    if (!AssetDatabase.CopyAsset(source, dest)) throw new IOException(source);
                }
            }
            catch
            {
                CleanupResources();
                throw;
            }
        }

        public void Cleanup()
        {
#if UNITY_6000_0_OR_NEWER
            // Unity 6 的搜索工作进程可能仍在读复制的素材。先退出 PlayMode，等索引和导入队列空闲后再删除。
            SessionState.SetBool(ResourcesSession + ".cleanup", true);
            ScheduleCleanup();
#else
            CleanupResources();
#endif
        }

#if UNITY_6000_0_OR_NEWER
        private static uint lastProcessed;
        private static double idleSince;

        [InitializeOnLoadMethod]
        private static void ScheduleCleanup()
        {
            if (!SessionState.GetBool(ResourcesSession + ".cleanup", false)) return;
            idleSince = EditorApplication.timeSinceStartup;
            EditorApplication.update -= CleanupWhenIdle;
            EditorApplication.update += CleanupWhenIdle;
        }

        private static void CleanupWhenIdle()
        {
            double now = EditorApplication.timeSinceStartup;
            uint processed = AssetDatabase.GlobalArtifactProcessedVersion;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                EditorApplication.isUpdating || processed != lastProcessed)
            {
                lastProcessed = processed;
                idleSince = now;
                return;
            }
            if (now - idleSince < 2.0) return;
#if UNITY_6000_7_OR_NEWER
            if (!UnityEditor.Search.SearchService.IsIndexReady("assets")) return;
#endif
            CleanupResources();
        }
#endif

        private static void CleanupResources()
        {
#if UNITY_6000_0_OR_NEWER
            EditorApplication.update -= CleanupWhenIdle;
            SessionState.EraseBool(ResourcesSession + ".cleanup");
#endif
            var name = ResourcePrefix;
            var guid = SessionState.GetString(ResourcesSession + ".guid", "");
            if (!name.StartsWith("F8AssetTest_", StringComparison.Ordinal) || guid.Length != 32) return;
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (path != "Assets/" + name) return;
            if (!AssetDatabase.DeleteAsset(path)) throw new IOException("Could not remove " + path);
            SessionState.EraseString(ResourcesSession);
            SessionState.EraseString(ResourcesSession + ".guid");
        }

        private static void RegisterSamples()
        {
            foreach (var pair in Samples)
            {
                AssetBundleMap.Mappings[pair.Key] = new AssetBundleMap.AssetMapping
                {
                    AbName = pair.Value.Bundle, AssetPath = new[] { pair.Value.Path.ToLowerInvariant() }
                };
                ResourceMap.Mappings["Res" + pair.Key] = new[] { ResourcePrefix + "/" + pair.Key };
            }
        }

        private static void CheckAsset(string key, Object asset)
        {
            var sample = Samples[key];
            Assert.IsTrue(asset != null, key + " is missing or destroyed.");
            Assert.IsInstanceOf(sample.Type, asset, key);
            if (sample.ExpectedName != null) Assert.AreEqual(sample.ExpectedName, asset.GetType().Name, key);
            switch (key)
            {
                case "Root":
                case "Node":
                    var node = (GameObject)asset;
                    Assert.AreEqual(3, node.GetComponentInChildren<MeshFilter>().sharedMesh.vertexCount);
                    var material = node.GetComponentInChildren<MeshRenderer>().sharedMaterial;
                    Assert.AreEqual(4, material.mainTexture.width);
                    Assert.AreEqual("UI Particle/UI Particle Addtive", material.shader.name);
                    break;
                case "Clip": Assert.Greater(((AudioClip)asset).samples, 0); break;
                case "Video": Assert.Greater(((VideoClip)asset).frameCount, 0); break;
                case "Bytes": Assert.AreEqual(0, ((TextAsset)asset).bytes[2]); break;
                case "Json": StringAssert.Contains("true", ((TextAsset)asset).text); break;
                case "Branch": Assert.AreEqual(4, ((Material)asset).mainTexture.width); break;
                case "Triangle": Assert.AreEqual(3, ((Mesh)asset).vertexCount); break;
                case "Animation": Assert.Greater(((AnimationClip)asset).length, 0f); break;
                case "Controller": Assert.IsNotEmpty(((RuntimeAnimatorController)asset).animationClips); break;
            }
        }

        [Test]
        public void PathCacheFollowsSourceAndMappingChanges()
        {
            var initial = assets.GetAssetInfo("Root");
            Assert.AreEqual(Output + "/" + GraphBundle, initial.AssetBundlePath);
            Assert.AreSame(initial.AssetBundlePath, assets.GetAssetInfo("Root").AssetBundlePath);
            OverrideField(typeof(AssetBundleHelper), "_streamingAssetsPath", Output + "/other/");
            Assert.AreEqual(Output + "/other/" + GraphBundle, assets.GetAssetInfo("Root").AssetBundlePath);
            AssetBundleMap.Mappings["Root"].AbName = "updated";
            Assert.AreEqual(Output + "/other/updated", assets.GetAssetInfo("Root").AssetBundlePath);
        }

        [UnityTest]
        public IEnumerator WholeCatalogLoadsTogetherAndReleasesInReverseOrder()
        {
            var callbacks = new HashSet<string>();
            var failures = new List<string>();
            var names = new List<string>();
            foreach (var pair in Samples)
            {
                foreach (var name in new[] { pair.Key, "Res" + pair.Key })
                {
                    names.Add(name);
                    assets.LoadAsync(name, pair.Value.Type, value =>
                    {
                        if (!callbacks.Add(name) || value == null || !pair.Value.Type.IsInstanceOfType(value))
                            failures.Add(name);
                    });
                }
            }
            int releases = 0;
            for (int i = names.Count - 1; i >= 0; i--)
                assets.UnloadAsync(names[i], true, () => releases++);
            yield return DrainLoaders();
            Assert.IsEmpty(failures, string.Join(", ", failures));
            CollectionAssert.AreEquivalent(names, callbacks);
            Assert.AreEqual(names.Count, releases);
        }

        [UnityTest]
        public IEnumerator AssetTypeRoundTrip([ValueSource(nameof(SampleNames))] string key)
        {
            var sample = Samples[key];
            foreach (bool resource in new[] { false, true })
            {
                string name = resource ? "Res" + key : key;
                // 冷同步、完全释放、冷异步、缓存命中和独立释放。
                CheckAsset(key, assets.Load(name, sample.Type));
                assets.Unload(name, true);
                Assert.IsEmpty(bundles.GetAssetBundleLoaders());
                Assert.IsEmpty(resources.GetResourceLoaders());
                int callbacks = 0;
                Object value = null;
                var handle = assets.LoadAsync(name, sample.Type, obj => { value = obj; callbacks++; });
                yield return WaitUntilDone(() => callbacks > 0);
                Assert.IsTrue(handle.IsCompleted);
                CheckAsset(key, value);
                Assert.AreSame(value, assets.GetAssetObject(name, sample.Type));
                Assert.AreSame(value, assets.Load(name, sample.Type));
                assets.Unload(name, true);
                CheckAsset(key, value);
                int released = 0;
                assets.UnloadAsync(name, true, () => released++);
                yield return WaitUntilDone(() => released == 1);
                Assert.AreEqual(1, callbacks);
                Assert.IsEmpty(bundles.GetAssetBundleLoaders());
                Assert.IsEmpty(resources.GetResourceLoaders());
            }

            // 编辑器直读独立验证，不把资源索引或编辑器缓存带到下一个用例。
            assets.IsEditorMode = true;
            var path = sample.Path;
            var mapping = AssetBundleMap.Mappings[key];
            mapping.AssetPath = new[] { path };
            var cache = AssetDatabaseManager.Instance.GetEditorLoaders();
            cache.TryGetValue(path, out var previous);
            cache.Remove(path);
            try
            {
                Object value = null;
                var handle = assets.LoadAsync(key, sample.Type, obj => value = obj, mode: Access.ASSET_BUNDLE);
                Assert.IsTrue(handle.IsCompleted);
                CheckAsset(key, value);
                Assert.AreSame(value, assets.GetAssetObject(key, sample.Type, mode: Access.ASSET_BUNDLE));
                CheckAsset(key, assets.Load(key, sample.Type, mode: Access.ASSET_BUNDLE));
            }
            finally
            {
                cache.Remove(path);
                if (previous != null) cache[path] = previous;
                assets.IsEditorMode = false;
            }
        }
    }
}
#endif
