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
        // 每个主包的依赖组只在首次持有时创建。发布后不再修改成员，允许回调重入。
        private readonly Dictionary<string, List<AssetBundleLoader>> groups = new Dictionary<string, List<AssetBundleLoader>>();
        // 最后一次 Release 后仍需追踪整组的卸载，直到依赖的原生操作也结束。
        private readonly Dictionary<string, List<AssetBundleLoader>> unloadingGroups = new Dictionary<string, List<AssetBundleLoader>>();
        private static readonly List<AssetBundleLoader> EmptyGroup = new List<AssetBundleLoader>(0);
        private readonly HashSet<AssetBundleLoader> active = new HashSet<AssetBundleLoader>();
        private readonly List<AssetBundleLoader> updateSnapshot = new List<AssetBundleLoader>();

        public Dictionary<string, AssetBundleLoader> GetAssetBundleLoaders()
        {
            return assetBundleLoaders;
        }

        public int Retain(string assetBundlePath) => Retain(assetBundlePath, false);

        internal int Retain(string assetBundlePath, bool forHandle)
        {
            if (string.IsNullOrEmpty(assetBundlePath)) return 0;
            if (!groups.TryGetValue(assetBundlePath, out var group))
            {
                if (!assetBundleLoaders.TryGetValue(assetBundlePath, out var main)) return 0;
                // 最后一次释放已经移除了父引用。实际卸载开始前仍可重新持有整组。
                group = new List<AssetBundleLoader> { main };
                foreach (var path in main.dependentNames.Keys)
                {
                    if (path == assetBundlePath) continue;
                    if (!assetBundleLoaders.TryGetValue(path, out var dependency)) return 0;
                    group.Add(dependency);
                }
            }

            foreach (var loader in group)
                if (loader.IsUnloading) return 0;
            groups[assetBundlePath] = group;
            foreach (var loader in group) loader.AddParentBundle(assetBundlePath);
            // 取消排队中的卸载会同步执行旧回调，先保护这次请求刚取得的引用。
            if (forHandle) group[0].HandleReferences++;
            foreach (var loader in group) loader.CancelPendingUnload();
            return group.Count;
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
            return LoadGroup(info, assetType, subAssetName, isLoadAll, isSubAsset)?.AssetBundleContent;
        }

        // 只有真正取得了引用才返回加载器。即便打开包失败，句柄也能据此精确回滚。
        internal AssetBundleLoader LoadGroup(AssetManager.AssetInfo info, Type assetType, string subAssetName,
            bool isLoadAll = false, bool isSubAsset = false, bool forHandle = false)
        {
            var group = AcquireGroup(info);
            // 原生卸载无法同步取消，不能阻塞 Unity 主线程。回滚本次引用，允许稍后重试。
            foreach (var member in group)
            {
                if (!member.IsUnloading) continue;
                ReleaseGroup(info.AssetBundlePath);
                return null;
            }
            var main = group[0];
            if (forHandle) main.HandleReferences++;
            string assetPath = info.AssetPath[0];
            // 依赖先于主包完成；已提交的本地异步请求由加载器接管，不卸载再打开。
            for (int i = group.Count - 1; i >= 0; i--)
            {
                group[i].Load();
                main.AddDependentNames(group[i].AssetBundlePath, true);
            }
            main.Expand(assetPath, assetType, subAssetName, isLoadAll, isSubAsset);
            return main;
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
            return LoadGroupAsync(info, assetType, subAssetName, loadCallback, isLoadAll, isSubAsset, false);
        }

        internal AssetBundleLoader LoadGroupAsync(AssetManager.AssetInfo info, Type assetType, string subAssetName,
            AssetBundleLoader.OnLoadFinished loadCallback, bool isLoadAll, bool isSubAsset, bool forHandle)
        {
            var group = AcquireGroup(info);
            // 用户提前释放时仍需保留整组，直到读取结束。
            string assetPath = info.AssetPath[0];
            foreach (var member in group) member.BeginGroupLoad();
            var main = group[0];
            if (forHandle) main.HandleReferences++;
            int remaining = group.Count;
            string failure = null;
            void Finished()
            {
                try { loadCallback?.Invoke(failure == null ? main.AssetBundleContent : null); }
                finally
                {
                    foreach (var member in group) member.EndGroupLoad();
                }
            }
            foreach (var loader in group)
            {
                loader.LoadAsync(content =>
                {
                    if (content == null) failure ??= loader.LoadError ?? loader.AssetBundlePath;
                    else main.AddDependentNames(loader.AssetBundlePath, true);
                    if (--remaining != 0) return;
                    // 依赖缺失时禁止展开主包，否则 Unity 会缓存一个引用不完整的对象。
                    if (failure != null) main.FailExpansion(failure, Finished);
                    else main.ExpandAsync(assetPath, assetType, subAssetName, Finished, isLoadAll, isSubAsset);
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
            var group = ReleaseGroup(assetBundlePath);
            if (group.Count == 0 || group[0].IsParentBundle(assetBundlePath)) return;
            foreach (var loader in group)
            {
                if (!loader.HasParents && (loader.IsLoadInProgress || loader.IsUnloading))
                {
                    UnloadGroup(assetBundlePath, group, unloadAllLoadedObjects, null);
                    return;
                }
            }
            foreach (var loader in group) UnloadUnreferenced(loader, unloadAllLoadedObjects);
        }

        private void UnloadUnreferenced(AssetBundleLoader loader, bool unloadAll)
        {
            if (loader == null || loader.HasParents) return;
            if (unloadAll && (loader.IsLoadInProgress || loader.IsUnloading))
            {
                UnloadAfterCompletion(loader);
                return;
            }
            loader.Unload(unloadAll);
            if (unloadAll) RemoveLoader(loader);
        }

        private void UnloadAfterCompletion(AssetBundleLoader loader)
        {
            loader.UnloadAsync(true, () =>
            {
                if (!loader.HasParents && !loader.IsLoadInProgress) RemoveLoader(loader);
            });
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

            if (assetBundleLoaders.TryGetValue(loader.AssetBundlePath, out var current) && ReferenceEquals(loader, current))
                Unload(loader.AssetBundlePath, unloadAllLoadedObjects);
            else
                loader.Clear(unloadAllLoadedObjects);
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
            var group = ReleaseGroup(assetBundlePath);
            if (group.Count != 0 && !group[0].IsParentBundle(assetBundlePath))
            {
                UnloadGroup(assetBundlePath, group, unloadAllLoadedObjects, callback);
                return;
            }

            if (group.Count == 0 && !string.IsNullOrEmpty(assetBundlePath) &&
                unloadingGroups.TryGetValue(assetBundlePath, out var pending))
            {
                UnloadTargets(pending, unloadAllLoadedObjects, callback);
                return;
            }
            callback?.Invoke();
        }

        private void UnloadGroup(string path, List<AssetBundleLoader> group, bool unloadAll,
            AssetBundleLoader.OnUnloadFinished callback)
        {
            unloadingGroups[path] = group;
            UnloadTargets(group, unloadAll, () =>
            {
                // 回调可以重新获取和释放同一路径，只移除本轮登记的组。
                if (unloadingGroups.TryGetValue(path, out var current) && ReferenceEquals(current, group))
                    unloadingGroups.Remove(path);
                callback?.Invoke();
            });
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

            if (assetBundleLoaders.TryGetValue(loader.AssetBundlePath, out var current) && ReferenceEquals(loader, current))
                UnloadAsync(loader.AssetBundlePath, unloadAllLoadedObjects, callback);
            else
                loader.UnloadAsync(unloadAllLoadedObjects, callback);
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
                if (op == null) callback?.Invoke();
                else if (callback != null) op.completed += _ => callback();
            }
        }

        /// <summary>
        /// 同步卸载当前所有零引用资源包。
        /// </summary>
        /// <param name="unloadAllLoadedObjects">完全卸载。</param>
        public void UnloadUnused(bool unloadAllLoadedObjects = true)
        {
            foreach (var loader in new List<AssetBundleLoader>(assetBundleLoaders.Values))
                UnloadUnreferenced(loader, unloadAllLoadedObjects);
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
                if (loader != null && !loader.HasParents)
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
                if (loader.HasParents)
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
            return GetAssetObject(assetBundlePath, assetPath, typeof(T), subAssetName, out loader) as T;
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
            if (assetBundleLoaders.TryGetValue(assetBundlePath, out loader) && loader != null &&
                loader.IsLoadFinished && !loader.IsUnloading)
                return loader.FindAsset(assetPath, assetType, subAssetName);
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
            if (groups.Count == 0) return -1f;
            // 只有作为入口加载的包才发起资源展开，纯依赖包不会有展开进度。
            float progress = 0f;
            foreach (var group in groups.Values) progress += group[0].ExpandProgress;
            return progress / groups.Count;
        }

        /// <summary>
        /// 获取所有加载器的卸载进度。
        /// 正常值范围从 0 到 1。
        /// 但如果没有加载器，则返回 -1。
        /// </summary>
        /// <returns>卸载进度。</returns>
        public float GetUnloadProgress()
        {
            if (assetBundleLoaders.Count == 0) return -1f;
            int count = 0;
            float progress = 0f;
            foreach (var loader in assetBundleLoaders.Values)
            {
                if (!loader.IsUnloadCalled) continue;
                count++;
                progress += loader.UnloadProgress;
            }
            return count == 0 ? 1f : progress / count;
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
            var group = GetRelatedLoaders(assetBundlePath);
            return group.Count == 0 ? -1f : group[0].ExpandProgress;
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
            if (string.IsNullOrEmpty(assetBundlePath)) return -1f;
            if (!unloadingGroups.TryGetValue(assetBundlePath, out var group))
                return assetBundleLoaders.ContainsKey(assetBundlePath) ? 1f : -1f;

            int count = 0;
            float progress = 0f;
            foreach (var loader in group)
            {
                if (!loader.IsUnloadCalled) continue;
                count++;
                progress += loader.UnloadProgress;
            }
            return count == 0 ? 1f : progress / count;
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
            foreach (var group in groups.Values)
                if (!group[0].IsExpandFinished) return false;
            return true;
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
            if (unloadingGroups.Count != 0) return false;
            foreach (var loader in assetBundleLoaders.Values)
                if (loader.IsUnloadCalled && !loader.IsUnloadFinished) return false;
            return true;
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
            var group = GetRelatedLoaders(assetBundlePath);
            return group.Count != 0 && group[0].IsExpandFinished;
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
            if (string.IsNullOrEmpty(assetBundlePath)) return true;
            if (unloadingGroups.ContainsKey(assetBundlePath)) return false;
            return !assetBundleLoaders.TryGetValue(assetBundlePath, out var loader) ||
                   !loader.IsUnloadCalled || loader.IsUnloadFinished;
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
        
        private AssetBundleLoader GetOrCreate(string path)
        {
            if (assetBundleLoaders.TryGetValue(path, out var loader)) return loader;
            loader = new AssetBundleLoader();
            loader.Init(path);
            loader.ScheduleUpdate = Track;
            assetBundleLoaders.Add(path, loader);
            return loader;
        }

        private List<AssetBundleLoader> AcquireGroup(AssetManager.AssetInfo info)
        {
            string path = info.AssetBundlePath;
            if (!groups.TryGetValue(path, out var group))
            {
                var dependencies = GetDependenciedAssetBundles(info.AbName);
                var main = GetOrCreate(path);
                group = new List<AssetBundleLoader>(dependencies.Length + 1) { main };
                main.dependentNames.Clear();
                main.AddDependentNames(path);
                // 显式远程加载和强制远程加载应使用同一来源。固定主包本次解析出的根地址。
                string remoteRoot = FileTools.IsLegalHTTPURI(path) && !string.IsNullOrEmpty(info.AbName) &&
                                    path.EndsWith(info.AbName, StringComparison.Ordinal)
                    ? path.Substring(0, path.Length - info.AbName.Length) : null;
                foreach (string name in dependencies)
                {
                    string dependency = remoteRoot == null ? GetAssetBundlePathByAbName(name) : remoteRoot + name;
                    if (main.dependentNames.ContainsKey(dependency)) continue;
                    group.Add(GetOrCreate(dependency));
                    main.AddDependentNames(dependency);
                }
                groups.Add(path, group);
            }
            foreach (var loader in group) loader.AddParentBundle(path);
            return group;
        }

        private List<AssetBundleLoader> GetRelatedLoaders(string path)
        {
            return !string.IsNullOrEmpty(path) && groups.TryGetValue(path, out var group) ? group : EmptyGroup;
        }

        private List<AssetBundleLoader> ReleaseGroup(string path)
        {
            var group = GetRelatedLoaders(path);
            if (group.Count == 0) return group;
            var main = group[0];
            // 只比较这个根包的直接引用。作为其他包依赖时持有的引用彼此独立。
            if (main.HandleReferences > 0 && main.GetParentBundleRefCount(path) <= main.HandleReferences)
                return EmptyGroup;
            foreach (var loader in group) loader.RemoveParentBundle(path);
            if (!group[0].IsParentBundle(path)) groups.Remove(path);
            return group;
        }

        private void RemoveLoader(AssetBundleLoader loader)
        {
            if (assetBundleLoaders.TryGetValue(loader.AssetBundlePath, out var current) && ReferenceEquals(current, loader))
                assetBundleLoaders.Remove(loader.AssetBundlePath);
            active.Remove(loader);
            loader.ScheduleUpdate = null;
        }

        private void Clear()
        {
            var snapshot = new List<AssetBundleLoader>(assetBundleLoaders.Values);
            groups.Clear();
            unloadingGroups.Clear();
            active.Clear();
            assetBundleLoaders.Clear();
            foreach (var loader in snapshot)
            {
                loader.ScheduleUpdate = null;
                loader.Clear(true);
            }
        }

        public static AssetBundleCreateRequest GetLoadFromAssetBundleDownloadRequest(DownloadRequest request)
        {
            var bytes = request?.DownloadedFileBytes;
            if (bytes == null || bytes.Length == 0) return null;
            AssetBundleCreateRequest assetBundleCreateRequest = null;
            int offsetValue = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleOffset));
            int xorKey = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleXorKey));
            if (offsetValue != 0)
            {
                if (offsetValue < 0 || offsetValue >= bytes.Length) return null;
                byte[] data = new byte[bytes.Length - offsetValue];
                Buffer.BlockCopy(bytes, offsetValue, data, 0, data.Length);
                assetBundleCreateRequest = AssetBundle.LoadFromMemoryAsync(data);
            }
            else if (xorKey != 0)
            {
                byte[] data = new byte[bytes.Length];
                Buffer.BlockCopy(bytes, 0, data, 0, data.Length);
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
                AssetBundle bundle = null;
                try
                {
                    yield return assetBundleDownloadRequest.SendAssetBundleDownloadRequestCoroutine(manifestPath);
                    bundle = assetBundleDownloadRequest.DownloadedAssetBundle;
                    var next = bundle != null ? bundle.LoadAsset<AssetBundleManifest>("AssetBundleManifest") : null;
                    if (next == null)
                    {
                        LogF8.LogError("AssetBundle清单加载失败：" + manifestPath);
                        yield break;
                    }
                    next.GetAllAssetBundles();
                    manifest = next;
                }
                finally
                {
                    if (bundle != null) bundle.Unload(false);
                    assetBundleDownloadRequest.Dispose();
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
        
        private void Track(AssetBundleLoader loader) => active.Add(loader);

        public void OnUpdate()
        {
            if (active.Count == 0) return;
            // 回调可开启新请求或移除旧包。只对本帧开始时仍需轮询的加载器做快照。
            updateSnapshot.Clear();
            foreach (var loader in active) updateSnapshot.Add(loader);
            foreach (var loader in updateSnapshot)
            {
                loader.OnUpdate();
                if (!loader.NeedsUpdate) active.Remove(loader);
            }
            updateSnapshot.Clear();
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
