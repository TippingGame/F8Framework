using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace F8Framework.Core
{
    /// <summary>
    /// 提供资产捆绑包管理工具，包括加载、扩展和卸载。
    /// </summary>
    [UpdateRefresh]
    public class AssetBundleManager : ModuleSingleton<AssetBundleManager>, IModule
    {
        private AssetBundleManifest manifest;
        private Dictionary<string, AssetBundleLoader> assetBundleLoaders = new Dictionary<string, AssetBundleLoader>();
        private readonly List<AssetBundleLoader> assetBundleLoadersList = new List<AssetBundleLoader>();

        public Dictionary<string, AssetBundleLoader> GetAssetBundleLoaders()
        {
            return assetBundleLoaders;
        }

        public int Retain(string assetBundlePath)
        {
            var related = GetRelatedLoaders(assetBundlePath);
            if (related.Count == 0 && assetBundlePath != null &&
                assetBundleLoaders.TryGetValue(assetBundlePath, out var main))
            {
                // 最后一次 Release 已移除父引用。待卸载时仍可从主包恢复整组依赖。
                related.Add(main);
                foreach (var path in main.dependentNames.Keys)
                {
                    if (path != assetBundlePath && assetBundleLoaders.TryGetValue(path, out var dependency))
                        related.Add(dependency);
                }
            }

            foreach (var loader in related)
                if (loader.IsUnloading) return 0;
            foreach (var loader in related) loader.AddParentBundle(assetBundlePath);
            foreach (var loader in related) loader.CancelPendingUnload();
            return related.Count;
        }

        /// <summary>
        /// 通过资产捆绑路径同步加载。
        /// 如果重复加载资产，则将直接从资源池中提供。
        /// </summary>
        /// <param name="assetName">资产名称。</param>
        /// <param name="assetType">资产类型。</param>
        /// <param name="info">资产信息。</param>
        /// <param name="subAssetName">子资产名称。</param>
        /// <param name="isLoadAll">是否加载全部资产</param>
        /// <param name="isSubAsset"></param>
        /// <returns>要完成扩展的对象列表。</returns>
        public AssetBundle Load(string assetName, System.Type assetType, ref AssetManager.AssetInfo info, string subAssetName = null, bool isLoadAll = false, bool isSubAsset = false)
        {
            AssetBundle result;

            List<string> assetBundlePaths = new List<string>(GetDependenciedAssetBundles(info.AbName));
            
            for (int i = 0; i < assetBundlePaths.Count; i++)
            {
                assetBundlePaths[i] = GetAssetBundlePathByAbName(assetBundlePaths[i]);
            }

            assetBundlePaths.Add(info.AssetBundlePath);

            int loadedCount = 0;
            foreach (string assetBundlePath in assetBundlePaths)
            {
                AssetBundleLoader loader;
                if (assetBundleLoaders.TryGetValue(assetBundlePath, out var bundleLoader))
                {
                    loader = bundleLoader;
                    loader.AddParentBundle(info.AssetBundlePath);
                }
                else
                {
                    loader = new AssetBundleLoader();
                    loader.Init(assetBundlePath);
                    loader.AddParentBundle(info.AssetBundlePath);

                    assetBundleLoaders.Add(assetBundlePath, loader);
                }
                //同步清理异步
                if (loader.AssetBundleLoadRequest?.assetBundle)
                {
                    loader.AssetBundleLoadRequest?.assetBundle.Unload(false);
                }
                
                loader.Load();
                
                ++loadedCount;
                if (loadedCount == assetBundlePaths.Count)
                {
                    loader.Expand(info.AssetPath[0], assetType, subAssetName, isLoadAll, isSubAsset);
                }
            }

            result = GetAssetBundle(info.AssetBundlePath);
            return result;
        }

        /// <summary>
        /// 通过资产捆绑路径异步加载。
        /// 如果重复加载资产，则将直接从资源池中提供。
        /// </summary>
        /// <param name="assetName">资产名称。</param>
        /// <param name="assetType">资产类型。</param>
        /// <param name="info">资产信息。</param>
        /// <param name="subAssetName">子资产名称。</param>
        /// <param name="loadCallback">异步加载完成的回调。</param>
        /// <param name="isLoadAll">是否加载全部资产</param>
        /// <param name="isSubAsset"></param>
        public AssetBundleLoader LoadAsync(
            string assetName,
            System.Type assetType,
            AssetManager.AssetInfo info,
            string subAssetName = null,
            AssetBundleLoader.OnLoadFinished loadCallback = null,
            bool isLoadAll = false,
            bool isSubAsset = false)
        {
            List<string> assetBundlePaths = new List<string>(GetDependenciedAssetBundles(info.AbName));

            for (int i = 0; i < assetBundlePaths.Count; i++)
            {
                assetBundlePaths[i] = GetAssetBundlePathByAbName(assetBundlePaths[i]);
            }
            assetBundlePaths.Add(info.AssetBundlePath);
            // 提前释放最后一个外部引用时，主包和所有依赖仍需保留至资源读取结束。
            var group = new List<AssetBundleLoader>(assetBundlePaths.Count);
            for (int i = assetBundlePaths.Count - 1; i >= 0; i--)
            {
                string path = assetBundlePaths[i];
                if (!assetBundleLoaders.TryGetValue(path, out var loader))
                {
                    loader = new AssetBundleLoader();
                    loader.Init(path);
                    assetBundleLoaders.Add(path, loader);
                }
                loader.AddParentBundle(info.AssetBundlePath);
                loader.BeginGroupLoad();
                group.Add(loader);
                group[0].AddDependentNames(path);
            }

            var main = group[0];
            int remaining = group.Count;
            foreach (var loader in group)
            {
                loader.LoadAsync(_ =>
                {
                    main.AddDependentNames(loader.AssetBundlePath, true);
                    if (--remaining != 0) return;
                    main.ExpandAsync(info.AssetPath[0], assetType, subAssetName, () =>
                    {
                        try
                        {
                            loadCallback?.Invoke(main.AssetBundleContent);
                        }
                        finally
                        {
                            foreach (var member in group) member.EndGroupLoad();
                        }
                    }, isLoadAll, isSubAsset);
                });
            }
            return main;
        }

        /// <summary>
        /// 通过资源包路径同步卸载。
        /// </summary>
        /// <param name="assetBundlePath">资源包的路径。</param>
        /// <param name="unloadAllLoadedObjects">
        /// 完全卸载。
        /// </param>
        public void Unload(
            string assetBundlePath,
            bool unloadAllLoadedObjects = false
        ){
            List<AssetBundleLoader> bundleLoaders = GetRelatedLoaders(assetBundlePath);
            foreach (AssetBundleLoader loader in bundleLoaders)
            {
                loader.RemoveParentBundle(assetBundlePath);
                if (!loader.IsParentBundle(assetBundlePath)) loader.RemoveDependentNames(assetBundlePath);

                if (loader.TotalParentRefCount > 0)
                    continue;

                if (unloadAllLoadedObjects && (loader.IsLoadInProgress || loader.IsUnloading))
                {
                    loader.UnloadAsync(true, () =>
                    {
                        if (loader.TotalParentRefCount <= 0 && !loader.IsLoadInProgress)
                        {
                            RemoveLoader(loader);
                        }
                    });
                }
                else
                {
                    loader.Unload(unloadAllLoadedObjects);
                    if (unloadAllLoadedObjects)
                    {
                        RemoveLoader(loader);
                    }
                }
            }
        }

        /// <summary>
        /// 通过现有的资源包加载器同步卸载。
        /// </summary>
        /// <param name="loader">用于卸载的资源包加载器。</param>
        /// <param name="unloadAllLoadedObjects">
        /// 完全卸载。
        /// </param>
        public void Unload(
            AssetBundleLoader loader,
            bool unloadAllLoadedObjects = false
        ){
            if (loader == null)
                return;

            if (assetBundleLoaders.ContainsValue(loader))
            {
                List<string> keys = new List<string>();
                foreach (var kv in assetBundleLoaders)
                {
                    if (kv.Value == loader)
                    {
                        keys.Add(kv.Key);
                    }
                }

                foreach (string key in keys)
                {
                    Unload(key, unloadAllLoadedObjects);
                }
            }
            else
            {
                loader.Clear(unloadAllLoadedObjects);
            }
        }

        /// <summary>
        /// 通过已加载的资源包同步卸载。
        /// </summary>
        /// <param name="ab">已加载的资源包。</param>
        /// <param name="unloadAllLoadedObjects">
        /// 完全卸载。
        /// </param>
        public void Unload(
            AssetBundle ab,
            bool unloadAllLoadedObjects = false
        ){
            if (ab == null)
                return;

            List<string> keys = new List<string>();
            foreach (var kv in assetBundleLoaders)
            {
                if (kv.Value.AssetBundleContent == ab)
                {
                    keys.Add(kv.Key);
                }
            }

            foreach (string key in keys)
            {
                Unload(key, unloadAllLoadedObjects);
            }

            if (keys.Count == 0 && ab != null)
            {
                ab.Unload(unloadAllLoadedObjects);
            }
        }

        /// <summary>
        /// 通过资源包路径异步卸载。
        /// </summary>
        /// <param name="assetBundlePath">资源包的路径。</param>
        /// <param name="unloadAllLoadedObjects">
        /// 完全卸载。
        /// </param>
        /// <param name="callback">异步卸载完成时的回调函数。</param>
        public void UnloadAsync(
            string assetBundlePath,
            bool unloadAllLoadedObjects = false,
            AssetBundleLoader.OnUnloadFinished callback = null
        ){
            List<AssetBundleLoader> bundleLoaders = GetRelatedLoaders(assetBundlePath);
            if (bundleLoaders.Count == 0)
            {
                // 已经释放的同一路径再次请求卸载时，等待正在进行的操作。
                if (!string.IsNullOrEmpty(assetBundlePath) && assetBundleLoaders.TryGetValue(assetBundlePath, out var pending)
                    && pending.IsUnloadCalled && pending.TotalParentRefCount == 0)
                    pending.UnloadAsync(unloadAllLoadedObjects, callback);
                else callback?.Invoke();
                return;
            }

            foreach (var loader in bundleLoaders)
            {
                loader.RemoveParentBundle(assetBundlePath);
                if (!loader.IsParentBundle(assetBundlePath)) loader.RemoveDependentNames(assetBundlePath);
            }
            UnloadTargets(bundleLoaders, unloadAllLoadedObjects, callback);
        }

        /// <summary>
        /// 通过现有的资源包加载器异步卸载。
        /// </summary>
        /// <param name="loader">用于卸载的资源包加载器。</param>
        /// <param name="unloadAllLoadedObjects">
        /// 完全卸载。
        /// </param>
        /// <param name="callback">异步卸载完成时的回调函数。</param>
        public void UnloadAsync(
            AssetBundleLoader loader,
            bool unloadAllLoadedObjects = false,
            AssetBundleLoader.OnUnloadFinished callback = null
        ){
            if (loader == null)
            {
                callback?.Invoke();
                return;
            }

            if (assetBundleLoaders.ContainsValue(loader))
            {
                List<string> keys = new List<string>();
                foreach (var kv in assetBundleLoaders)
                {
                    if (kv.Value == loader)
                    {
                        keys.Add(kv.Key);
                    }
                }

                foreach (string key in keys)
                {
                    UnloadAsync(key, unloadAllLoadedObjects, callback);
                }
            }
            else
            {
                loader.UnloadAsync(unloadAllLoadedObjects, callback);
            }
        }

        /// <summary>
        /// 通过已加载的资源包异步卸载。
        /// </summary>
        /// <param name="ab">已加载的资源包。</param>
        /// <param name="unloadAllLoadedObjects">
        /// 完全卸载。
        /// </param>
        /// <param name="callback">异步卸载完成时的回调函数。</param>
        public void UnloadAsync(
            AssetBundle ab,
            bool unloadAllLoadedObjects = false,
            AssetBundleLoader.OnUnloadFinished callback = null
        ){
            if (ab == null)
            {
                callback?.Invoke();
                return;
            }

            List<string> keys = new List<string>();
            foreach (var kv in assetBundleLoaders)
            {
                if (kv.Value.AssetBundleContent == ab)
                {
                    keys.Add(kv.Key);
                }
            }

            foreach (string key in keys)
            {
                UnloadAsync(key, unloadAllLoadedObjects, callback);
            }

            if (keys.Count <= 0 && ab != null)
            {
                AsyncOperation op = ab.UnloadAsync(unloadAllLoadedObjects);
                if (op != null && callback != null)
                    op.completed +=
                        (op) => callback();
            }
        }

        /// <summary>
        /// 同步卸载当前所有零引用资源包。
        /// </summary>
        /// <param name="unloadAllLoadedObjects">完全卸载。</param>
        public void UnloadUnused(bool unloadAllLoadedObjects = true)
        {
            List<AssetBundleLoader> bundleLoaders = new List<AssetBundleLoader>(assetBundleLoaders.Values);
            foreach (AssetBundleLoader loader in bundleLoaders)
            {
                if (loader == null || loader.TotalParentRefCount > 0)
                    continue;

                if (unloadAllLoadedObjects && (loader.IsLoadInProgress || loader.IsUnloading))
                {
                    loader.UnloadAsync(true, () =>
                    {
                        if (loader.TotalParentRefCount <= 0 && !loader.IsLoadInProgress)
                        {
                            RemoveLoader(loader);
                        }
                    });
                }
                else
                {
                    loader.Unload(unloadAllLoadedObjects);
                    if (unloadAllLoadedObjects)
                    {
                        RemoveLoader(loader);
                    }
                }
            }
        }

        /// <summary>
        /// 异步卸载当前所有零引用资源包。
        /// </summary>
        /// <param name="unloadAllLoadedObjects">完全卸载。</param>
        /// <param name="callback">异步卸载完成时的回调函数。</param>
        public void UnloadUnusedAsync(
            bool unloadAllLoadedObjects = true,
            AssetBundleLoader.OnUnloadFinished callback = null
        ){
            List<AssetBundleLoader> unloadTargets = new List<AssetBundleLoader>();
            foreach (AssetBundleLoader loader in assetBundleLoaders.Values)
            {
                if (loader != null && loader.TotalParentRefCount <= 0)
                {
                    unloadTargets.Add(loader);
                }
            }

            UnloadTargets(unloadTargets, unloadAllLoadedObjects, callback);
        }

        private void UnloadTargets(List<AssetBundleLoader> targets, bool unloadAll, AssetBundleLoader.OnUnloadFinished callback)
        {
            int remaining = targets.Count;
            if (remaining == 0)
            {
                callback?.Invoke();
                return;
            }
            foreach (var loader in targets)
            {
                if (loader.TotalParentRefCount > 0)
                {
                    if (--remaining == 0) callback?.Invoke();
                    continue;
                }

                loader.UnloadAsync(unloadAll, () =>
                {
                    if (unloadAll && loader.TotalParentRefCount == 0 && !loader.IsLoadInProgress)
                        RemoveLoader(loader);
                    if (--remaining == 0) callback?.Invoke();
                });
            }
        }

        /// <summary>
        /// 通过资源包路径获取资源包加载器。
        /// </summary>
        /// <param name="assetBundlePath">资源包的路径。</param>
        /// <returns>找到的资源包加载器。</returns>
        public AssetBundleLoader GetAssetBundleLoader(string assetBundlePath)
        {
            if (assetBundleLoaders.TryGetValue(assetBundlePath, out AssetBundleLoader loader))
                return loader;

            return null;
        }

        /// <summary>
        /// 通过资源包路径获取已加载的资源包。
        /// </summary>
        /// <param name="assetBundlePath">资源包的路径。</param>
        /// <returns>找到的资源包。</returns>
        public AssetBundle GetAssetBundle(string assetBundlePath)
        {
            if (IsLoadFinished(assetBundlePath))
            {
                if (assetBundleLoaders.TryGetValue(assetBundlePath, out AssetBundleLoader loader))
                    return loader.AssetBundleContent;
            }

            return null;
        }

        /// <summary>
        /// 通过资产捆绑加载程序和对象名称获取资产对象。
        /// </summary>
        /// <typeparam name="T">资产对象的目标对象类型。</typeparam>
        /// <param name="assetBundlePath">assetBundle路径。</param>
        /// <param name="assetPath">assetPath名。（小写）</param>
        /// <param name="subAssetName">子资产名称。</param>
        /// <param name="loader">AssetBundleLoader</param>
        /// <returns>找到的资产对象。</returns>
        public T GetAssetObject<T>(string assetBundlePath, string assetPath, string subAssetName, out AssetBundleLoader loader)
            where T : Object
        {
            if (assetBundleLoaders.TryGetValue(assetBundlePath, out AssetBundleLoader loader2))
            {
                if (loader2 != null &&
                    loader2.IsLoadFinished &&
                    loader2.IsExpandFinished)
                {
                    loader = loader2;
                    if (subAssetName.IsNullOrEmpty())
                    {
                        if (loader2.TryGetAsset(assetPath, out Object asset))
                        {
                            return asset as T;
                        }
                    }
                    else
                    {
                        if (loader2.TryGetAsset(subAssetName, out Object subAsset))
                        {
                            return subAsset as T;
                        }
                    }
                }
            }
            loader = null;
            return null;
        }

        /// <summary>
        /// 通过资产捆绑加载程序和对象名称获取资产对象。
        /// </summary>
        /// <param name="assetBundlePath">assetBundle路径。</param>
        /// <param name="assetPath">assetPath名。（小写）</param>
        /// <param name="assetType">资产对象的目标对象类型。</param>
        /// <param name="subAssetName">子资产名称。</param>
        /// <param name="loader">AssetBundleLoader</param>
        /// <returns>找到的资产对象。</returns>
        public Object GetAssetObject(string assetBundlePath, string assetPath, System.Type assetType, string subAssetName, out AssetBundleLoader loader)
        {
            if (assetBundleLoaders.TryGetValue(assetBundlePath, out AssetBundleLoader loader2))
            {
                if (loader2 != null &&
                    loader2.IsLoadFinished &&
                    loader2.IsExpandFinished)
                {
                    loader = loader2;
                    if (subAssetName.IsNullOrEmpty())
                    {
                        if (loader2.TryGetAsset(assetPath, out Object asset))
                        {
                            return assetType == null || assetType.IsInstanceOfType(asset) ? asset : null;
                        }
                    }
                    else
                    {
                        if (loader2.TryGetAsset(subAssetName, out Object subAsset))
                        {
                            return assetType == null || assetType.IsInstanceOfType(subAsset) ? subAsset : null;
                        }
                    }
                }
            }
            loader = null;
            return null;
        }

        /// <summary>
        /// 获取所有加载器的所有资源对象。
        /// </summary>
        /// <param name="assetBundlePath"></param>
        /// <returns></returns>
        public Dictionary<string, Object> GetAllAssetObject(string assetBundlePath)
        {
            if (assetBundleLoaders.TryGetValue(assetBundlePath, out AssetBundleLoader loader))
            {
                return loader.GetAllAssetObject();
            }
            return null;
        }
        
        public Dictionary<string, Object> LoadAll(string assetBundlePath)
        {
            if (assetBundleLoaders.TryGetValue(assetBundlePath, out AssetBundleLoader loader))
            {
                return loader.GetAllAssetObject();
            }
            return null;
        }
        
        /// <summary>
        /// 获取所有加载器的加载进度。
        /// 正常值范围从 0 到 1。
        /// 但如果没有加载器，则返回 -1。
        /// </summary>
        /// <returns>加载进度。</returns>
        public float GetLoadProgress()
        {
            float allProgress = 0f;
            int cnt = assetBundleLoaders.Values.Count;
            if (cnt == 0)
            {
                return -1f;
            }

            foreach (AssetBundleLoader loader in assetBundleLoaders.Values)
            {
                allProgress += loader.LoadProgress;
            }

            float average = allProgress / cnt;
            return average;
        }

        /// <summary>
        /// 获取所有加载器的扩展进度。
        /// 正常值范围从 0 到 1。
        /// 但如果没有加载器，则返回 -1。
        /// </summary>
        /// <returns>加载进度。</returns>
        public float GetExpandProgress()
        {
            float allProgress = 0f;
            int cnt = assetBundleLoaders.Values.Count;
            if (cnt == 0)
            {
                return -1f;
            }

            foreach (AssetBundleLoader loader in assetBundleLoaders.Values)
            {
                allProgress += loader.ExpandProgress;
            }

            float average = allProgress / cnt;
            return average;
        }

        /// <summary>
        /// 获取所有加载器的卸载进度。
        /// 正常值范围从 0 到 1。
        /// 但如果没有加载器，则返回 -1。
        /// </summary>
        /// <returns>卸载进度。</returns>
        public float GetUnloadProgress()
        {
            int cnt = assetBundleLoaders.Values.Count;
            if (cnt == 0)
            {
                return -1f;
            }

            float allProgress = 0f;
            bool hasUnloadLoader = false;
            foreach (AssetBundleLoader loader in assetBundleLoaders.Values)
            {
                if (loader.IsUnloadCalled)
                {
                    hasUnloadLoader = true;
                    allProgress += loader.UnloadProgress;
                }
            }

            if (hasUnloadLoader)
            {
                float average = allProgress / cnt;
                return average;
            }
            else
            {
                return 1f;
            }
        }

        /// <summary>
        /// 通过资源包路径获取加载器的加载进度。
        /// 正常值范围从 0 到 1。
        /// 但如果没有加载器，则返回 -1。
        /// </summary>
        /// <param name="assetBundlePath">资源包的路径。</param>
        /// <returns>加载进度。</returns>
        public float GetLoadProgress(string assetBundlePath)
        {
            List<AssetBundleLoader> bundleLoaders = GetRelatedLoaders(assetBundlePath);
            if (bundleLoaders.Count == 0)
            {
                return -1f;
            }
            
            float allProgress = 0f;
            foreach (AssetBundleLoader loader in bundleLoaders)
            {
                allProgress += loader.LoadProgress;
            }

            float average = allProgress / bundleLoaders.Count;
            return average;
        }

        /// <summary>
        /// 通过资源包路径获取加载器的扩展进度。
        /// 正常值范围从 0 到 1。
        /// 但如果没有加载器，则返回 -1。
        /// </summary>
        /// <param name="assetBundlePath">资源包的路径。</param>
        /// <returns>加载进度。</returns>
        public float GetExpandProgress(string assetBundlePath)
        {
            List<AssetBundleLoader> bundleLoaders = GetRelatedLoaders(assetBundlePath);
            if (bundleLoaders.Count == 0)
            {
                return -1f;
            }

            float allProgress = 0f;
            foreach (AssetBundleLoader loader in bundleLoaders)
            {
                allProgress += loader.ExpandProgress;
            }

            float average = allProgress / bundleLoaders.Count;
            return average;
        }

        /// <summary>
        /// 通过资源包路径获取加载器的卸载进度。
        /// 正常值范围从 0 到 1。
        /// 但如果没有加载器，则返回 -1。
        /// </summary>
        /// <param name="assetBundlePath">资源包的路径。</param>
        /// <returns>卸载进度。</returns>
        public float GetUnloadProgress(string assetBundlePath)
        {
            List<AssetBundleLoader> bundleLoaders = GetRelatedLoaders(assetBundlePath);
            int cnt = bundleLoaders.Count;
            if (cnt == 0)
            {
                return -1f;
            }

            float allProgress = 0f;
            bool hasUnloadLoader = false;
            foreach (AssetBundleLoader loader in bundleLoaders)
            {
                if (loader.IsUnloadCalled)
                {
                    hasUnloadLoader = true;
                    allProgress += loader.UnloadProgress;
                }
            }

            if (hasUnloadLoader)
            {
                float average = allProgress / cnt;
                return average;
            }
            else
            {
                return 1f;
            }
        }

        /// <summary>
        /// 查询所有资源包是否已加载完成。
        /// </summary>
        /// <returns>
        /// 如果所有加载已完成，则返回 true，
        /// 否则返回 false。
        /// </returns>
        public bool IsLoadFinished()
        {
            bool allLoaderFinished = true;
            foreach (AssetBundleLoader loader in assetBundleLoaders.Values)
            {
                if (!loader.IsLoadFinished)
                {
                    allLoaderFinished = false;
                    break;
                }
            }

            return allLoaderFinished;
        }

        /// <summary>
        /// 查询所有资产对象是否已加载完成。
        /// </summary>
        /// <returns>
        /// 如果所有加载已完成，则返回 true，
        /// 否则返回 false。
        /// </returns>
        public bool IsExpandFinished()
        {
            bool allLoaderFinished = true;
            foreach (AssetBundleLoader loader in assetBundleLoaders.Values)
            {
                if (!loader.IsExpandFinished)
                {
                    allLoaderFinished = false;
                    break;
                }
            }

            return allLoaderFinished;
        }

        /// <summary>
        /// 查询所有资源包是否已卸载完成。
        /// </summary>
        /// <returns>
        /// 如果所有卸载已完成，则返回 true，
        /// 否则返回 false。
        /// </returns>
        public bool IsUnloadFinished()
        {
            bool allLoaderFinished = true;
            foreach (AssetBundleLoader loader in assetBundleLoaders.Values)
            {
                if (loader.IsUnloadFinished)
                {
                    allLoaderFinished = false;
                    break;
                }
            }

            return allLoaderFinished;
        }

        /// <summary>
        /// 查询指定的资源包是否已加载完成。
        /// </summary>
        /// <param name="assetBundlePath">资源包的路径。</param>
        /// <returns>
        /// 如果指定的加载已完成，则返回 true，
        /// 否则返回 false。
        /// </returns>
        public bool IsLoadFinished(string assetBundlePath)
        {
            List<AssetBundleLoader> bundleLoaders = GetRelatedLoaders(assetBundlePath);
            if (bundleLoaders.Count == 0)
                return false;

            bool allLoaderFinished = true;
            foreach (AssetBundleLoader loader in bundleLoaders)
            {
                if (!loader.IsLoadFinished)
                {
                    allLoaderFinished = false;
                    break;
                }
            }

            return allLoaderFinished;
        }

        /// <summary>
        /// 查询指定的资产对象是否已加载完成。
        /// </summary>
        /// <param name="assetBundlePath">资产对象的路径。</param>
        /// <returns>
        /// 如果指定的加载已完成，则返回 true，
        /// 否则返回 false。
        /// </returns>
        public bool IsExpandFinished(string assetBundlePath)
        {
            List<AssetBundleLoader> bundleLoaders = GetRelatedLoaders(assetBundlePath);
            if (bundleLoaders.Count == 0)
                return false;

            bool allLoaderFinished = true;
            foreach (AssetBundleLoader loader in bundleLoaders)
            {
                if (!loader.IsExpandFinished)
                {
                    allLoaderFinished = false;
                    break;
                }
            }

            return allLoaderFinished;
        }

        /// <summary>
        /// 查询指定的资源包是否已卸载完成。
        /// </summary>
        /// <param name="assetBundlePath">资源包的路径。</param>
        /// <returns>
        /// 如果指定的卸载已完成，则返回 true，
        /// 否则返回 false。
        /// </returns>
        public bool IsUnloadFinished(string assetBundlePath)
        {
            List<AssetBundleLoader> bundleLoaders = GetRelatedLoaders(assetBundlePath);
            if (bundleLoaders.Count == 0)
                return true;

            bool allLoaderFinished = true;
            foreach (AssetBundleLoader loader in bundleLoaders)
            {
                if (loader.IsUnloadFinished)
                {
                    allLoaderFinished = false;
                    break;
                }
            }

            return allLoaderFinished;
        }

        /// <summary>
        /// 获取没有ab名的路径，传入assetName
        /// </summary>
        /// <param name="assetName"></param>
        /// <returns></returns>
        public static string GetAssetBundlePathWithoutAb(string assetName)
        {
            string fullPath;
            
            if (F8GamePrefs.GetBool(nameof(F8GameConfig.ForceRemoteAssetBundle)))
            {
                fullPath = AssetBundleHelper.GetAssetBundleFullName(null, AssetBundleHelper.SourceType.REMOTE_ADDRESS);
            }
            else if (GameConfig.LocalGameVersion.EnableHotUpdate &&
                     AssetBundleMap.Mappings.TryGetValue(assetName, out AssetBundleMap.AssetMapping assetMapping) &&
                     assetMapping != null &&
                     !string.IsNullOrEmpty(assetMapping.Updated))
            {
                fullPath = AssetBundleHelper.GetAssetBundleFullName(null, AssetBundleHelper.SourceType.HOT_UPDATE_PATH);
            }
            else if (GameConfig.LocalGameVersion.EnablePackage &&
                     AssetBundleMap.Mappings.TryGetValue(assetName, out AssetBundleMap.AssetMapping assetMappingPackage) &&
                     assetMappingPackage != null &&
                     !string.IsNullOrEmpty(assetMappingPackage.Package))
            {
                fullPath = AssetBundleHelper.GetAssetBundleFullName(null, AssetBundleHelper.SourceType.PACKAGE_PATH);
            }
            else
            {
                fullPath = AssetBundleHelper.GetAssetBundleFullName(null, AssetBundleHelper.SourceType.STREAMING_ASSETS);
            }
            
            return fullPath;
        }
        
        /// <summary>
        /// 获取没有ab名的路径，传入abName
        /// </summary>
        /// <param name="abName"></param>
        /// <returns></returns>
        public static string GetAssetBundlePathByAbName(string abName)
        {
            string fullPath;
            
            if (F8GamePrefs.GetBool(nameof(F8GameConfig.ForceRemoteAssetBundle)))
            {
                fullPath = AssetBundleHelper.GetAssetBundleFullName(abName, AssetBundleHelper.SourceType.REMOTE_ADDRESS);
            }
            else if (GameConfig.LocalGameVersion.EnableHotUpdate && File.Exists(AssetBundleHelper.GetAssetBundleFullName(abName, AssetBundleHelper.SourceType.HOT_UPDATE_PATH)))
            {
                fullPath = AssetBundleHelper.GetAssetBundleFullName(abName, AssetBundleHelper.SourceType.HOT_UPDATE_PATH);
            }
            else if (GameConfig.LocalGameVersion.EnablePackage && File.Exists(AssetBundleHelper.GetAssetBundleFullName(abName, AssetBundleHelper.SourceType.PACKAGE_PATH)))
            {
                fullPath = AssetBundleHelper.GetAssetBundleFullName(abName, AssetBundleHelper.SourceType.PACKAGE_PATH);
            }
            else
            {
                fullPath = AssetBundleHelper.GetAssetBundleFullName(abName, AssetBundleHelper.SourceType.STREAMING_ASSETS);
            }
            
            return fullPath;
        }
        
        public static string GetRemoteAssetBundleCompletePath()
        {
            if (!string.IsNullOrEmpty(GameConfig.GetAssetRemoteAddress()))
            {
                string remoteABFullPath
                    = AssetBundleHelper.GetAssetBundleFullName(null, AssetBundleHelper.SourceType.REMOTE_ADDRESS);
                return remoteABFullPath;
            }
            return null;
        }
        
        private string[] GetDependenciedAssetBundles(string abName)
        {
            if (manifest != null) return manifest.GetAllDependencies(abName);
            LogF8.LogError("AssetBundleManifest 为空，需在初始化资产模块后调用 LoadAssetBundleManifest，参考 GameLauncher.cs");
            return new string[] { };
        }

        public Hash128 GetAssetBundleHash(string abName)
        {
            if (manifest != null) return manifest.GetAssetBundleHash(abName);
            LogF8.LogError("AssetBundleManifest 为空，需在初始化资产模块后调用 LoadAssetBundleManifest，参考 GameLauncher.cs");
            return default(Hash128);
        }
        
        private List<AssetBundleLoader> GetRelatedLoaders(string assetBundlePath)
        {
            List<AssetBundleLoader> result = new List<AssetBundleLoader>();
            if (string.IsNullOrEmpty(assetBundlePath)) return result;

            foreach (AssetBundleLoader loader in assetBundleLoaders.Values)
            {
                if (loader.IsParentBundle(assetBundlePath))
                {
                    result.Add(loader);
                }
            }
            return result;
        }

        private void RemoveLoader(AssetBundleLoader loader)
        {
            if (loader == null)
                return;

            List<string> keys = new List<string>();
            foreach (var kv in assetBundleLoaders)
            {
                if (kv.Value == loader)
                {
                    keys.Add(kv.Key);
                }
            }

            foreach (string key in keys)
            {
                assetBundleLoaders.Remove(key);
            }
        }

        private void Clear()
        {
            foreach (var loader in assetBundleLoaders.Values)
            {
                loader.Clear(true);
            }

            assetBundleLoaders.Clear();
        }

        public static AssetBundleCreateRequest GetLoadFromAssetBundleDownloadRequest(DownloadRequest request)
        {
            AssetBundleCreateRequest assetBundleCreateRequest = null;
            int offsetValue = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleOffset));
            int xorKey = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleXorKey));
            if (offsetValue != 0)
            {
                byte[] data = new byte[request.DownloadedFileBytes.Length - offsetValue];
                Buffer.BlockCopy(request.DownloadedFileBytes, offsetValue, data, 0, data.Length);
                assetBundleCreateRequest = AssetBundle.LoadFromMemoryAsync(data);
            }
            else if (xorKey != 0)
            {
                byte[] data = new byte[request.DownloadedFileBytes.Length];
                Buffer.BlockCopy(request.DownloadedFileBytes, 0, data, 0, data.Length);
                for (int i = 0; i < data.Length; i++) data[i] ^= (byte)xorKey;
                assetBundleCreateRequest = AssetBundle.LoadFromMemoryAsync(data);
            }
            else
            {
                assetBundleCreateRequest = null;
            }
            return assetBundleCreateRequest;
        }
        
        public static AssetBundleCreateRequest GetLoadFromAsyncAssetBundle(string assetBundlePath, ref BundleStream bundleStream)
        {
            AssetBundleCreateRequest assetBundleLoadRequest;
            int offsetValue = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleOffset));
            int xorKey = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleXorKey));
            if (offsetValue != 0)
            {
                assetBundleLoadRequest = AssetBundle.LoadFromFileAsync(
                    assetBundlePath,
                    0U,
                    (ulong)offsetValue
                );
            }
            else if (xorKey != 0)
            {
#if !UNITY_EDITOR && UNITY_ANDROID
                byte[] abData = SyncStreamingAssetsLoader.Instance.LoadBytes(assetBundlePath.Replace(URLSetting.STREAMINGASSETS_URL, ""));
                Util.Encryption.XOR_Decrypt(abData, (byte)xorKey);
                assetBundleLoadRequest = AssetBundle.LoadFromMemoryAsync(abData);
#else
                bundleStream = new BundleStream(
                    (byte)xorKey,
                    assetBundlePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite
                );
                
                assetBundleLoadRequest = AssetBundle.LoadFromStreamAsync(bundleStream);
#endif
            }
            else
            {
                assetBundleLoadRequest = AssetBundle.LoadFromFileAsync(assetBundlePath);
            }
            return assetBundleLoadRequest;
        }

        public static AssetBundle GetLoadFromAssetBundle(string assetBundlePath, ref BundleStream bundleStream)
        {
            AssetBundle assetBundle;
            int offsetValue = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleOffset));
            int xorKey = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleXorKey));
            if (offsetValue != 0)
            {
                assetBundle = AssetBundle.LoadFromFile(
                    assetBundlePath,
                    0U,
                    (ulong)offsetValue
                );
            }
            else if (xorKey != 0)
            {
#if !UNITY_EDITOR && UNITY_ANDROID
                byte[] abData = SyncStreamingAssetsLoader.Instance.LoadBytes(assetBundlePath.Replace(URLSetting.STREAMINGASSETS_URL, ""));
                Util.Encryption.XOR_Decrypt(abData, (byte)xorKey);
                assetBundle = AssetBundle.LoadFromMemory(abData);
#else
                bundleStream = new BundleStream(
                    (byte)xorKey,
                    assetBundlePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite
                );
                
                assetBundle = AssetBundle.LoadFromStream(bundleStream);
#endif
            }
            else
            {
                assetBundle = AssetBundle.LoadFromFile(assetBundlePath);
            }
            return assetBundle; 
        }
        
        public IEnumerator LoadAssetBundleManifest()
        {
            if (AssetBundleMap.Mappings.Count == 0)
                yield break;
#if UNITY_EDITOR
            if (AssetManager.Instance.IsEditorMode)
                yield break;
#endif
            string manifestPath = GetAssetBundlePathByAbName(AssetBundleMap.Mappings.GetOrDefault(URLSetting.GetPlatformName()).AbName);
            if (manifestPath == null)
                yield break;
            
            if (FileTools.IsLegalURI(manifestPath))
            {
                int offsetValue = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleOffset));
                int xorKey = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleXorKey));
                
                DownloadRequest assetBundleDownloadRequest = new DownloadRequest(
                    xorKey != 0 || offsetValue != 0 ?
                    DownloadRequest.DownloadType.FILE :
                    DownloadRequest.DownloadType.ASSET_BUNDLE);
                yield return assetBundleDownloadRequest.SendAssetBundleDownloadRequestCoroutine(manifestPath);
                if (assetBundleDownloadRequest.DownloadedAssetBundle)
                {
                    manifest = assetBundleDownloadRequest.DownloadedAssetBundle.LoadAsset<AssetBundleManifest>("AssetBundleManifest");
                    manifest.GetAllAssetBundles();
                    assetBundleDownloadRequest.DownloadedAssetBundle.Unload(false);
                }
                else
                {
                    LogF8.LogError("AssetBundle清单加载失败：" + manifestPath);
                }
            }
            else
            {
                BundleStream bundleStream = null;
                AssetBundle assetBundle = GetLoadFromAssetBundle(manifestPath, ref bundleStream);
                
                if (assetBundle)
                {
                    manifest = assetBundle.LoadAsset<AssetBundleManifest>("AssetBundleManifest");
                    manifest.GetAllAssetBundles();
                    assetBundle.Unload(false);
                    bundleStream?.Close();
                }
                else
                {
                    LogF8.LogError("AssetBundle清单加载失败：" + manifestPath);
                }
            }
        }
        
        public void OnInit(object createParam)
        {
        }
        
        public void OnUpdate()
        {
            assetBundleLoadersList.Clear();
            assetBundleLoadersList.AddRange(assetBundleLoaders.Values);
            for (int i = 0; i < assetBundleLoadersList.Count; i++)
            {
                assetBundleLoadersList[i]?.OnUpdate();
            }
        }

        public void OnLateUpdate()
        {
            
        }

        public void OnFixedUpdate()
        {
            
        }

        public void OnTermination()
        {
            Clear();
            base.Destroy();
        }
    }
}
