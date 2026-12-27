using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace F8Framework.Core
{
    public sealed class AssetLoadTracker
    {
        // 每次获取都有各自的释放状态。加载器可能共享，但关闭旧界面不能取消新界面的回调。
        private sealed class Lease
        {
            public BaseLoader Loader;
            public bool Released;
            public bool UnloadAll;
        }

        private readonly Dictionary<string, List<Lease>> references = new Dictionary<string, List<Lease>>();
        private int generation;

        public T Load<T>(string assetName, string subAssetName = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
            where T : Object
        {
            return Load(assetName, typeof(T), subAssetName, mode) as T;
        }

        public Object Load(string assetName, string subAssetName = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
        {
            return Load(assetName, null, subAssetName, mode);
        }

        public Object Load(string assetName, Type assetType, string subAssetName = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
        {
            var manager = AssetManager.Instance;
            var result = manager.LoadSingle(manager.GetAssetInfo(assetName, mode), assetType, subAssetName, out var loader);
            if (loader != null)
            {
                if (result != null) Retain(assetName, loader);
                else ReleaseLoader(loader, true);
            }
            return result;
        }

        public Dictionary<string, TObject> LoadAll<TObject>(string assetName,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
            where TObject : Object
        {
            return AssetManager.FilterAssets<TObject>(LoadAll(assetName, mode));
        }

        public Dictionary<string, Object> LoadAll(string assetName,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
        {
            return LoadCollection(assetName, null, mode, true);
        }

        public Dictionary<string, TObject> LoadSub<TObject>(string assetName, string subAssetName = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
            where TObject : Object
        {
            return AssetManager.FilterAssets<TObject>(LoadSub(assetName, subAssetName, mode));
        }

        public Dictionary<string, Object> LoadSub(string assetName, string subAssetName = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
        {
            return LoadCollection(assetName, subAssetName, mode, false);
        }

        private Dictionary<string, Object> LoadCollection(string assetName, string subAssetName,
            AssetManager.AssetAccessMode mode, bool wholeBundle)
        {
            var values = AssetManager.Instance.LoadCollection(assetName, subAssetName, mode, wholeBundle, out var loader);
            if (loader != null)
            {
                if (values != null) Retain(assetName, loader);
                else ReleaseLoader(loader, true);
            }
            return values;
        }

        public BaseDirLoader LoadDir(string assetName,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
        {
            return AssetManager.Instance.LoadDir(assetName, mode, Retain);
        }

        public BaseLoader LoadAsync<T>(string assetName, OnAssetObject<T> callback = null,
            string subAssetName = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
            where T : Object
        {
            return LoadAsync(assetName, typeof(T), callback == null ? null : ResourcesLoader.Adapt(callback), subAssetName, mode);
        }

        public BaseLoader LoadAsync(string assetName, OnAssetObject<Object> callback = null,
            string subAssetName = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
        {
            return LoadAsync(assetName, null, callback, subAssetName, mode);
        }

        public BaseLoader LoadAsync(string assetName, Type assetType, OnAssetObject<Object> callback = null,
            string subAssetName = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
        {
            var lease = Begin(assetName);
            Object result = null;
            bool immediate = false;
            void Complete(Object value)
            {
                if (lease.Loader == null)
                {
                    result = value;
                    immediate = true;
                    return;
                }
                if (Accept(assetName, lease, value != null)) callback?.Invoke(value);
            }
            var loader = AssetManager.Instance.LoadAsync(assetName, assetType, Complete, subAssetName, mode);
            Bind(lease, loader);
            if (immediate) Complete(result);
            return loader;
        }

        public BaseLoader LoadAllAsync<TObject>(string assetName, OnAllAssetObject<TObject> callback = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
            where TObject : Object
        {
            return LoadAllAsync(assetName, AssetManager.AdaptCollection(callback), mode);
        }

        public BaseLoader LoadAllAsync(string assetName, OnAllAssetObject<Object> callback = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
        {
            return LoadCollectionAsync(assetName, null, callback, mode, true);
        }

        public BaseLoader LoadSubAsync<TObject>(string assetName, string subAssetName = null,
            OnAllAssetObject<TObject> callback = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
            where TObject : Object
        {
            return LoadSubAsync(assetName, subAssetName, AssetManager.AdaptCollection(callback), mode);
        }

        public BaseLoader LoadSubAsync(string assetName, string subAssetName = null,
            OnAllAssetObject<Object> callback = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
        {
            return LoadCollectionAsync(assetName, subAssetName, callback, mode, false);
        }

        private BaseLoader LoadCollectionAsync(string assetName, string subAssetName,
            OnAllAssetObject<Object> callback, AssetManager.AssetAccessMode mode, bool wholeBundle)
        {
            var lease = Begin(assetName);
            Dictionary<string, Object> result = null;
            bool immediate = false;
            void Complete(Dictionary<string, Object> values)
            {
                if (lease.Loader == null)
                {
                    result = values;
                    immediate = true;
                    return;
                }
                if (Accept(assetName, lease, values != null)) callback?.Invoke(values);
            }
            var manager = AssetManager.Instance;
            var loader = wholeBundle ? manager.LoadAllAsync(assetName, Complete, mode)
                : manager.LoadSubAsync(assetName, subAssetName, Complete, mode);
            Bind(lease, loader);
            if (immediate) Complete(result);
            return loader;
        }

        public BaseDirLoader LoadDirAsync(string assetName, Action callback = null,
            AssetManager.AssetAccessMode mode = AssetManager.AssetAccessMode.UNKNOWN)
        {
            int current = generation;
            return AssetManager.Instance.LoadDirAsync(assetName, () =>
            {
                if (current == generation) callback?.Invoke();
            }, mode, Retain);
        }

        public void Release(string assetName, bool unloadAllLoadedObjects = false)
        {
            if (string.IsNullOrEmpty(assetName) || !references.TryGetValue(assetName, out var list)) return;
            var lease = list[list.Count - 1];
            list.RemoveAt(list.Count - 1);
            if (list.Count == 0) references.Remove(assetName);
            Close(lease, unloadAllLoadedObjects);
        }

        public void ReleaseAll(bool unloadAllLoadedObjects = false)
        {
            generation++;
            if (references.Count == 0) return;
            var snapshot = new List<List<Lease>>(references.Values);
            references.Clear();
            foreach (var list in snapshot)
                foreach (var lease in list)
                    Close(lease, unloadAllLoadedObjects);
        }

        private Lease Begin(string name)
        {
            var lease = new Lease();
            if (string.IsNullOrEmpty(name)) return lease;
            if (!references.TryGetValue(name, out var list))
                references.Add(name, list = new List<Lease>(1));
            list.Add(lease);
            return lease;
        }

        private void Retain(string name, BaseLoader loader)
        {
            Begin(name).Loader = loader;
        }

        // 缓存命中时也先绑定加载器，确保用户在回调中关闭界面或抛出异常时能释放本次引用。
        private static void Bind(Lease lease, BaseLoader loader)
        {
            lease.Loader = loader;
            if (lease.Released) ReleaseLoader(loader, lease.UnloadAll);
        }

        private bool Accept(string name, Lease lease, bool valid)
        {
            if (lease.Released) return false;
            if (!valid)
            {
                if (!string.IsNullOrEmpty(name) && references.TryGetValue(name, out var list))
                {
                    list.Remove(lease);
                    if (list.Count == 0) references.Remove(name);
                }
                Close(lease, true);
            }
            return true;
        }

        private static void Close(Lease lease, bool unloadAll)
        {
            if (lease.Released) return;
            lease.Released = true;
            lease.UnloadAll = unloadAll;
            if (lease.Loader != null) ReleaseLoader(lease.Loader, unloadAll);
        }

        private static void ReleaseLoader(BaseLoader loader, bool unloadAll)
        {
            if (!ModuleCenter.Contains<AssetManager>()) return;
            // 使用获得时的实际加载器，避免同名的 Resources、本地包和远程包被一起释放。
            if (loader is ResourcesLoader resource) ResourcesManager.Instance.Unload(resource, unloadAll);
            else if (loader is AssetBundleLoader bundle) AssetBundleManager.Instance.Unload(bundle, unloadAll);
#if UNITY_EDITOR
            else if (loader is EditorLoader editor) editor.Reset();
#endif
        }
    }
}
