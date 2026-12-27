using System;
using System.Collections.Generic;
using Object = UnityEngine.Object;

namespace F8Framework.Core
{
    public partial class AssetManager
    {
        private readonly HashSet<IDisposable> activeHandles = new HashSet<IDisposable>();
        private bool handlesClosed;

        /// <summary>同步加载单个资产或指定子资产，返回独立持有的结果。</summary>
        public AssetHandle<T> LoadHandle<T>(string assetName, string subAssetName = null,
            AssetAccessMode mode = AssetAccessMode.UNKNOWN) where T : Object
        {
            return LoadSingleHandle<T>(assetName, typeof(T), subAssetName, mode, false, null);
        }

        public AssetHandle<Object> LoadHandle(string assetName, Type assetType, string subAssetName = null,
            AssetAccessMode mode = AssetAccessMode.UNKNOWN)
        {
            return LoadSingleHandle<Object>(assetName, assetType, subAssetName, mode, false, null);
        }

        /// <summary>异步加载单个资产或指定子资产。可直接 await 或 yield return 返回的句柄。</summary>
        public AssetHandle<T> LoadHandleAsync<T>(string assetName, Action<AssetHandle<T>> callback = null,
            string subAssetName = null, AssetAccessMode mode = AssetAccessMode.UNKNOWN) where T : Object
        {
            return LoadSingleHandle(assetName, typeof(T), subAssetName, mode, true, callback);
        }

        public AssetHandle<Object> LoadHandleAsync(string assetName, Type assetType,
            Action<AssetHandle<Object>> callback = null, string subAssetName = null,
            AssetAccessMode mode = AssetAccessMode.UNKNOWN)
        {
            return LoadSingleHandle(assetName, assetType, subAssetName, mode, true, callback);
        }

        private AssetHandle<T> LoadSingleHandle<T>(string assetName, Type type, string subAssetName,
            AssetAccessMode mode, bool asyncLoad, Action<AssetHandle<T>> callback) where T : Object
        {
            var handle = new AssetHandle<T>(assetName, subAssetName, type);
            if (handlesClosed) return handle.Reject("资源模块已关闭", callback);
            if (type != typeof(T) && (type == null || !typeof(Object).IsAssignableFrom(type)))
                return handle.Reject($"无效的资源类型 {type}", callback);

            var info = GetAssetInfo(assetName, mode);
            BaseLoader loader;
            if (asyncLoad) loader = LoadSingleAsync(info, type, subAssetName, null, handle);
            else handle.CompleteAsset(LoadSingle(info, type, subAssetName, out loader, forHandle: true));
            return handle.Bind(this, loader, callback);
        }

        /// <summary>加载整包，结果集合独立于加载器的共享缓存。</summary>
        public AssetHandle<Dictionary<string, T>> LoadAllHandle<T>(string assetName,
            AssetAccessMode mode = AssetAccessMode.UNKNOWN) where T : Object
        {
            return LoadCollectionHandle<T>(assetName, true, false, mode, null);
        }

        public AssetHandle<Dictionary<string, T>> LoadAllHandleAsync<T>(string assetName,
            Action<AssetHandle<Dictionary<string, T>>> callback = null,
            AssetAccessMode mode = AssetAccessMode.UNKNOWN) where T : Object
        {
            return LoadCollectionHandle(assetName, true, true, mode, callback);
        }

        /// <summary>加载同一个源文件的全部子资产。按名称选择单个子资产请使用 LoadHandle。</summary>
        public AssetHandle<Dictionary<string, T>> LoadSubHandle<T>(string assetName,
            AssetAccessMode mode = AssetAccessMode.UNKNOWN) where T : Object
        {
            return LoadCollectionHandle<T>(assetName, false, false, mode, null);
        }

        public AssetHandle<Dictionary<string, T>> LoadSubHandleAsync<T>(string assetName,
            Action<AssetHandle<Dictionary<string, T>>> callback = null,
            AssetAccessMode mode = AssetAccessMode.UNKNOWN) where T : Object
        {
            return LoadCollectionHandle(assetName, false, true, mode, callback);
        }

        private AssetHandle<Dictionary<string, T>> LoadCollectionHandle<T>(string assetName, bool wholeBundle,
            bool asyncLoad, AssetAccessMode mode, Action<AssetHandle<Dictionary<string, T>>> callback) where T : Object
        {
            var handle = new AssetHandle<Dictionary<string, T>>(assetName, null, typeof(T));
            if (handlesClosed) return handle.Reject("资源模块已关闭", callback);
            void Complete(Dictionary<string, Object> values)
            {
                if (handle.IsReleased) return;
                var result = FilterAssets<T>(values);
                handle.Complete(result, result != null && result.Count > 0);
            }

            BaseLoader loader;
            if (asyncLoad) loader = LoadCollectionAsync(assetName, null, mode, wholeBundle, Complete, forHandle: true);
            else Complete(LoadCollection(assetName, null, mode, wholeBundle, out loader, forHandle: true));
            return handle.Bind(this, loader, callback);
        }

        internal void RegisterHandle(IDisposable handle, BaseLoader loader)
        {
            // 引用在获取时已保护，早于旧卸载回调。编辑器直读使用独立加载器。
            if (loader is ResourcesLoader) _resourcesManager ??= ResourcesManager.Instance;
            else if (loader is AssetBundleLoader) _assetBundleManager ??= AssetBundleManager.Instance;
            activeHandles.Add(handle);
        }

        internal void ReturnHandle(IDisposable handle, BaseLoader loader, bool unloadAll)
        {
            if (!activeHandles.Remove(handle)) return;
            // 只归还实际加载器的引用。不能重新查索引，期间可能已切换包地址、来源或清单。
            if (loader is ResourcesLoader resource)
            {
                resource.HandleReferences--;
                if (ReferenceEquals(_resourcesManager.GetResourceLoader(resource.resourcePath), resource))
                    _resourcesManager.Unload(resource, unloadAll);
            }
            else if (loader is AssetBundleLoader bundle)
            {
                bundle.HandleReferences--;
                if (ReferenceEquals(_assetBundleManager.GetAssetBundleLoader(bundle.AssetBundlePath), bundle))
                    _assetBundleManager.Unload(bundle, unloadAll);
            }
        }

        private void ReleaseHandles()
        {
            handlesClosed = true;
            if (activeHandles.Count == 0) return;
            // 完成通知允许回调中释放其他句柄。
            foreach (var handle in new List<IDisposable>(activeHandles)) handle.Dispose();
        }
    }
}
