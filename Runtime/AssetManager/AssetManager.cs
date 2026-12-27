using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace F8Framework.Core
{
    //异步加载完成的回调
    public delegate void OnSceneObject(Scene obj);
    public delegate void OnAssetObject<T>(T obj) where T : Object;
    public delegate void OnAllAssetObject<TObject>(Dictionary<string, TObject> objs) where TObject : Object;
    
    public partial class AssetManager : ModuleSingleton<AssetManager>, IModule
    {
        private AssetBundleManager _assetBundleManager;

        private ResourcesManager _resourcesManager;
        
        public const string DirSuffix = "_Directory";

        // 多个资产可以来自同一个包。每个包只缓存最近的本地根目录，切换热更或分包目录时重新解析。
        private readonly Dictionary<string, (string root, string path)> localBundlePaths =
            new Dictionary<string, (string, string)>();
        
        // 只跟踪尚未完成的场景转换。重复卸载共用一次原生操作和一次资源释放。
        private sealed class SceneTransition
        {
            internal string Name;
            internal SceneLoader Loading;
            internal AsyncOperation Unloading;
            internal bool ReleaseRequested;
            internal bool UnloadAll;
            internal UnloadSceneOptions Options;
            internal AssetBundleLoader.OnUnloadFinished Callbacks;
        }

        private readonly List<SceneTransition> sceneTransitions = new List<SceneTransition>();

        //资产信息
        public struct AssetInfo
        {
            //目标资产类型
            public readonly AssetTypeEnum AssetType;
            
            //AssetName
            public readonly string AssetName;
            
            //直接资产请求路径相对路径，Assets开头的
            public readonly string[] AssetPath;
            
            //直接资产捆绑请求路径（仅适用于资产捆绑类型），完全路径
            public readonly string AssetBundlePath;
            
            //AB名
            public readonly string AbName;
            public AssetInfo(
                AssetTypeEnum assetType = default,
                string assetName = default,
                string[] assetPath = default,
                string assetBundlePathWithoutAb = default,
                string abName = default)
            {
                AssetType = assetType;
                AssetName = assetName;
                AssetPath = assetPath;
                AssetBundlePath = assetBundlePathWithoutAb + abName;
                AbName = abName;
            }

            internal AssetInfo(string name, AssetBundleMap.AssetMapping mapping, string path)
            {
                AssetType = AssetTypeEnum.ASSET_BUNDLE;
                AssetName = name;
                AssetPath = mapping.AssetPath;
                AssetBundlePath = path;
                AbName = mapping.AbName;
            }

        }
             //资产访问标志
            [System.Flags]
            public enum AssetAccessMode : byte
            {
                NONE = 0,
                UNKNOWN = 0b00000001,
                RESOURCE = 0b00000010,
                ASSET_BUNDLE = 0b00000100,
                REMOTE_ASSET_BUNDLE = 0b00001000
            }

            //资产类型
            public enum AssetTypeEnum : byte
            {
                NONE,
                RESOURCE,
                ASSET_BUNDLE
            }
            
            // 是否采用编辑器模式
            private bool _isEditorMode = false;
            public bool IsEditorMode
            {
                get
                {
#if UNITY_EDITOR
                    return _isEditorMode || F8EditorPrefs.GetBool("IsEditorMode", false);
#else
                    return false;
#endif
                }
                set
                {
                    _isEditorMode = value;
                }
            }
            
            
            //如果信息合法，则该值为真
            public bool IsLegal(ref AssetInfo assetInfo)
            {
#if UNITY_EDITOR
                if (IsEditorMode)
                {
                    if (assetInfo.AssetType == AssetTypeEnum.RESOURCE)
                        if (assetInfo.AssetPath != default || SearchAsset(assetInfo.AssetName, AssetAccessMode.RESOURCE) != null)
                        {
                            return true;
                        }
                    
                    if (assetInfo.AssetType == AssetTypeEnum.ASSET_BUNDLE)
                        if ((assetInfo.AssetPath != default && assetInfo.AssetBundlePath != default) || SearchAsset(assetInfo.AssetName, AssetAccessMode.ASSET_BUNDLE) != null)
                        {
                            return true;
                        }
                    
                    return false;
                }
#endif
                if (assetInfo.AssetType == AssetTypeEnum.NONE)
                    return false;

                if (assetInfo.AssetType == AssetTypeEnum.RESOURCE &&
                    assetInfo.AssetPath == default)
                    return false;

                if (assetInfo.AssetType == AssetTypeEnum.ASSET_BUNDLE &&
                    (assetInfo.AssetPath == default || assetInfo.AssetBundlePath == default))
                    return false;

                return true;
            }

            private bool TryResolveAssetPath(ref AssetInfo info, out string path)
            {
                path = null;
                if (!IsLegal(ref info) || info.AssetPath?.Length == 0) return false;
                path = info.AssetPath?[0];
#if UNITY_EDITOR
                if (IsEditorMode) path = GetEditorAssetPath(info, info.AssetName);
#endif
                return !string.IsNullOrEmpty(path);
            }

            /// <summary>
            /// 根据提供的资产路径和访问选项推断资产类型。
            /// </summary>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="accessMode">访问模式。</param>
            /// <returns>资产信息。</returns>
            public AssetInfo GetAssetInfo(string assetName,
                AssetAccessMode accessMode = AssetAccessMode.UNKNOWN)
            {
                if (string.IsNullOrEmpty(assetName)) return default;
                if (F8GamePrefs.GetBool(nameof(F8GameConfig.ForceRemoteAssetBundle)))
                {
                    accessMode = AssetAccessMode.REMOTE_ASSET_BUNDLE;
                }
                
                if ((accessMode & AssetAccessMode.RESOURCE) != 0)
                {
                    bool showTip = !IsEditorMode;
                    
                    return GetAssetInfoFromResource(assetName, showTip);
                }
                else if ((accessMode & AssetAccessMode.ASSET_BUNDLE) != 0)
                {
                    bool showTip = !IsEditorMode;
                    
                    return GetAssetInfoFromAssetBundle(assetName, false, showTip);
                }
                else if ((accessMode & AssetAccessMode.UNKNOWN) != 0)
                {
                    AssetInfo r = GetAssetInfoFromAssetBundle(assetName);
                    if (!IsLegal(ref r))
                    {
                        r = GetAssetInfoFromResource(assetName);
                    }

                    if (IsLegal(ref r))
                    {
                        return r;
                    }
                    else
                    {
                        LogF8.LogError("AssetBundle和Resource都找不到指定资源可用的索引：" + assetName);
                        return new AssetInfo();
                    }
                }
                else if ((accessMode & AssetAccessMode.REMOTE_ASSET_BUNDLE) != 0)
                {
                    AssetInfo r = GetAssetInfoFromAssetBundle(assetName, true);
                    if (!IsLegal(ref r))
                    {
                        r = GetAssetInfoFromResource(assetName);
                    }
                    
                    if (IsLegal(ref r))
                    {
                        return r;
                    }
                    else
                    {
                        LogF8.LogError("AssetBundle找不到指定远程资源可用的索引：" + assetName);
                        return new AssetInfo();
                    }
                }
                return new AssetInfo();
            }

            /// <summary>
            /// 通过资产捆绑加载程序和对象名称获取资产对象。
            /// </summary>
            /// <typeparam name="T">资产对象的目标对象类型。</typeparam>
            /// <param name="assetName">资产对象的路径。</param>
            /// <param name="subAssetName">子资产名称。</param>
            /// <param name="mode">访问模式。</param>
            /// <returns>找到的资产对象。</returns>
            public T GetAssetObject<T>(
                string assetName,
                string subAssetName = null,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN)
                where T : Object
            {
                return GetAssetObject(assetName, typeof(T), subAssetName, mode) as T;
            }

            /// <summary>
            /// 同步加载资源对象。
            /// </summary>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="assetType">目标资产类型。</param>
            /// <param name="subAssetName">子资产名称。</param>
            /// <param name="mode">访问模式。</param>
            /// <returns>加载的资产对象。</returns>
            public Object GetAssetObject(
                string assetName,
                System.Type assetType,
                string subAssetName = null,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                var info = GetAssetInfo(assetName, mode);
                if (!TryResolveAssetPath(ref info, out var path)) return null;
#if UNITY_EDITOR
                if (IsEditorMode)
                {
                    var cached = GetEditorCachedAsset(path, assetType, subAssetName);
                    if (cached != null || info.AssetType == AssetTypeEnum.ASSET_BUNDLE) return cached;
                }
#endif
                if (info.AssetType == AssetTypeEnum.RESOURCE)
                    return ResourcesManager.Instance.GetAssetObject(path, assetType, subAssetName, out _);
                return GetLoadedAssetBundleObject(info, assetType, subAssetName);
            }

            /// <summary>
            /// 同步加载资源对象。
            /// </summary>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="mode">访问模式。</param>
            /// <param name="subAssetName">子资产名称。</param>
            /// <returns>加载的资产对象。</returns>
            public Object GetAssetObject(
                string assetName,
                string subAssetName = null,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return GetAssetObject(assetName, null, subAssetName, mode);
            }

            private Object GetLoadedAssetBundleObject(AssetInfo info, System.Type assetType, string subAssetName = null)
            {
                if (info.AssetPath == null || info.AssetPath.Length <= 0 || info.AssetBundlePath.IsNullOrEmpty())
                {
                    return null;
                }

                string assetPath = info.AssetPath[0];
                Object asset = AssetBundleManager.Instance.GetAssetObject(info.AssetBundlePath, assetPath, assetType, subAssetName, out AssetBundleLoader loader);
                if (asset != null)
                {
                    return asset;
                }

                loader ??= AssetBundleManager.Instance.GetAssetBundleLoader(info.AssetBundlePath);
                if (loader == null ||
                    loader.AssetBundleContent == null ||
                    !loader.IsLoadFinished ||
                    loader.GetDependentNamesLoadFinished() < loader.AddDependentNames())
                {
                    return null;
                }

                loader.Expand(assetPath, assetType, subAssetName);
                return AssetBundleManager.Instance.GetAssetObject(info.AssetBundlePath, assetPath, assetType, subAssetName, out AssetBundleLoader loader2);
            }
            
            /// <summary>
            /// 场景同步加载，注意：场景不会立即加载，而是在下一帧加载。
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="loadSceneParams"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public Scene LoadScene(string assetName, LoadSceneParameters loadSceneParams, AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
#if UNITY_EDITOR
                if (IsEditorMode)
                {
                    AssetInfo info = GetAssetInfo(assetName, mode);
                    if (!IsLegal(ref info))
                        return default;
                    Load(assetName, null, mode);
                    assetName = GetEditorAssetPath(info, assetName);
                    return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(assetName, loadSceneParams);
                }
#endif
                Load(assetName, null, mode);
                return SceneManager.LoadScene(assetName, loadSceneParams);
            }

            public Scene LoadScene(string assetName, LoadSceneMode loadSceneMode = LoadSceneMode.Single, AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return LoadScene(assetName, new LoadSceneParameters(loadSceneMode), mode);
            }

            /// <summary>
            /// 场景异步加载
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="loadSceneParams"></param>
            /// <param name="allowSceneActivation"></param>
            /// <param name="callback"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public SceneLoader LoadSceneAsync(string assetName, LoadSceneParameters loadSceneParams, bool allowSceneActivation = true,
                OnSceneObject callback = null, AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                string path = assetName;
                bool editor = IsEditorMode;
#if UNITY_EDITOR
                if (editor)
                {
                    var info = GetAssetInfo(assetName, mode);
                    if (!TryResolveAssetPath(ref info, out path)) return null;
                    Load(assetName, null, mode);
                }
#endif
                var loader = new SceneLoader(editor);
                loader.LoadAsync(path, loadSceneParams, allowSceneActivation, callback, mode);
                if (loader.IsCompleted || loadSceneParams.loadSceneMode != LoadSceneMode.Additive) return loader;

                var transition = new SceneTransition { Name = assetName, Loading = loader };
                sceneTransitions.Add(transition);
                loader.SetOnCompleted(() =>
                {
                    if (!transition.ReleaseRequested) sceneTransitions.Remove(transition);
                    else if (sceneTransitions.Contains(transition))
                        BeginSceneUnload(transition, loader.SceneObject);
                });
                return loader;
            }
            
            public SceneLoader LoadSceneAsync(string assetName, LoadSceneMode loadSceneMode = LoadSceneMode.Single, bool allowSceneActivation = true,
                OnSceneObject callback = null,AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return LoadSceneAsync(assetName, new LoadSceneParameters(loadSceneMode), allowSceneActivation, callback, mode);
            }

            /// <summary>
            /// 卸载场景，并在场景真正卸载完成后释放对应资源引用。
            /// </summary>
            /// <param name="assetName">场景资源名。</param>
            /// <param name="unloadAllLoadedObjects"></param>
            /// <param name="options">场景卸载选项。</param>
            /// <param name="mode">访问模式。</param>
            /// <param name="callback">卸载完成回调。</param>
            /// <returns>原生卸载句柄。若附加场景仍在加载，先返回 null，请通过回调等待卸载完成。</returns>
            public AsyncOperation UnloadScene(
                string assetName,
                bool unloadAllLoadedObjects = false,
                UnloadSceneOptions options = UnloadSceneOptions.None,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN,
                AssetBundleLoader.OnUnloadFinished callback = null)
            {
                foreach (var pending in sceneTransitions)
                {
                    if (pending.Name != assetName) continue;
                    pending.ReleaseRequested = true;
                    pending.UnloadAll |= unloadAllLoadedObjects;
                    pending.Options |= options;
                    pending.Callbacks += callback;
                    // 暂停激活会阻塞 Unity 的异步队列。放行该附加场景后再按实际句柄卸载。
                    pending.Loading?.AllowSceneActivation();
                    return pending.Unloading;
                }

                var info = GetAssetInfo(assetName, mode);
                if (!TryResolveAssetPath(ref info, out var path))
                {
                    callback?.Invoke();
                    return null;
                }

                Scene scene = SceneManager.GetSceneByPath(path);
                if (!scene.IsValid() || !scene.isLoaded)
                    scene = SceneManager.GetSceneByName(Path.GetFileNameWithoutExtension(path));

                var transition = new SceneTransition
                {
                    Name = assetName, UnloadAll = unloadAllLoadedObjects, Options = options, Callbacks = callback
                };
                sceneTransitions.Add(transition);
                BeginSceneUnload(transition, scene);
                return transition.Unloading;
            }

            private void BeginSceneUnload(SceneTransition transition, Scene scene)
            {
                transition.Loading = null;
                if (scene.IsValid() && scene.isLoaded)
                {
#if UNITY_EDITOR
                    if (IsEditorMode)
                        transition.Unloading = UnityEditor.SceneManagement.EditorSceneManager.UnloadSceneAsync(scene, transition.Options);
                    else
#endif
                        transition.Unloading = SceneManager.UnloadSceneAsync(scene, transition.Options);
                }

                if (transition.Unloading == null) FinishSceneUnload(transition);
                else transition.Unloading.completed += _ => FinishSceneUnload(transition);
            }

            private void FinishSceneUnload(SceneTransition transition)
            {
                if (!sceneTransitions.Remove(transition)) return;
                Unload(transition.Name, transition.UnloadAll);
                if (transition.Callbacks == null) return;
                foreach (AssetBundleLoader.OnUnloadFinished listener in transition.Callbacks.GetInvocationList())
                {
                    try { listener(); }
                    catch (Exception exception) { Debug.LogException(exception); }
                }
            }

            /// <summary>
            /// 异步卸载场景，并在场景真正卸载完成后释放对应资源引用。
            /// </summary>
            /// <param name="assetName">场景资源名。</param>
            /// <param name="unloadAllLoadedObjects"></param>
            /// <param name="options">场景卸载选项。</param>
            /// <param name="mode">访问模式。</param>
            /// <param name="callback">卸载完成回调。</param>
            /// <returns>原生卸载句柄。若附加场景仍在加载，先返回 null，请通过回调等待卸载完成。</returns>
            public AsyncOperation UnloadSceneAsync(
                string assetName,
                bool unloadAllLoadedObjects = false,
                UnloadSceneOptions options = UnloadSceneOptions.None,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN,
                AssetBundleLoader.OnUnloadFinished callback = null)
            {
                return UnloadScene(assetName, unloadAllLoadedObjects, options, mode, callback);
            }

            /// <summary>
            /// 获取所有资产
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public Dictionary<string, TObject> GetAllAssetObject<TObject>(string assetName, AssetAccessMode mode = AssetAccessMode.UNKNOWN) where TObject : Object
            {
                return FilterAssets<TObject>(GetAllAssetObject(assetName, mode));
            }
            
            /// <summary>
            /// 获取所有资产
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public Dictionary<string, Object> GetAllAssetObject(string assetName, AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                var info = GetAssetInfo(assetName, mode);
                if (!TryResolveAssetPath(ref info, out var path)) return null;
                if (info.AssetType == AssetTypeEnum.RESOURCE)
                    return ResourcesManager.Instance.GetAllAssetObject(path);
#if UNITY_EDITOR
                if (IsEditorMode)
                    return TryGetEditorLoader(path, out var editorLoader) ? editorLoader.GetAllAssetObject() : null;
#endif
                return AssetBundleManager.Instance.GetAllAssetObject(info.AssetBundlePath);
            }
            
            /// <summary>
            /// 加载所有资产
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public Dictionary<string, TObject> LoadAll<TObject>(string assetName, AssetAccessMode mode = AssetAccessMode.UNKNOWN) where TObject : Object
            {
                return FilterAssets<TObject>(LoadAll(assetName, mode));
            }

            internal static Dictionary<string, T> FilterAssets<T>(Dictionary<string, Object> assets) where T : Object
            {
                if (assets == null) return null;
                var result = new Dictionary<string, T>();
                foreach (var item in assets)
                    if (item.Value is T value) result[item.Key] = value;
                return result;
            }
            
            /// <summary>
            /// 加载所有资产
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public Dictionary<string, Object> LoadAll(string assetName, AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return LoadCollection(assetName, null, mode, true, out _);
            }

            /// <summary>
            /// 异步加载所有资产
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="callback"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public BaseLoader LoadAllAsync<TObject>(string assetName, OnAllAssetObject<TObject> callback = null, AssetAccessMode mode = AssetAccessMode.UNKNOWN) where TObject : Object
            {
                return LoadAllAsync(assetName, AdaptCollection(callback), mode);
            }

            internal static OnAllAssetObject<Object> AdaptCollection<T>(OnAllAssetObject<T> callback) where T : Object
            {
                if (callback == null) return null;
                return assets => callback(FilterAssets<T>(assets));
            }
            
            /// <summary>
            /// 异步加载所有资产
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="callback"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public BaseLoader LoadAllAsync(string assetName, OnAllAssetObject<Object> callback = null, AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return LoadCollectionAsync(assetName, null, mode, true, callback);
            }

            /// <summary>
            /// 加载子资产
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="subAssetName"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public Dictionary<string, TObject> LoadSub<TObject>(string assetName, string subAssetName = null, AssetAccessMode mode = AssetAccessMode.UNKNOWN) where TObject : Object
            {
                return FilterAssets<TObject>(LoadSub(assetName, subAssetName, mode));
            }

            /// <summary>
            /// 加载子资产
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="subAssetName"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public Dictionary<string, Object> LoadSub(string assetName, string subAssetName = null, AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return LoadCollection(assetName, subAssetName, mode, false, out _);
            }

            internal Dictionary<string, Object> LoadCollection(string assetName, string subAssetName,
                AssetAccessMode mode, bool wholeBundle, out BaseLoader acquired, bool forHandle = false)
            {
                acquired = null;
                var info = GetAssetInfo(assetName, mode);
                if (!TryResolveAssetPath(ref info, out var path)) return null;
                if (info.AssetType == AssetTypeEnum.RESOURCE)
                {
                    var loader = ResourcesManager.Instance.Acquire(path, forHandle);
                    loader.LoadAll(null, subAssetName, true);
                    acquired = loader;
                    return loader.GetAllAssetObject();
                }
#if UNITY_EDITOR
                if (IsEditorMode)
                {
                    var values = AssetDatabaseManager.Instance.ReadAll(path, out var editorLoader, forHandle);
                    acquired = editorLoader;
                    return values;
                }
#endif
                var bundles = AssetBundleManager.Instance;
                var cached = AcquireCollection(bundles, info, wholeBundle, subAssetName, out var existing, forHandle);
                if (cached != null)
                {
                    acquired = existing;
                    return cached;
                }
                var bundle = bundles.LoadGroup(info, null, subAssetName, wholeBundle, !wholeBundle, forHandle);
                acquired = bundle;
                if (bundle?.AssetBundleContent == null) return null;
                return wholeBundle ? bundle.GetAllAssetObject() : bundle.GetSubAssets(path);
            }

            /// <summary>
            /// 异步加载子资产
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="subAssetName"></param>
            /// <param name="callback"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public BaseLoader LoadSubAsync<TObject>(string assetName, string subAssetName = null, OnAllAssetObject<TObject> callback = null, AssetAccessMode mode = AssetAccessMode.UNKNOWN) where TObject : Object
            {
                return LoadSubAsync(assetName, subAssetName, AdaptCollection(callback), mode);
            }

            /// <summary>
            /// 异步加载子资产
            /// </summary>
            /// <param name="assetName"></param>
            /// <param name="subAssetName"></param>
            /// <param name="callback"></param>
            /// <param name="mode"></param>
            /// <returns></returns>
            public BaseLoader LoadSubAsync(string assetName, string subAssetName = null, OnAllAssetObject<Object> callback = null, AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return LoadCollectionAsync(assetName, subAssetName, mode, false, callback);
            }

            private BaseLoader LoadCollectionAsync(string assetName, string subAssetName, AssetAccessMode mode,
                bool wholeBundle, OnAllAssetObject<Object> callback, bool forHandle = false)
            {
                var info = GetAssetInfo(assetName, mode);
                if (!TryResolveAssetPath(ref info, out var path))
                {
                    callback?.Invoke(null);
                    return BaseLoader.Empty;
                }
                if (info.AssetType == AssetTypeEnum.RESOURCE)
                {
                    // Unity Resources 没有异步 LoadAll；保留原有同步返回约定。
                    var loader = ResourcesManager.Instance.Acquire(path, forHandle);
                    loader.LoadAll(null, subAssetName, true);
                    callback?.Invoke(loader.GetAllAssetObject());
                    return loader;
                }
#if UNITY_EDITOR
                if (IsEditorMode)
                {
                    var values = AssetDatabaseManager.Instance.ReadAll(path, out var editorLoader, forHandle);
                    callback?.Invoke(values);
                    return editorLoader;
                }
#endif
                var bundles = AssetBundleManager.Instance;
                var cached = AcquireCollection(bundles, info, wholeBundle, subAssetName, out var existing, forHandle);
                if (cached != null)
                {
                    callback?.Invoke(cached);
                    return existing;
                }
                return RequestCollection(bundles, info, wholeBundle, subAssetName, callback, forHandle);
            }

            private static Dictionary<string, Object> AcquireCollection(AssetBundleManager bundles, AssetInfo info,
                bool wholeBundle, string subAsset, out AssetBundleLoader loader, bool forHandle)
            {
                loader = bundles.GetAssetBundleLoader(info.AssetBundlePath);
                string path = info.AssetPath[0];
                if (loader == null || !loader.HasCollection(path, wholeBundle)) return null;
                if (!string.IsNullOrEmpty(subAsset) && loader.FindAsset(path, null, subAsset) == null) return null;
                if (bundles.Retain(info.AssetBundlePath, forHandle) == 0) return null;
                loader.SelectAsset(loader.FindAsset(path, null, subAsset));
                return wholeBundle ? loader.GetAllAssetObject() : loader.GetSubAssets(path);
            }

            private static AssetBundleLoader RequestCollection(AssetBundleManager bundles, AssetInfo info,
                bool wholeBundle, string subAssetName, OnAllAssetObject<Object> callback, bool forHandle)
            {
                string path = info.AssetPath[0];
                return bundles.LoadGroupAsync(info, null, subAssetName,
                    content =>
                    {
                        var bundle = content == null ? null : bundles.GetAssetBundleLoader(info.AssetBundlePath);
                        callback?.Invoke(wholeBundle ? bundle?.GetAllAssetObject() : bundle?.GetSubAssets(path));
                    }, wholeBundle, !wholeBundle, forHandle);
            }
            
            /// <summary>
            /// 同步加载资源对象。
            /// </summary>
            /// <typeparam name="T">目标资产类型。</typeparam>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="subAssetName">子资产名称。</param>
            /// <param name="mode">访问模式。</param>
            /// <returns>加载的资产对象。</returns>
            public T Load<T>(
                string assetName,
                string subAssetName = null,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN)
                where T : Object
            {
                return Load(assetName, typeof(T), subAssetName, mode) as T;
            }

            /// <summary>
            /// 同步加载资源文件夹。
            /// </summary>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="mode">访问模式。</param>
            public BaseDirLoader LoadDir(
                string assetName,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return LoadDir(assetName, mode, null);
            }

            internal BaseDirLoader LoadDir(string assetName, AssetAccessMode mode, Action<string, BaseLoader> acquired)
            {
                var directory = new BaseDirLoader();
                var info = GetAssetInfo(assetName + DirSuffix, mode);
                if (!IsLegal(ref info) || info.AssetPath == null) return directory;
                foreach (var child in info.AssetPath)
                {
                    if (string.IsNullOrEmpty(child)) continue;
#if UNITY_EDITOR
                    if (IsEditorMode)
                    {
                        var editorLoader = LoadEditorDirectoryEntry(info.AssetType, child, mode);
                        if (editorLoader != null)
                        {
                            directory.Loaders.Add(editorLoader);
                            acquired?.Invoke(child, editorLoader);
                        }
                        continue;
                    }
#endif
                    LoadSingle(GetAssetInfo(child, mode), null, null, out var loader);
                    if (loader != null)
                    {
                        directory.Loaders.Add(loader);
                        acquired?.Invoke(child, loader);
                    }
                }
                return directory;
            }
            
            /// <summary>
            /// 同步加载资源对象。
            /// </summary>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="assetType">目标资产类型。</param>
            /// <param name="subAssetName">子资产名称。</param>
            /// <param name="mode">访问模式。</param>
            /// <returns>加载的资产对象。</returns>
            public Object Load(
                string assetName,
                System.Type assetType,
                string subAssetName = null,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return LoadSingle(GetAssetInfo(assetName, mode), assetType, subAssetName, out _);
            }

            internal Object LoadSingle(AssetInfo info, Type type, string subAssetName, out BaseLoader loader, bool forHandle = false)
            {
                loader = null;
                if (!TryResolveAssetPath(ref info, out var path)) return null;

                if (info.AssetType == AssetTypeEnum.RESOURCE)
                {
                    var resources = ResourcesManager.Instance;
                    var resource = resources.Acquire(path, forHandle);
                    loader = resource;
                    return string.IsNullOrEmpty(subAssetName)
                        ? resource.Load(type)
                        : resource.LoadAll(type, subAssetName);
                }
#if UNITY_EDITOR
                if (IsEditorMode)
                {
                    var value = AssetDatabaseManager.Instance.ReadAsset(path, out var editorLoader, type, subAssetName, forHandle);
                    loader = editorLoader;
                    return type == null || type.IsInstanceOfType(value) ? value : null;
                }
#endif
                var bundles = AssetBundleManager.Instance;
                var cached = TryAcquireCachedAsset(bundles, info, type, subAssetName, out var existing, forHandle);
                if (cached != null)
                {
                    loader = existing;
                    return cached;
                }
                var bundle = bundles.LoadGroup(info, type, subAssetName, forHandle: forHandle);
                loader = bundle;
                return bundle?.AssetBundleContent == null ? null : bundle.FindAsset(path, type, subAssetName);
            }

            /// <summary>
            /// 同步加载资源对象。
            /// </summary>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="subAssetName">子资产名称。</param>
            /// <param name="mode">访问模式。</param>
            /// <returns>加载的资产对象。</returns>
            public Object Load(
                string assetName,
                string subAssetName = null,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return Load(assetName, null, subAssetName, mode);
            }
            
            /// <summary>
            /// 异步加载资产对象。
            /// </summary>
            /// <typeparam name="T">目标资产类型。</typeparam>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="callback">异步加载完成时的回调函数。</param>
            /// <param name="subAssetName">子资产名称。</param>
            /// <param name="mode">访问模式。</param>
            public BaseLoader LoadAsync<T>(
                string assetName,
                OnAssetObject<T> callback = null,
                string subAssetName = null,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN)
                where T : Object
            {
                return LoadAsync(assetName, typeof(T), callback == null ? null : ResourcesLoader.Adapt(callback), subAssetName, mode);
            }

            public IEnumerator LoadAsyncCoroutine<T>(string assetName, string subAssetName = null, AssetAccessMode mode = AssetAccessMode.UNKNOWN) where T : Object
            {
                yield return LoadAsync<T>(assetName, null, subAssetName, mode);
            }

            public IEnumerator LoadAsyncCoroutine(string assetName, System.Type assetType = null, string subAssetName = null, AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                yield return LoadAsync(assetName, assetType, null, subAssetName, mode);
            }

            /// <summary>
            /// 异步加载资产文件夹。
            /// </summary>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="callback">异步加载完成时的回调函数。</param>
            /// <param name="mode">访问模式。</param>
            public BaseDirLoader LoadDirAsync(
                string assetName,
                Action callback = null,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return LoadDirAsync(assetName, callback, mode, null);
            }

            internal BaseDirLoader LoadDirAsync(string assetName, Action callback, AssetAccessMode mode,
                Action<string, BaseLoader> acquired)
            {
                var info = GetAssetInfo(assetName + DirSuffix, mode);
                var directory = new BaseDirLoader();
                if (!IsLegal(ref info) || info.AssetPath == null)
                {
                    callback?.Invoke();
                    return directory;
                }

                // 保留一个登记计数，缓存命中可在 LoadAsync 返回前同步回调。
                int remaining = 1;
                void Finished(Object _)
                {
                    if (--remaining != 0) return;
                    try { callback?.Invoke(); }
                    finally { directory.OnComplete(); }
                }

                foreach (var child in info.AssetPath)
                {
                    if (string.IsNullOrEmpty(child)) continue;
#if UNITY_EDITOR
                    if (IsEditorMode)
                    {
                        var editorLoader = LoadEditorDirectoryEntry(info.AssetType, child, mode);
                        if (editorLoader != null)
                        {
                            directory.Loaders.Add(editorLoader);
                            acquired?.Invoke(child, editorLoader);
                        }
                        continue;
                    }
#endif
                    remaining++;
                    var loader = LoadAsync(child, Finished, mode: mode);
                    directory.Loaders.Add(loader);
                    acquired?.Invoke(child, loader);
                }
                Finished(null);
                return directory;
            }
            
            /// <summary>
            /// 协程加载资产文件夹。
            /// </summary>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="mode">访问模式。</param>
            public IEnumerable LoadDirAsyncCoroutine(string assetName, AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                var info = GetAssetInfo(assetName + DirSuffix, mode);
                if (!IsLegal(ref info) || info.AssetPath == null) yield break;
                foreach (var child in info.AssetPath)
                {
                    if (string.IsNullOrEmpty(child)) continue;
#if UNITY_EDITOR
                    if (IsEditorMode)
                    {
                        var editorLoader = LoadEditorDirectoryEntry(info.AssetType, child, mode);
                        if (editorLoader != null) yield return editorLoader.Asset;
                        continue;
                    }
#endif
                    // 逐项启动，已打开的包仍需读取本项并独立持有依赖。
                    var loader = LoadAsync(child, mode: mode);
                    if (loader is ResourcesLoader resources && resources.LoaderSuccess)
                        yield return resources.ResouceObject;
                    else
                        yield return loader;
                }
            }

            /// <summary>
            /// 异步加载资产对象。
            /// </summary>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="assetType">目标资产类型。</param>
            /// <param name="callback">异步加载完成时的回调函数。</param>
            /// <param name="subAssetName">子资产名称。</param>
            /// <param name="mode">访问模式。</param>
            public BaseLoader LoadAsync(
                string assetName,
                System.Type assetType,
                OnAssetObject<Object> callback = null,
                string subAssetName = null,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return LoadSingleAsync<Object>(GetAssetInfo(assetName, mode), assetType, subAssetName, callback, null);
            }

            // 缓存命中直接写入句柄。只有需要等待原生读取时才为句柄创建回调委托。
            private BaseLoader LoadSingleAsync<T>(AssetInfo info, Type assetType, string subAssetName,
                OnAssetObject<Object> callback, AssetHandle<T> handle) where T : Object
            {
                void Complete(Object value)
                {
                    if (handle != null) handle.CompleteAsset(value);
                    else callback?.Invoke(value);
                }

                if (!TryResolveAssetPath(ref info, out var path))
                {
                    Complete(null);
                    return BaseLoader.Empty;
                }

#if UNITY_EDITOR
                if (IsEditorMode && info.AssetType == AssetTypeEnum.ASSET_BUNDLE)
                {
                    var value = AssetDatabaseManager.Instance.ReadAsset(path, out var editorLoader,
                        assetType, subAssetName, handle != null);
                    Complete(assetType == null || assetType.IsInstanceOfType(value) ? value : null);
                    return editorLoader;
                }
#endif
                if (info.AssetType == AssetTypeEnum.RESOURCE)
                {
                    var resource = ResourcesManager.Instance.Acquire(path, handle != null);
                    if (!string.IsNullOrEmpty(subAssetName))
                        Complete(resource.LoadAll(assetType, subAssetName));
                    else if (handle == null)
                        resource.LoadAsync(assetType, callback);
                    else
                    {
                        var result = resource.FindAsset(assetType);
                        if (result != null) handle.CompleteAsset(result);
                        else resource.BeginRead(assetType, handle.CompleteAsset);
                    }
                    return resource;
                }

                var bundles = AssetBundleManager.Instance;
                var cached = TryAcquireCachedAsset(bundles, info, assetType, subAssetName, out var existing, handle != null);
                if (cached != null)
                {
                    Complete(cached);
                    return existing;
                }

                if (handle != null) callback = handle.CompleteAsset;
                return RequestBundleAsset(bundles, info, assetType, subAssetName, callback, handle != null);
            }
            
            /// <summary>
            /// 异步加载资产对象。
            /// </summary>
            /// <param name="assetName">资产路径字符串。</param>
            /// <param name="callback">异步加载完成时的回调函数。</param>
            /// <param name="subAssetName">子资产名称。</param>
            /// <param name="mode">访问模式。</param>
            public BaseLoader LoadAsync(
                string assetName,
                OnAssetObject<Object> callback = null,
                string subAssetName = null,
                AssetAccessMode mode = AssetAccessMode.UNKNOWN)
            {
                return LoadAsync(assetName, null, callback, subAssetName, mode);
            }

            private static Object TryAcquireCachedAsset(AssetBundleManager bundles, AssetInfo info, Type type,
                string subAssetName, out AssetBundleLoader loader, bool forHandle)
            {
                var value = bundles.GetAssetObject(info.AssetBundlePath, info.AssetPath[0], type, subAssetName, out loader);
                if (value == null || loader.AssetBundleContent == null || bundles.Retain(info.AssetBundlePath, forHandle) == 0)
                    return null;
                loader.SelectAsset(value);
                return value;
            }

            private static AssetBundleLoader RequestBundleAsset(AssetBundleManager bundles, AssetInfo info,
                Type type, string subAssetName, OnAssetObject<Object> callback, bool forHandle)
            {
                // 将冷加载的回调封装留在此处，缓存命中时无需创建闭包。
                string path = info.AssetPath[0];
                return bundles.LoadGroupAsync(info, type, subAssetName, bundle =>
                {
                    callback?.Invoke(bundle == null ? null :
                        bundles.GetAssetObject(info.AssetBundlePath, path, type, subAssetName, out _));
                }, false, false, forHandle);
            }

            private AssetInfo GetAssetInfoFromResource(string assetName, bool showTip = false)
            {
                if (ResourceMap.Mappings.TryGetValue(assetName, out string[] value))
                {
                    return new AssetInfo(AssetTypeEnum.RESOURCE, assetName, value, default, default);
                }

                if (showTip)
                {
                    LogF8.LogError("Resource找不到指定资源可用的索引：" + assetName);
                }
                return new AssetInfo(AssetTypeEnum.RESOURCE, assetName);
            }
            
            private AssetInfo GetAssetInfoFromAssetBundle(string assetName, bool remote = false, bool showTip = false)
            {
                if (AssetBundleMap.Mappings.TryGetValue(assetName, out var mapping) && mapping != null)
                {
                    if (remote || F8GamePrefs.GetBool(nameof(F8GameConfig.ForceRemoteAssetBundle)))
                        return new AssetInfo(assetName, mapping, AssetBundleManager.GetRemoteAssetBundleCompletePath() + mapping.AbName);

                    string root = AssetBundleManager.GetAssetBundlePathWithoutAb(assetName);
                    string name = mapping.AbName;
                    if (string.IsNullOrEmpty(name)) return new AssetInfo(assetName, mapping, root);
                    if (!localBundlePaths.TryGetValue(name, out var entry) || entry.root != root)
                    {
                        entry = (root, root + name);
                        localBundlePaths[name] = entry;
                    }
                    return new AssetInfo(assetName, mapping, entry.path);
                }

                if (showTip)
                {
                    LogF8.LogError("AssetBundle找不到指定资源可用的索引：" + assetName);
                }
                return new AssetInfo(AssetTypeEnum.ASSET_BUNDLE, assetName);
            }
            
            /// <summary>
            /// 通过资源名称同步卸载。
            /// </summary>
            /// <param name="assetName">资源名称。</param>
            /// <param name="unloadAllLoadedObjects">完全卸载。</param>
            public void Unload(string assetName, bool unloadAllLoadedObjects = false)
            {
                ReleaseAsset(assetName, unloadAllLoadedObjects, false, null);
            }

            /// <summary>
            /// 通过资源名称异步卸载。
            /// </summary>
            /// <param name="assetName">资源名称。</param>
            /// <param name="unloadAllLoadedObjects">
            /// 完全卸载。
            /// </param>
            /// <param name="callback">异步卸载完成时的回调函数。</param>
            public void UnloadAsync(string assetName, bool unloadAllLoadedObjects = false, AssetBundleLoader.OnUnloadFinished callback = null)
            {
                ReleaseAsset(assetName, unloadAllLoadedObjects, true, callback);
            }

            private void ReleaseAsset(string assetName, bool unloadAll, bool asyncUnload, AssetBundleLoader.OnUnloadFinished callback)
            {
                if (string.IsNullOrEmpty(assetName))
                {
                    callback?.Invoke();
                    return;
                }

                string resource = ResourceMap.Mappings.TryGetValue(assetName, out var paths) &&
                                  paths != null && paths.Length > 0 ? paths[0] : null;
                string local = null, remote = null;
#if UNITY_EDITOR
                if (IsEditorMode)
                {
                    string editorPath = SearchAsset(assetName);
                    if (!string.IsNullOrEmpty(editorPath))
                        AssetDatabaseManager.Instance.Unload(editorPath);
                    resource ??= SearchAsset(assetName, AssetAccessMode.RESOURCE);
                }
                else
#endif
                if (AssetBundleMap.Mappings.ContainsKey(assetName))
                {
                    var first = GetAssetInfoFromAssetBundle(assetName);
                    var second = GetAssetInfoFromAssetBundle(assetName, true);
                    if (IsLegal(ref first)) local = first.AssetBundlePath;
                    if (IsLegal(ref second) && second.AssetBundlePath != local) remote = second.AssetBundlePath;
                }

                bool hasLocal = !string.IsNullOrEmpty(local);
                bool hasRemote = !string.IsNullOrEmpty(remote);
                bool hasResource = !string.IsNullOrEmpty(resource);
                if (!asyncUnload)
                {
                    if (hasLocal) AssetBundleManager.Instance.Unload(local, unloadAll);
                    if (hasRemote) AssetBundleManager.Instance.Unload(remote, unloadAll);
                    if (hasResource) ResourcesManager.Instance.Unload(resource, unloadAll);
                    return;
                }

                int count = (hasLocal ? 1 : 0) + (hasRemote ? 1 : 0) + (hasResource ? 1 : 0);
                if (count == 0)
                {
                    callback?.Invoke();
                    return;
                }
                // 先算出总数，再发起可能同步完成的请求。只有跨多个来源时才需要汇合回调。
                var finished = count == 1 || callback == null ? callback : WhenAllReleased(count, callback);
                if (hasLocal) AssetBundleManager.Instance.UnloadAsync(local, unloadAll, finished);
                if (hasRemote) AssetBundleManager.Instance.UnloadAsync(remote, unloadAll, finished);
                if (hasResource) ResourcesManager.Instance.UnloadAsync(resource, unloadAll, finished);
            }

            private static AssetBundleLoader.OnUnloadFinished WhenAllReleased(int remaining, AssetBundleLoader.OnUnloadFinished callback)
            {
                return () =>
                {
                    if (--remaining == 0) callback();
                };
            }

            /// <summary>
            /// 卸载当前所有零引用资源。
            /// </summary>
            /// <param name="unloadAllLoadedObjects">完全卸载。</param>
            public void UnloadUnused(bool unloadAllLoadedObjects = true)
            {
#if UNITY_EDITOR
                if (IsEditorMode)
                {
                    ResourcesManager.Instance.UnloadUnused(unloadAllLoadedObjects);
                    Resources.UnloadUnusedAssets();
                    return;
                }
#endif
                AssetBundleManager.Instance.UnloadUnused(unloadAllLoadedObjects);
                ResourcesManager.Instance.UnloadUnused(unloadAllLoadedObjects);
                Resources.UnloadUnusedAssets();
            }

            /// <summary>
            /// 异步卸载当前所有零引用资源。
            /// </summary>
            /// <param name="unloadAllLoadedObjects">完全卸载。</param>
            /// <param name="callback">异步卸载完成时的回调函数。</param>
            public void UnloadUnusedAsync(bool unloadAllLoadedObjects = true, AssetBundleLoader.OnUnloadFinished callback = null)
            {
                void Collect()
                {
                    AsyncOperation op = Resources.UnloadUnusedAssets();
                    if (op != null) op.completed += _ => callback?.Invoke();
                    else callback?.Invoke();
                }

                void ReleaseResources() => ResourcesManager.Instance.UnloadUnusedAsync(unloadAllLoadedObjects, Collect);
#if UNITY_EDITOR
                if (IsEditorMode)
                {
                    ReleaseResources();
                    return;
                }
#endif
                AssetBundleManager.Instance.UnloadUnusedAsync(unloadAllLoadedObjects, ReleaseResources);
            }

            /// <summary>
            /// 通过资源名称获取加载器的加载进度。
            /// 正常值范围从 0 到 1。
            /// 但如果没有加载器，则返回 -1。
            /// </summary>
            /// <param name="assetName">资源名称。</param>
            /// <returns>加载进度。</returns>
            public float GetLoadProgress(string assetName)
            {
#if UNITY_EDITOR
                if (IsEditorMode)
                {
                    return 1f;
                }
#endif
                float progress = 2.1f;

                string assetBundlePath = "";
                string assetBundlePathRemote = "";
                
                AssetInfo ab = GetAssetInfoFromAssetBundle(assetName);
                if (IsLegal(ref ab))
                {
                    assetBundlePath = ab.AssetBundlePath;
                }

                AssetInfo abRemote = GetAssetInfoFromAssetBundle(assetName, true);
                if (IsLegal(ref abRemote))
                {
                    assetBundlePathRemote = abRemote.AssetBundlePath;
                }

                AssetInfo res = GetAssetInfoFromResource(assetName);
                if (IsLegal(ref res) && res.AssetPath?.Length > 0 && !string.IsNullOrEmpty(res.AssetPath[0]))
                {
                    float resProgress = ResourcesManager.Instance.GetLoadProgress(res.AssetPath[0]);
                    if (resProgress > -1f)
                    {
                        progress = Mathf.Min(progress, resProgress);
                    }
                }
                
                float bundleProgress = AssetBundleManager.Instance.GetLoadProgress(assetBundlePath);
                if (bundleProgress > -1f)
                {
                    progress = Mathf.Min(progress, bundleProgress);
                }
                
                float bundleProgressRemote = AssetBundleManager.Instance.GetLoadProgress(assetBundlePathRemote);
                if (bundleProgressRemote > -1f)
                {
                    progress = Mathf.Min(progress, bundleProgressRemote);
                }

                if (progress >= 2f)
                {
                    progress = 0f;
                }

                return progress;
            }
            
            /// <summary>
            /// 获取所有加载器的加载进度。
            /// 正常值范围从 0 到 1。
            /// 但如果没有加载器，则返回 -1。
            /// </summary>
            /// <returns>加载进度。</returns>
            public float GetLoadProgress()
            {
#if UNITY_EDITOR
                if (IsEditorMode)
                {
                    return 1f;
                }
#endif
                float progress = 2.1f;
                float abProgress = AssetBundleManager.Instance.GetLoadProgress();
                if (abProgress > -1f)
                {
                    progress = Mathf.Min(progress, abProgress);
                }
                float resProgress = ResourcesManager.Instance.GetLoadProgress();
                if (resProgress > -1f)
                {
                    progress = Mathf.Min(progress, resProgress);
                }
                if (progress >= 2f)
                {
                    progress = 0f;
                }
                return progress;
            }
            
#if UNITY_EDITOR
            private List<string> searchDirs = new List<string>();
            private List<string> resourcesDirs = new List<string>();
            private List<string> assetBundlesDirs = new List<string>();
            private Dictionary<string, string> findAssetPaths = new Dictionary<string, string>();
            private Dictionary<string, string> resourcesFindAssetPaths = new Dictionary<string, string>();
            private Dictionary<string, string> assetBundlesFindAssetPaths = new Dictionary<string, string>();

            private string GetEditorAssetPath(AssetInfo info, string assetName)
            {
                return info.AssetPath == null ? SearchAsset(assetName) : info.AssetPath[0];
            }

            private EditorLoader LoadEditorDirectoryEntry(AssetTypeEnum source, string name, AssetAccessMode mode)
            {
                var access = source == AssetTypeEnum.RESOURCE ? AssetAccessMode.RESOURCE : AssetAccessMode.ASSET_BUNDLE;
                var path = GetEditorDirAssetPath(GetAssetInfo(name, mode), name, access);
                if (string.IsNullOrEmpty(path)) return null;
                AssetDatabaseManager.Instance.EditorLoadAsset<Object>(path, null, out var loader);
                return loader;
            }

            private string GetEditorDirAssetPath(AssetInfo info, string assetName, AssetAccessMode accessMode)
            {
                if (info.AssetPath != null && info.AssetPath.Length > 0)
                {
                    return info.AssetPath[0];
                }

                return SearchAsset(assetName, accessMode);
            }

            private bool TryGetEditorLoader(string assetPath, out EditorLoader loader)
            {
                loader = null;
                if (assetPath.IsNullOrEmpty())
                {
                    return false;
                }

                if (!AssetDatabaseManager.Instance.GetEditorLoaders().TryGetValue(assetPath, out loader))
                {
                    return false;
                }

                return loader != null && loader.LoaderSuccess;
            }

            private Object GetEditorCachedAsset(string assetPath, System.Type assetType, string subAssetName = null)
            {
                if (!TryGetEditorLoader(assetPath, out EditorLoader loader))
                {
                    return null;
                }

                if (subAssetName.IsNullOrEmpty())
                {
                    if (loader.Asset == null)
                    {
                        return null;
                    }

                    return assetType == null || assetType.IsInstanceOfType(loader.Asset) ? loader.Asset : null;
                }

                if (loader.AllAsset != null && loader.AllAsset.TryGetValue(subAssetName, out Object obj))
                {
                    return assetType == null || assetType.IsInstanceOfType(obj) ? obj : null;
                }

                return null;
            }

            private string SearchAsset(string assetName, AssetAccessMode accessMode = AssetAccessMode.UNKNOWN)
            {
                // 缓存路径
                if (accessMode == AssetAccessMode.UNKNOWN)
                {
                    if (findAssetPaths.TryGetValue(assetName, out string value))
                    {
                        return value;
                    }
                }
                else if (accessMode == AssetAccessMode.RESOURCE)
                {
                    if (resourcesFindAssetPaths.TryGetValue(assetName, out string value))
                    {
                        return value;
                    }
                }
                else if (accessMode == AssetAccessMode.ASSET_BUNDLE)
                {
                    if (assetBundlesFindAssetPaths.TryGetValue(assetName, out string value))
                    {
                        return value;
                    }
                }
                
                if (searchDirs.Count <= 0)
                {
                    // 获取项目中的所有文件夹路径
                    string[] allFolders = UnityEditor.AssetDatabase.GetAllAssetPaths();
                    foreach (string folderPath in allFolders)
                    {
                        if (System.IO.Directory.Exists(folderPath) && folderPath.Contains("/Resources"))
                        {
                            searchDirs.Add(folderPath);
                            resourcesDirs.Add(folderPath);
                        }
                    }
                    searchDirs.Add(System.IO.Path.Combine(URLSetting.AssetBundlesPath));
                    assetBundlesDirs.Add(System.IO.Path.Combine(URLSetting.AssetBundlesPath));
                }
                
                // 查找指定资源
                string[] dirs = null;
                if (accessMode == AssetAccessMode.UNKNOWN)
                {
                    dirs = searchDirs.ToArray();
                }
                else if (accessMode == AssetAccessMode.RESOURCE)
                {
                    dirs = resourcesDirs.ToArray();
                }
                else if (accessMode == AssetAccessMode.ASSET_BUNDLE)
                {
                    dirs = assetBundlesDirs.ToArray();
                }
                
                string[] guids = UnityEditor.AssetDatabase.FindAssets(assetName.Contains('/') ? Path.GetFileNameWithoutExtension(assetName) : assetName, dirs);
                foreach (string guid in guids)
                {
                    // 将 GUID 转换为路径
                    string assetPath = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                    bool isMatch = (assetName.Contains('/') && assetPath.Contains(assetName)) ||
                                   Path.GetFileNameWithoutExtension(assetPath) == assetName;

                    if (isMatch)
                    {
                        assetPath = assetPath.ToLower();
                        if (accessMode == AssetAccessMode.UNKNOWN)
                        {
                            findAssetPaths[assetName] = assetPath;
                        }
                        else if (accessMode == AssetAccessMode.RESOURCE)
                        {
                            resourcesFindAssetPaths[assetName] = assetPath;
                        }
                        else if (accessMode == AssetAccessMode.ASSET_BUNDLE)
                        {
                            assetBundlesFindAssetPaths[assetName] = assetPath;
                        }
                        
                        return assetPath;
                    }
                }
                return null;
            }
#endif
        
            public void OnInit(object createParam)
            {
                LogF8.Log($"读取默认AssetBundle资产配置，来源：Resources/{nameof(AssetBundleMap)}");
                AssetBundleMap.Mappings = Util.LitJson.ToObject<Dictionary<string, AssetBundleMap.AssetMapping>>(F8JsonEncryption.ReadJsonFromTextAsset(Resources.Load<TextAsset>(nameof(AssetBundleMap))));
                LogF8.Log($"读取默认Resources资产配置，来源：Resources/{nameof(ResourceMap)}");
                ResourceMap.Mappings = Util.LitJson.ToObject<Dictionary<string, string[]>>(F8JsonEncryption.ReadJsonFromTextAsset(Resources.Load<TextAsset>(nameof(ResourceMap))));
                _assetBundleManager = ModuleCenter.CreateModule<AssetBundleManager>();
                _resourcesManager = ModuleCenter.CreateModule<ResourcesManager>();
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
                ReleaseHandles();
                sceneTransitions.Clear();
                localBundlePaths.Clear();
                _assetBundleManager = null;
                _resourcesManager = null;
                AssetBundleMap.Mappings.Clear();
                ResourceMap.Mappings.Clear();

                if (ModuleCenter.Contains<AssetBundleManager>())
                {
                    ModuleCenter.DestroyModule<AssetBundleManager>();
                }

                if (ModuleCenter.Contains<ResourcesManager>())
                {
                    ModuleCenter.DestroyModule<ResourcesManager>();
                }

                base.Destroy();
            }
    }
}
