using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace F8Framework.Core
{
    /// <summary>
    /// 提供资源管理工具 - 包括加载和卸载。
    /// </summary> 
    public class ResourcesManager : ModuleSingleton<ResourcesManager>, IModule
    {
        private Dictionary<string, ResourcesLoader> resourceLoaders = new Dictionary<string, ResourcesLoader>();
        
        public Dictionary<string, ResourcesLoader> GetResourceLoaders()
        {
            return resourceLoaders;
        }
        
        public ResourcesLoader GetResourceLoader(string resourcePath)
        {
            return resourceLoaders.GetValueOrDefault(resourcePath);
        }

        // 所有入口每次只持有一次引用。回调可能当场释放，因此必须先完成登记。
        internal ResourcesLoader Acquire(string resourcePath, bool forHandle = false)
        {
            if (!resourceLoaders.TryGetValue(resourcePath, out var loader))
            {
                loader = new ResourcesLoader();
                loader.Init(resourcePath);
                resourceLoaders.Add(resourcePath, loader);
            }
            loader.Retain();
            if (forHandle) loader.HandleReferences++;
            return loader;
        }

        public int Retain(string resourcePath)
        {
            if (resourceLoaders.TryGetValue(resourcePath, out ResourcesLoader loader))
            {
                return loader.Retain();
            }

            return 0;
        }
        
        /// <summary>
        /// 通过相对资源名称同步加载。
        /// 如果资源重复加载，将直接从资源池提供。
        /// </summary>
        /// <typeparam name="T">Asset对象的目标对象类型。</typeparam>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <returns>加载的资源对象。</returns>
        public T Load<T>(string resourcePath)
            where T : Object
        {
            ResourcesLoader loader = Acquire(resourcePath);
            return loader.Load<T>();
        }

        /// <summary>
        /// 通过相对资源名称同步加载。
        /// 如果资源重复加载，将直接从资源池提供。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <param name="resourceType">Asset对象的目标对象类型。</param>
        /// <returns>加载的资源对象。</returns>
        public Object Load(string resourcePath, System.Type resourceType)
        {
            ResourcesLoader loader = Acquire(resourcePath);
            return loader.Load(resourceType);
        }

        /// <summary>
        /// 通过相对资源名称同步加载。
        /// 如果资源重复加载，将直接从资源池提供。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <returns>加载的资源对象。</returns>
        public Object Load(string resourcePath)
        {
            ResourcesLoader loader = Acquire(resourcePath);
            return loader.Load();
        }

        /// <summary>
        /// 通过相对资源名称异步加载。
        /// 如果资源重复加载，将直接从资源池提供。
        /// </summary>
        /// <typeparam name="T">Asset对象的目标对象类型。</typeparam>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <param name="callback">异步加载完成的回调。</param>
        public ResourcesLoader LoadAsync<T>(
            string resourcePath,
            OnAssetObject<T> callback = null)
            where T : Object
        {
            ResourcesLoader loader = Acquire(resourcePath);
            loader.LoadAsync<T>(callback);
            return loader;
        }
        
        /// <summary>
        /// 通过相对资源名称异步加载。
        /// 如果资源重复加载，将直接从资源池提供。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <param name="resourceType">Asset对象的目标对象类型。</param>
        /// <param name="callback">异步加载完成的回调。</param>
        public ResourcesLoader LoadAsync(
            string resourcePath,
            System.Type resourceType,
            OnAssetObject<Object> callback = null)
        {
            ResourcesLoader loader = Acquire(resourcePath);
            loader.LoadAsync(resourceType, callback);
            return loader;
        }
        
        /// <summary>
        /// 通过相对资源名称异步加载。
        /// 如果资源重复加载，将直接从资源池提供。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <param name="callback">异步加载完成的回调。</param>
        public ResourcesLoader LoadAsync(
            string resourcePath,
            OnAssetObject<Object> callback = null)
        {
            ResourcesLoader loader = Acquire(resourcePath);
            loader.LoadAsync(callback);
            return loader;
        }

        /// <summary>
        /// 通过相对资源名称同步卸载。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <param name="unloadAllLoadedObjects"></param>
        public void Unload(string resourcePath, bool unloadAllLoadedObjects = false)
        {
            UnloadAsync(resourcePath, unloadAllLoadedObjects);
        }

        public void UnloadAsync(string resourcePath, bool unloadAllLoadedObjects = false,
            AssetBundleLoader.OnUnloadFinished callback = null)
        {
            if (string.IsNullOrEmpty(resourcePath) || !resourceLoaders.TryGetValue(resourcePath, out var loader)
                || loader.Release() > 0)
            {
                callback?.Invoke();
                return;
            }

            if (!unloadAllLoadedObjects)
            {
                // 只释放引用，资源保留至 UnloadUnused。
                if (callback != null) loader.SetOnCompleted(callback.Invoke);
                return;
            }

            ClearUnused(resourcePath, loader, callback);
        }

        private void ClearUnused(string path, ResourcesLoader loader, AssetBundleLoader.OnUnloadFinished callback = null)
        {
            if (loader != null && loader.RefCount > 0)
            {
                callback?.Invoke();
                return;
            }

            void Finished()
            {
                if ((loader == null || loader.RefCount <= 0) &&
                    resourceLoaders.TryGetValue(path, out var current) && ReferenceEquals(current, loader))
                {
                    resourceLoaders.Remove(path);
                }
                callback?.Invoke();
            }

            if (loader == null) Finished();
            else loader.Clear(Finished, force: false);
        }

        /// <summary>
        /// 通过已存在的资源加载器同步卸载。
        /// </summary>
        /// <param name="loader">要卸载的资源加载器。</param>
        /// <param name="unloadAllLoadedObjects"></param>
        public void Unload(ResourcesLoader loader, bool unloadAllLoadedObjects = false)
        {
            if (loader == null) return;
            if (loader.resourcePath != null && resourceLoaders.TryGetValue(loader.resourcePath, out var current) &&
                ReferenceEquals(loader, current))
                Unload(loader.resourcePath, unloadAllLoadedObjects);
            else if (loader.Release() <= 0 && unloadAllLoadedObjects)
                loader.Clear();
        }

        /// <summary>
        /// 通过已加载的资源对象同步卸载。
        /// </summary>
        /// <param name="obj">已加载的资源对象。</param>
        /// <param name="unloadAllLoadedObjects"></param>
        public void Unload(Object obj, bool unloadAllLoadedObjects = false)
        {
            if (obj == null) return;
            List<string> keys = new List<string>();
            foreach (var kv in resourceLoaders)
            {
                // 切片等子资产没有独立的路径引用。命中集合时也要释放所属加载器的一份引用。
                if (kv.Value.FindAsset(obj.GetType()) == obj || kv.Value.GetAllAssetObject().ContainsValue(obj))
                {
                    keys.Add(kv.Key);
                }
            }

            foreach (string key in keys)
            {
                Unload(key, unloadAllLoadedObjects);
            }

            if (keys.Count == 0 && unloadAllLoadedObjects && obj != null && !(obj is GameObject))
            {
                Resources.UnloadAsset(obj);
            }
        }

        /// <summary>
        /// 卸载当前所有零引用资源。
        /// </summary>
        /// <param name="unloadAllLoadedObjects">完全卸载。</param>
        public void UnloadUnused(bool unloadAllLoadedObjects = true)
        {
            UnloadUnusedAsync(unloadAllLoadedObjects);
        }

        /// <summary>
        /// 异步卸载当前所有零引用资源。
        /// </summary>
        /// <param name="unloadAllLoadedObjects">完全卸载。</param>
        /// <param name="callback">卸载完成回调。</param>
        public void UnloadUnusedAsync(
            bool unloadAllLoadedObjects = true,
            AssetBundleLoader.OnUnloadFinished callback = null)
        {
            if (!unloadAllLoadedObjects)
            {
                callback?.Invoke();
                return;
            }

            List<KeyValuePair<string, ResourcesLoader>> unloadTargets = new List<KeyValuePair<string, ResourcesLoader>>();
            foreach (var pair in resourceLoaders)
            {
                if (pair.Value == null || pair.Value.RefCount <= 0)
                {
                    unloadTargets.Add(pair);
                }
            }

            if (unloadTargets.Count == 0)
            {
                callback?.Invoke();
                return;
            }

            int remaining = unloadTargets.Count;
            foreach (var pair in unloadTargets)
            {
                ClearUnused(pair.Key, pair.Value, () =>
                {
                    if (--remaining == 0) callback?.Invoke();
                });
            }
        }

        /// <summary>
        /// 加载所有资源。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <param name="subAssetName">子资产名称。</param>
        /// <param name="loader">ResourcesLoader</param>
        /// <param name="isLoadAll"></param>
        /// <returns>加载的资源对象。</returns>
        public T LoadAll<T>(
            string resourcePath,
            string subAssetName,
            out ResourcesLoader loader,
            bool isLoadAll = false)
            where T : Object
        {
            loader = Acquire(resourcePath);
            Object result = loader.LoadAll(typeof(T), subAssetName, isLoadAll);
            return result as T;
        }

        /// <summary>
        /// 加载所有资源。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <param name="assetType">返回对象的类型筛选器。</param>
        /// <param name="subAssetName">子资产名称。</param>
        /// <param name="loader">ResourcesLoader</param>
        /// <param name="isLoadAll"></param>
        /// <returns>加载的资源对象。</returns>
        public Object LoadAll(
            string resourcePath,
            System.Type assetType,
            string subAssetName,
            out ResourcesLoader loader,
            bool isLoadAll = false)
        {
            loader = Acquire(resourcePath);
            Object result = loader.LoadAll(assetType, subAssetName, isLoadAll);
            return result;
        }

        /// <summary>
        /// 通过相对资源名称获取资源对象列表。
        /// </summary>
        /// <typeparam name="T">Asset对象的目标对象类型。</typeparam>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <param name="subAssetName">子资产名字。</param>
        /// <param name="loader">ResourcesLoader</param>
        /// <returns>加载的资源对象。</returns>
        public T GetAssetObject<T>(string resourcePath, string subAssetName, out ResourcesLoader loader)
            where T : Object
        {
            return GetAssetObject(resourcePath, typeof(T), subAssetName, out loader) as T;
        }

        /// <summary>
        /// 通过相对资源名称获取资源对象列表。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <param name="resourceType">Asset对象的目标对象类型。</param>
        /// <param name="subAssetName">子资产名字。</param>
        /// <param name="loader">ResourcesLoader</param>
        /// <returns>加载的资源对象。</returns>
        public Object GetAssetObject(string resourcePath, System.Type resourceType, string subAssetName, out ResourcesLoader loader)
        {
            if (!string.IsNullOrEmpty(resourcePath) && resourceLoaders.TryGetValue(resourcePath, out var candidate))
            {
                var value = candidate.FindAsset(resourceType, subAssetName);
                if (value != null)
                {
                    loader = candidate;
                    return value;
                }
            }
            loader = null;
            return null;
        }

        public Dictionary<string, TObject> GetAllAssetObject<TObject>(string resourcePath) where TObject : Object
        {
            if (resourceLoaders.TryGetValue(resourcePath, out ResourcesLoader loader))
            {
                return loader.GetAllAssetObject<TObject>();
            }
            return null;
        }
        
        public Dictionary<string, Object> GetAllAssetObject(string resourcePath)
        {
            if (resourceLoaders.TryGetValue(resourcePath, out ResourcesLoader loader))
            {
                return loader.GetAllAssetObject();
            }
            return null;
        }
        
        /// <summary>
        /// 获取所有加载器的加载进度。
        /// 正常值范围从0到1。
        /// 例外情况是如果没有加载器，则返回-1。
        /// </summary>
        /// <returns>加载进度。</returns>
        public float GetLoadProgress()
        {
            float allProgress = 0f;
            int cnt = resourceLoaders.Values.Count;
            if (cnt == 0)
            {
                return -1f;
            }

            foreach (ResourcesLoader loader in resourceLoaders.Values)
            {
                allProgress += loader.LoadProgress;
            }

            float average = allProgress / cnt;
            return average;
        }

        /// <summary>
        /// 获取具有足够名称的加载器的加载进度。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <returns>加载进度。</returns>
        public float GetLoadProgress(string resourcePath)
        {
            if (resourceLoaders.TryGetValue(
                resourcePath,
                out ResourcesLoader loader))
            {
                return loader.LoadProgress;
            }

            return -1f;
        }

        /// <summary>
        /// 查询是否所有资源都已加载。
        /// </summary>
        /// <returns>
        /// 如果所有加载都完成，则返回true，
        /// 否则返回false。
        /// </returns>
        public bool IsLoadFinished()
        {
            bool allLoaderFinished = true;
            foreach (ResourcesLoader loader in resourceLoaders.Values)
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
        /// 查询是否已加载指定的资源。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <returns>
        /// 如果指定的加载完成，则返回true，
        /// 否则返回false。
        /// </returns>
        public bool IsLoadFinished(string resourcePath)
        {
            if (resourceLoaders.TryGetValue(
                resourcePath,
                out ResourcesLoader loader))
            {
                return loader.IsLoadFinished;
            }

            return false;
        }

        private void Clear()
        {
            foreach (var loader in resourceLoaders.Values)
            {
                loader.Clear(null, force: true);
            }

            resourceLoaders.Clear();
        }

        public void OnInit(object createParam)
        {
            
        }

        public void OnUpdate()
        {
            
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
