#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using Object = UnityEngine.Object;

namespace F8Framework.Core
{
    public class AssetDatabaseManager : Singleton<AssetDatabaseManager>
    {
        private Dictionary<string, EditorLoader> editorLoaders = new Dictionary<string, EditorLoader>();
        
        public Dictionary<string, EditorLoader> GetEditorLoaders()
        {
            return editorLoaders;
        }

        private void EditorLoaderPool(string assetPath, out EditorLoader loader)
        {
            if (editorLoaders.TryGetValue(assetPath, out var editorLoader))
            {
                loader = editorLoader;
                loader.Reset();
            }
            else
            {
                loader = new EditorLoader(null, new Dictionary<string, Object>());
                editorLoaders.Add(assetPath, loader);
            }
        }

        public T EditorLoadAsset<T>(string assetPath, string subAssetName, out EditorLoader loader) where T : Object
        {
            return EditorLoadAsset(assetPath, out loader, typeof(T), subAssetName) as T;
        }

        public Object EditorLoadAsset(string assetPath, out EditorLoader loader, System.Type assetType = null, string subAssetName = null)
        {
            return ReadAsset(assetPath, out loader, assetType, subAssetName, false);
        }

        internal Object ReadAsset(string assetPath, out EditorLoader loader, System.Type assetType,
            string subAssetName, bool isolated)
        {
            if (subAssetName.IsNullOrEmpty())
            {
                if (isolated) loader = new EditorLoader();
                else EditorLoaderPool(assetPath, out loader);
                loader.Asset = UnityEditor.AssetDatabase.LoadAssetAtPath(assetPath, assetType ?? typeof(Object));
                loader.AssetDatabaseLoadSuccess();
            }
            else
            {
                ReadAll(assetPath, out loader, isolated, subAssetName);
            }
            return loader.Asset;
        }

        public Dictionary<string, Object> EditorLoadAllAsset(string assetPath, out EditorLoader loader)
        {
            return ReadAll(assetPath, out loader, false);
        }

        internal Dictionary<string, Object> ReadAll(string assetPath, out EditorLoader loader,
            bool isolated, string subAssetName = null)
        {
            // 编辑器缓存只有一个可变的默认结果。独立句柄不能改写旧调用者的缓存。
            if (isolated) loader = new EditorLoader(null, new Dictionary<string, Object>());
            else EditorLoaderPool(assetPath, out loader);
            foreach (var obj in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                if (obj == null) continue;
                loader.AllAsset.TryAdd(obj.name, obj);
                if (obj.name == subAssetName) loader.Asset = obj;
            }
            loader.AssetDatabaseLoadSuccess();
            return loader.AllAsset;
        }

        public void Unload(string assetPath)
        {
            if (editorLoaders.TryGetValue(assetPath, out EditorLoader loader))
            {
                loader.Reset();
            }
        }
    }
}
#endif
