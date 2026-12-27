#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using Unity.Profiling;
using AssetService = F8Framework.Core.AssetManager;

namespace F8Framework.AssetManager.PlayModeTests
{
    // 对已加载的主包和真实依赖计时。额外加载器只用于模拟缓存规模，不触发磁盘读取。
    internal static class AssetHotPathBenchmarks
    {
        [Serializable]
        private sealed class Report
        {
            public string unity = Application.unityVersion;
            public int samples = 7;
            public List<Row> rows = new List<Row>();
        }

        [Serializable]
        private sealed class Row
        {
            public string operation;
            public int unrelatedLoaders;
            public int iterations;
            public double medianMicroseconds;
            public double allocationEventsPerCall;
        }

        public static void Run(AssetService assets, AssetBundleManager bundles, string mainPath)
        {
            var report = new Report();
            var root = bundles.GetAssetBundleLoader(mainPath);
            int references = root.TotalParentRefCount;
            var cached = assets.Load<TextAsset>("GameVersion");
            Assert.IsTrue(cached != null);
            Measure(report, "Resources.LoadAsync + Unload (cached)", 0, 2000, () =>
            {
                assets.LoadAsync<TextAsset>("GameVersion");
                assets.Unload("GameVersion");
            });
            Assert.AreEqual(1, ResourcesManager.Instance.GetResourceLoader("GameVersion").RefCount);
            assets.Unload("GameVersion", true);

            var registry = bundles.GetAssetBundleLoaders();
            const int extra = 1024;
            try
            {
                foreach (int count in new[] { 0, extra })
                {
                    for (int i = 0; i < count; i++)
                        registry.Add("__f8_idle_" + i, new AssetBundleLoader());
                    Measure(report, "Bundle.Retain + Unload", count, 512, () =>
                    {
                        bundles.Retain(mainPath);
                        bundles.Unload(mainPath, true);
                    });
                    Measure(report, "Bundle.GetLoadProgress", count, 512, () => bundles.GetLoadProgress(mainPath));
                    Measure(report, "Bundle.OnUpdate", count, 512, bundles.OnUpdate);
                    Assert.AreEqual(references, root.TotalParentRefCount);
                    Assert.IsTrue(root.AssetBundleContent != null);
                    Assert.AreEqual(1f, bundles.GetLoadProgress(mainPath));
                }
            }
            finally
            {
                for (int i = 0; i < extra; i++) registry.Remove("__f8_idle_" + i);
            }

            // 多个源文件放在同一真实包内，模拟界面反复打开图集和批量预加载。
            var sprites = assets.LoadSub("Leaf");
            Assert.IsInstanceOf<Sprite>(sprites["Top"]);
            Measure(report, "Bundle.LoadSub + Unload (cached)", 0, 256, () =>
            {
                assets.LoadSub("Leaf");
                assets.Unload("Leaf", true);
            });
            var collection = assets.LoadAll("Leaf");
            Assert.IsNotNull(collection);
            Measure(report, "Bundle.LoadAll + Unload (cached)", 0, 128, () =>
            {
                assets.LoadAll("Leaf");
                assets.Unload("Leaf", true);
            });
            Assert.AreEqual(2, bundles.GetAssetBundleLoader(assets.GetAssetInfo("Leaf").AssetBundlePath).TotalParentRefCount);
            assets.Unload("Leaf", true);
            assets.Unload("Leaf", true);

            var version = assets.Load<TextAsset>("GameVersion");
            Measure(report, "Handle.Load + Dispose (Resources cached)", 0, 2000, () =>
            {
                assets.LoadHandle<TextAsset>("GameVersion").Dispose();
            });
            Measure(report, "Handle.LoadAsync + Dispose (Resources cached)", 0, 2000, () =>
            {
                assets.LoadHandleAsync<TextAsset>("GameVersion").Dispose();
            });
            Measure(report, "Handle.LoadAsync + Dispose (Bundle cached)", 0, 512, () =>
            {
                assets.LoadHandleAsync<GameObject>("f8probe").Dispose();
            });
            Assert.AreEqual(references, root.TotalParentRefCount);
            Assert.AreSame(version, assets.GetAssetObject<TextAsset>("GameVersion"));
            Assert.AreEqual(1, ResourcesManager.Instance.GetResourceLoader("GameVersion").RefCount);
            assets.Unload("GameVersion", true);

            Directory.CreateDirectory("Library/F8Tests/Reports");
            File.WriteAllText("Library/F8Tests/Reports/AssetHotPaths.json", JsonUtility.ToJson(report, true));
        }

        // CPU 计时与分配计数分开。若当前编辑器无法采到校准分配，记录 -1，避免误报零分配。
        private static double CountAllocations(Action action, int iterations)
        {
            long Count(Action measure, int count)
            {
                using (var recorder = new ProfilerRecorder(ProfilerCategory.Memory, "GC.Alloc", 1,
                           ProfilerRecorderOptions.WrapAroundWhenCapacityReached |
                           ProfilerRecorderOptions.SumAllSamplesInFrame |
                           ProfilerRecorderOptions.CollectOnlyOnCurrentThread))
                {
                    if (!recorder.Valid) return -1;
                    recorder.Start();
                    for (int i = 0; i < count; i++) measure();
                    recorder.Stop();
                    return recorder.Count == 1 ? recorder.GetSample(0).Count : 0;
                }
            }
            return Count(() => GC.KeepAlive(new byte[64]), 4) == 4 ? (double)Count(action, iterations) / iterations : -1;
        }

        private static void Measure(Report report, string name, int extra, int iterations, Action action)
        {
            var times = new double[report.samples];

            for (int i = 0; i < 64; i++) action();
            for (int n = 0; n < times.Length; n++)
            {
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < iterations; i++) action();
                long elapsed = Stopwatch.GetTimestamp() - start;
                times[n] = elapsed * 1000000.0 / Stopwatch.Frequency / iterations;
            }
            Array.Sort(times);

            report.rows.Add(new Row
            {
                operation = name, unrelatedLoaders = extra, iterations = iterations,
                medianMicroseconds = times[times.Length / 2],
                allocationEventsPerCall = CountAllocations(action, iterations)
            });
        }
    }
}
#endif
