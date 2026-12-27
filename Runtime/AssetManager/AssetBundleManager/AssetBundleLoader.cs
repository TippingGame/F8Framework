using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace F8Framework.Core
{
    /// <summary>
    /// 资产捆绑加载程序。
    /// 管理资产的加载、扩展和卸载行为。
    /// </summary>
    public class AssetBundleLoader : BaseLoader
    {
        private string assetBundlePath = "";
        public string abName = "";
        private Hash128 hash128;
        private readonly string keyword = URLSetting.AssetBundlesName + "/" + URLSetting.GetPlatformName() + "/";
        public List<string> assetPaths = new List<string>();
        private AssetBundle assetBundleContent;
        private Object assetObject;
        private readonly Dictionary<string, Object> assetObjects = new Dictionary<string, Object>();
        // 名称索引仅供旧接口枚举。查找子资源必须同时限定源文件，避免不同图集的同名切片互相覆盖。
        private readonly HashSet<string> fullyExpanded = new HashSet<string>();
        private readonly Dictionary<string, Dictionary<string, Object>> subAssets = new Dictionary<string, Dictionary<string, Object>>();
        private readonly Dictionary<(string path, System.Type type), Object> typedAssets = new Dictionary<(string, System.Type), Object>();
        private BundleStream bundleStream;

        public LoaderType loadType;
        public LoaderType unloadType;

        public LoaderState assetBundleLoadState = LoaderState.NONE;
        private LoaderState assetBundleExpandState = LoaderState.NONE;
        public LoaderState assetBundleUnloadState = LoaderState.NONE;

        private AssetBundleCreateRequest assetBundleLoadRequest;
        private DownloadRequest assetBundleDownloadRequest;
        private AsyncOperation assetBundleUnloadRequest;
        private int expandCount = 0;
        private bool unloadPending;
        private bool reloadQueued;
        private bool pendingUnloadAllLoadedObjects;
        private bool clearAfterUnload;
        private int assetLoadRequestCount;
        private int groupLoadCount;
        private int pendingExpansions;
        private readonly HashSet<(string path, System.Type type, bool withSubAssets)> expanding =
            new HashSet<(string, System.Type, bool)>();

        internal System.Action<AssetBundleLoader> ScheduleUpdate;
        internal string LoadError { get; private set; }
        internal bool NeedsUpdate => assetBundleLoadState == LoaderState.WORKING || IsUnloading;
        internal bool HasParents => parentBundleRefCounts.Count != 0;

        internal bool IsUnloading => assetBundleUnloadState == LoaderState.WORKING;

        internal void BeginGroupLoad() => groupLoadCount++;

        internal void EndGroupLoad()
        {
            groupLoadCount--;
            ProcessPendingUnload();
        }

        private event OnLoadFinished onLoadFinishedImpl;
        private event OnExpandFinished onExpandFinishedImpl;
        private event OnUnloadFinished onUnloadFinishedImpl;

        public List<string> parentBundleNames = new List<string>();
        private readonly Dictionary<string, int> parentBundleRefCounts = new Dictionary<string, int>();

        public Dictionary<string, bool> dependentNames = new Dictionary<string, bool>();
        
        public override bool LoaderSuccess => assetBundleLoadState == LoaderState.FINISHED && assetBundleExpandState == LoaderState.FINISHED;
        
        public override float Progress => LoadProgress;
        
        /// <summary>
        /// 异步资产捆绑包加载完成的回调。
        /// </summary>
        /// <param name="ab">已加载资产捆绑包。</param>
        public delegate void OnLoadFinished(AssetBundle ab);

        /// <summary>
        /// 异步扩展完成的回调。
        /// </summary>
        public delegate void OnExpandFinished();

        /// <summary>
        /// 异步扩展完成的回调。
        /// </summary>
        public delegate void OnUnloadFinished();

        /// <summary>
        /// 加载程序的状态枚举。
        /// </summary>
        public enum LoaderState : byte
        {
            NONE,
            WORKING,
            FINISHED
        }

        public enum LoaderType : byte
        {
            NONE,
            LOCAL_SYNC,
            LOCAL_ASYNC,
            REMOTE_ASYNC
        }

        /// <summary>
        /// 初始化加载程序。
        /// 派生类型的初始化行为可以通过重写来实现。
        /// </summary>
        /// <param name="assetBundlePath">资产捆绑包的路径。</param>
        public virtual void Init(string assetBundlePath)
        {
            Clear(true);
            released = false;
            this.assetBundlePath = assetBundlePath;
            this.abName = GetSubPath(this.assetBundlePath);
            this.hash128 = AssetBundleManager.Instance.GetAssetBundleHash(this.abName);
        }
        
        public override T GetAssetObject<T>(string subAssetName = null)
        {
            if (this.assetBundleContent != null &&
                this.IsLoadFinished &&
                this.IsExpandFinished)
            {
                if (subAssetName.IsNullOrEmpty())
                {
                    return assetObject as T;
                }
                else
                {
                    if (TryGetAsset(subAssetName, out Object subAsset))
                    {
                        return subAsset as T;
                    }
                }
            }
            return null;
        }
        
        public override Object GetAssetObject(string subAssetName = null)
        {
            if (this.assetBundleContent != null &&
                this.IsLoadFinished &&
                this.IsExpandFinished)
            {
                if (subAssetName.IsNullOrEmpty())
                {
                    return assetObject;
                }
                else
                {
                    if (TryGetAsset(subAssetName, out Object subAsset))
                    {
                        return subAsset;
                    }
                }
            }
            return null;
        }
        
        /// <summary>
        /// 获取最近加载的单个资产对象。
        /// </summary>
        /// <returns></returns>
        public Object GetAssetObject()
        {
            return assetObject;
        }
        
        /// <summary>
        /// 获取所有已加载的资产对象。
        /// </summary>
        /// <returns></returns>
        public override Dictionary<string, TObject> GetAllAssetObject<TObject>()
        {
            Dictionary<string, TObject> allAsset = new Dictionary<string, TObject>();
            foreach (var item in assetObjects)
            {
                if (item.Value is TObject value)
                {
                    allAsset[item.Key] = value;
                }
            }
            return allAsset;
        }
        
        /// <summary>
        /// 获取所有已加载的资产对象。
        /// </summary>
        /// <returns></returns>
        public override Dictionary<string, Object> GetAllAssetObject()
        {
            return assetObjects;
        }
        
        /// <summary>
        /// 同步加载资产。
        /// </summary>
        /// <returns>已加载资产捆绑包。</returns>
        public virtual AssetBundle Load()
        {
            if (IsUnloading) return null;
            ClearUnloadData();
            if (assetBundleLoadState == LoaderState.FINISHED &&
                assetBundleContent == null)
                assetBundleLoadState = LoaderState.NONE;

            if (assetBundleLoadState == LoaderState.FINISHED)
                return assetBundleContent;

            if (assetBundleLoadState == LoaderState.WORKING && assetBundleLoadRequest != null)
            {
                // 同步请求只等待已经创建的本地请求，避免重复打开同一包或破坏共享依赖。
                assetBundleContent = assetBundleLoadRequest.assetBundle;
                GetAssetPaths();
                assetBundleLoadState = LoaderState.FINISHED;
                NotifyBundleLoaded();
                return assetBundleContent;
            }

            loadType = LoaderType.LOCAL_SYNC;
#if UNITY_WEBGL
            LogF8.LogError("WebGL平台下请勿同步加载，已经帮你转为异步了：" + assetBundlePath);
            LoadAsync();
#else
            if (FileTools.IsLegalHTTPURI(assetBundlePath))
            {
                LogF8.LogError("加载远程资产请勿同步加载，已经帮你转为异步了：" + assetBundlePath);
                LoadAsync();
            }
            else
            {
                assetBundleContent = AssetBundleManager.GetLoadFromAssetBundle(assetBundlePath, ref bundleStream);
                GetAssetPaths();
                assetBundleLoadState = LoaderState.FINISHED;
                NotifyBundleLoaded();
            }
#endif
            return assetBundleContent;
        }

        /// <summary>
        /// 异步加载资产。
        /// </summary>
        /// <param name="callback">异步加载完成的回调。</param>
        public virtual void LoadAsync(OnLoadFinished callback = null)
        {
            if (IsUnloading)
            {
                // Unity 原生卸载开始后不可取消，同路径重载必须排在其完成之后。
                // 新请求已在等待，不能将上一次释放的完成状态暴露给 await 或协程。
                released = false;
                assetBundleExpandState = LoaderState.NONE;
                reloadQueued = true;
                onUnloadFinishedImpl += () =>
                {
                    reloadQueued = false;
                    LoadAsync(callback);
                };
                return;
            }
            ClearUnloadData();
            if (assetBundleLoadState == LoaderState.FINISHED &&
                assetBundleContent == null)
                assetBundleLoadState = LoaderState.NONE;

            onLoadFinished += callback;

            if (assetBundleLoadState == LoaderState.NONE)
            {
                assetBundleLoadState = LoaderState.WORKING;
                ScheduleUpdate?.Invoke(this);
                if (FileTools.IsLegalHTTPURI(assetBundlePath))
                {
                    loadType = LoaderType.REMOTE_ASYNC;
                    
                    int offsetValue = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleOffset));
                    int xorKey = F8GamePrefs.GetInt(nameof(F8GameConfig.AssetBundleXorKey));
                    assetBundleDownloadRequest = new DownloadRequest(assetBundlePath, hash128, 0U,
                        xorKey != 0 || offsetValue != 0 ?
                        DownloadRequest.DownloadType.FILE :
                        DownloadRequest.DownloadType.ASSET_BUNDLE);
                    
                    if (assetBundleDownloadRequest == null)
                    {
                        assetBundleLoadState = LoaderState.FINISHED;
                        string errMsg = $"找不到远程资产捆绑包 {assetBundlePath} ，请检查";
                        LogF8.LogError(errMsg);
                        NotifyBundleLoaded();
                    }
                }
                else
                {
                    loadType = LoaderType.LOCAL_ASYNC;

                    assetBundleLoadRequest = AssetBundleManager.GetLoadFromAsyncAssetBundle(assetBundlePath, ref bundleStream);
                    
                    if (assetBundleLoadRequest == null)
                    {
                        assetBundleLoadState = LoaderState.FINISHED;
                        string errMsg = $"找不到本地资产捆绑包 {assetBundlePath} ，请检查";
                        LogF8.LogError(errMsg);
                        NotifyBundleLoaded();
                    }
                }
            }
        }
        
        internal void FailExpansion(string reason, OnExpandFinished finished)
        {
            LoadError = reason;
            assetBundleExpandState = LoaderState.NONE;
            released = true;
            var waiters = TakeCompletionCallbacks();
            try { finished(); }
            finally { InvokeCompletionCallbacks(waiters); }
        }

        private void NotifyBundleLoaded()
        {
            OnLoadFinished callbacks = onLoadFinishedImpl;
            onLoadFinishedImpl = null;
            if (callbacks != null)
            {
                foreach (OnLoadFinished callback in callbacks.GetInvocationList())
                {
                    try { callback(assetBundleContent); }
                    catch (System.Exception exception) { Debug.LogException(exception); }
                }
            }
            ProcessPendingUnload();
        }

        /// <summary>
        /// 同步扩展资产。
        /// 对于Unity中无法扩展的流场景资产包类型，
        /// 此扩展函数将忽略它，并直接将其标记为已展开。
        /// </summary>
        public virtual void Expand(string assetPath, System.Type assetType = null, string subAssetName = null, bool isLoadAll = false, bool isSubAsset = false)
        {
            if (assetBundleContent == null || IsUnloading) return;
            if (!isLoadAll && !isSubAsset && TrySelectCachedAsset(assetPath, assetType, subAssetName)) return;

            if (isLoadAll)
            {
                // 批量读取也要保留路径，不能把整包返回的第一个对象当作每条路径的主对象。
                foreach (var path in assetPaths)
                {
                    if (assetType == null && fullyExpanded.Contains(path)) continue;
                    LoadAssetObject(path, path == assetPath ? assetType : null, subAssetName, false, true);
                }
            }
            else if (assetPaths.Contains(assetPath))
            {
                LoadAssetObject(assetPath, assetType, subAssetName, false, isSubAsset);
            }

            // 同步命中不能代替同包内其他正在执行的异步请求。
            if (pendingExpansions == 0)
            {
                expandCount = assetPaths.Count;
                assetBundleExpandState = LoaderState.FINISHED;
            }
        }

        /// <summary>
        /// 异步展开资产。
        /// 对于无法在Unity中展开的流场景资产束类型，
        /// 此扩展函数将忽略它，并直接将其标记为已扩展。
        /// </summary>
        public virtual void ExpandAsync(string assetPath, System.Type assetType = null, string subAssetName = null, OnExpandFinished callback = null, bool isLoadAll = false, bool isSubAsset = false)
        {
            bool cached = !isLoadAll && !isSubAsset && TrySelectCachedAsset(assetPath, assetType, subAssetName);
            onExpandFinishedImpl += callback;
            if (pendingExpansions == 0) expandCount = 0;
            assetBundleExpandState = LoaderState.WORKING;
            // 保留一次登记计数，避免空包或同步结束的场景包提前派发回调。
            pendingExpansions++;
            try
            {
                // Unload(false) 后重新打开包时，缓存命中也必须通知等待包加载的协程和 await。
                if (cached || assetBundleContent == null || assetBundleContent.isStreamedSceneAssetBundle) return;
                if (isLoadAll)
                {
                    foreach (string path in assetPaths)
                    {
                        if (assetType == null && fullyExpanded.Contains(path)) continue;
                        RequestExpansion(path, path == assetPath ? assetType : null, subAssetName, true);
                    }
                }
                else if (assetPaths.Contains(assetPath))
                {
                    RequestExpansion(assetPath, assetType, subAssetName, isSubAsset);
                }
            }
            finally
            {
                CompleteExpansion();
            }
        }

        internal void SelectAsset(Object asset) => assetObject = asset;

        private bool TrySelectCachedAsset(string path, System.Type type, string subAsset)
        {
            if (!IsExpandFinished || string.IsNullOrEmpty(path)) return false;
            var asset = FindAsset(path, type, subAsset);
            if (asset == null) return false;
            assetObject = asset;
            return true;
        }

        internal Object FindAsset(string path, System.Type type, string subAsset)
        {
            if (string.IsNullOrEmpty(path)) return null;
            Object value;
            if (!string.IsNullOrEmpty(subAsset))
            {
                if (!subAssets.TryGetValue(path, out var entries) || !entries.TryGetValue(subAsset, out value))
                    return null;
            }
            else if (type == null || !typedAssets.TryGetValue((path, type), out value) || value == null)
            {
                if (!assetObjects.TryGetValue(path, out value)) return null;
            }
            return value != null && (type == null || type.IsInstanceOfType(value)) ? value : null;
        }

        internal bool HasCollection(string path, bool wholeBundle)
        {
            if (assetBundleContent == null || IsUnloading || !IsExpandFinished) return false;
            if (!wholeBundle) return fullyExpanded.Contains(path);
            return assetPaths.Count > 0 && fullyExpanded.Count == assetPaths.Count;
        }

        internal Dictionary<string, Object> GetSubAssets(string path)
        {
            return subAssets.TryGetValue(path, out var entries) ? entries : null;
        }

        private Object IndexAssets(string path, System.Type type, string subAsset, Object primary, Object[] objects)
        {
            if (objects != null)
            {
                if (type == null && objects.Length > 0) fullyExpanded.Add(path);
                if (!subAssets.TryGetValue(path, out var entries))
                    subAssets.Add(path, entries = new Dictionary<string, Object>());
                foreach (var item in objects)
                {
                    if (item == null) continue;
                    string name = item.name;
                    entries[name] = item;
                    assetObjects[name] = item;
                }
            }
            // 未指定类型的 WithSubAssets 也返回主对象，按名称选择之前先保留主路径。
            if (primary != null && (type == null || string.IsNullOrEmpty(subAsset)))
            {
                if (type != null) typedAssets[(path, type)] = primary;
                if (type == null || !assetObjects.TryGetValue(path, out var cached) || cached == null)
                    assetObjects[path] = primary;
            }
            return string.IsNullOrEmpty(subAsset) ? primary : FindAsset(path, type, subAsset);
        }

        private void RequestExpansion(string path, System.Type type, string subAsset, bool withSubAssets)
        {
            // 一次 WithSubAssets 请求会返回该类型的所有切片，同文件的不同切片共用请求。
            if (!expanding.Add((path, type, withSubAssets || !string.IsNullOrEmpty(subAsset)))) return;
            pendingExpansions++;
            LoadAssetObjectAsync(path, type, subAsset, FinishExpansion, false, withSubAssets);
        }

        /// <summary>
        /// 同步卸载资产。
        /// </summary>
        /// <param name="unloadAllLoadedObjects">
        /// 如果设置为true，则目标所依赖的所有资产也将被卸载，
        /// 否则将仅卸载目标资产。
        /// </param>
        public virtual void Unload(bool unloadAllLoadedObjects = false)
        {
            if (IsUnloading)
            {
                if (reloadQueued) onUnloadFinishedImpl += () => Unload(unloadAllLoadedObjects);
                return;
            }
            if (IsLoadInProgress)
            {
                QueuePendingUnload(unloadAllLoadedObjects);
                return;
            }

            if (assetBundleContent == null)
                return;
            
            unloadType = LoaderType.LOCAL_SYNC;
            assetBundleContent.Unload(unloadAllLoadedObjects);
            bundleStream?.Close();
            if (unloadAllLoadedObjects)
            {
                ClearLoadedData();
            }
            assetBundleUnloadState = LoaderState.FINISHED;
        }

        /// <summary>
        /// 异步卸载资产。
        /// </summary>
        /// <param name="unloadAllLoadedObjects">
        /// 如果设置为true，则目标所依赖的所有资产也将被卸载，
        /// 否则将仅卸载目标资产。
        /// </param>
        /// <param name="callback">异步卸载完成的回调。</param>
        public virtual void UnloadAsync(bool unloadAllLoadedObjects = false, OnUnloadFinished callback = null)
        {
            // 已排队的重载先启动，后续释放才能关联到新请求的完成通知。
            if (IsUnloading && reloadQueued)
            {
                onUnloadFinishedImpl += () => UnloadAsync(unloadAllLoadedObjects, callback);
                return;
            }
            if (callback != null)
            {
                if (assetBundleUnloadState == LoaderState.FINISHED && !unloadPending)
                {
                    callback();
                    return;
                }
                onUnloadFinishedImpl += callback;
            }

            if (IsUnloading) return;
            if (IsLoadInProgress)
            {
                QueuePendingUnload(unloadAllLoadedObjects);
                return;
            }

            if (assetBundleContent == null)
            {
                assetBundleUnloadState = LoaderState.FINISHED;
                CompleteUnloadCallbacks();
                return;
            }

            BeginUnloadAsync(unloadAllLoadedObjects);
        }

        private void QueuePendingUnload(bool unloadAllLoadedObjects)
        {
            unloadPending = true;
            pendingUnloadAllLoadedObjects |= unloadAllLoadedObjects;
        }

        private void ProcessPendingUnload()
        {
            if (!unloadPending || IsLoadInProgress)
                return;

            bool unloadAllLoadedObjects = pendingUnloadAllLoadedObjects;
            unloadPending = false;
            pendingUnloadAllLoadedObjects = false;

            if (assetBundleContent == null)
            {
                assetBundleUnloadState = LoaderState.FINISHED;
                CompleteUnloadCallbacks();
                return;
            }

            BeginUnloadAsync(unloadAllLoadedObjects);
        }

        private void BeginUnloadAsync(bool unloadAllLoadedObjects)
        {
            if (assetBundleUnloadState == LoaderState.WORKING)
                return;
            
            assetBundleUnloadState = LoaderState.WORKING;
            unloadType = LoaderType.LOCAL_ASYNC;
            assetBundleUnloadRequest = assetBundleContent.UnloadAsync(unloadAllLoadedObjects);
            ScheduleUpdate?.Invoke(this);
            if (unloadAllLoadedObjects)
            {
                ClearLoadedData();
            }

            if (clearAfterUnload && assetBundleUnloadRequest != null)
                assetBundleUnloadRequest.completed += _ => OnUpdate();

            if (assetBundleUnloadRequest == null)
            {
                assetBundleUnloadState = LoaderState.FINISHED;
                CompleteUnloadCallbacks();
            }
        }

        private void CompleteUnloadCallbacks()
        {
            OnUnloadFinished callbacks = onUnloadFinishedImpl;
            onUnloadFinishedImpl = null;
            try
            {
                if (callbacks != null)
                {
                    foreach (OnUnloadFinished callback in callbacks.GetInvocationList())
                    {
                        try { callback(); }
                        catch (System.Exception exception) { Debug.LogException(exception); }
                    }
                }
            }
            finally
            {
                if (clearAfterUnload)
                {
                    clearAfterUnload = false;
                    Clear(true);
                }
            }
        }
        
        /// <summary>
        /// 尝试获取资产对象。
        /// </summary>
        /// <param name="assetPath">assetPath名。（小写）</param>
        /// <param name="obj">资产对象。</param>
        /// <returns></returns>
        public bool TryGetAsset(string assetPath, out Object obj)
        {
            if (assetObjects.TryGetValue(assetPath, out var o))
            {
                obj = o;
                return true;
            }
            obj = null;
            return false;
        }

        /// <summary>
        /// 按资源对象名称加载资源对象。
        /// </summary>
        /// <param name="assetPath">资源对象的路径。</param>
        /// <param name="assetType">资产对象的目标对象类型。</param>
        /// <param name="subAssetName">子资产名称。</param>
        /// <param name="isLoadAll"></param>
        /// <param name="isSubAsset"></param>
        /// <returns>找到资产对象。</returns>
        public Object LoadAssetObject(string assetPath, System.Type assetType, string subAssetName = null, bool isLoadAll = false, bool isSubAsset = false)
        {
            if (assetBundleContent == null || assetBundleUnloadState == LoaderState.WORKING)
            {
                LogF8.LogError("无法加载资源，AssetBundle已被卸载，或正在被卸载");
                return null;
            }
            // 流化场景资产包不需要扩展，
            if (assetBundleContent.isStreamedSceneAssetBundle)
                return null;

            Object o;
            if (isLoadAll)
            {
                var objects = assetType == null ? assetBundleContent.LoadAllAssets() : assetBundleContent.LoadAllAssets(assetType);
                o = null;
                foreach (var item in objects)
                {
                    if (item == null) continue;
                    assetObjects[item.name] = item;
                    if (string.IsNullOrEmpty(subAssetName) ? o == null : item.name == subAssetName) o = item;
                }
            }
            else if (isSubAsset || !string.IsNullOrEmpty(subAssetName))
            {
                var objects = assetType == null ? assetBundleContent.LoadAssetWithSubAssets(assetPath)
                    : assetBundleContent.LoadAssetWithSubAssets(assetPath, assetType);
                o = IndexAssets(assetPath, assetType, subAssetName, objects.Length > 0 ? objects[0] : null, objects);
            }
            else
            {
                var value = assetType == null ? assetBundleContent.LoadAsset(assetPath)
                    : assetBundleContent.LoadAsset(assetPath, assetType);
                o = IndexAssets(assetPath, assetType, null, value, null);
            }
            assetObject = o;
            
            if (o == null)
            {
                LogF8.LogError(subAssetName.IsNullOrEmpty() ?
                    $"加载资产对象失败，请检查类型：{assetType}，路径：{assetPath}":
                    $"加载资产对象失败，请检查类型：{assetType}，路径：{assetPath}，子资产名称：{subAssetName}");
                return o;
            }
            if (assetType == null || assetType.IsAssignableFrom(o.GetType()))
            {
                return o;
            }

            return null;
        }

        /// <summary>
        /// 通过资产捆绑路径异步加载。
        /// </summary>
        /// <param name="assetPath">资源对象的路径。</param>
        /// <param name="assetType">资产对象的目标对象类型。</param>
        /// <param name="subAssetName">子资产名称。</param>
        /// <param name="callback">异步加载完成的回调。</param>
        /// <param name="isLoadAll"></param>
        /// <param name="isSubAsset"></param>
        public void LoadAssetObjectAsync(string assetPath,
            System.Type assetType,
            string subAssetName = null,
            OnAssetObject<Object> callback = null,
            bool isLoadAll = false,
            bool isSubAsset = false)
        {
            if (assetBundleContent == null || assetBundleUnloadState == LoaderState.WORKING)
            {
                LogF8.LogError("无法加载资源，AssetBundle已被卸载，或正在被卸载");
                End();
                return;
            }
            // 流化场景资产包不需要扩展，
            if (assetBundleContent.isStreamedSceneAssetBundle)
            {
                End();
                return;
            }

            bool withSubAssets = isSubAsset || !string.IsNullOrEmpty(subAssetName);
            var type = assetType ?? typeof(Object);
            AssetBundleRequest rq = isLoadAll ? assetBundleContent.LoadAllAssetsAsync(type)
                : withSubAssets ? assetBundleContent.LoadAssetWithSubAssetsAsync(assetPath, type)
                : assetBundleContent.LoadAssetAsync(assetPath, type);

            assetLoadRequestCount++;
            rq.completed +=
                ao => {
                    try
                    {
                        Object o = rq.asset;
                        if (isLoadAll)
                        {
                            if (!string.IsNullOrEmpty(subAssetName)) o = null;
                            foreach (var item in rq.allAssets)
                            {
                                if (item == null) continue;
                                assetObjects[item.name] = item;
                                if (string.IsNullOrEmpty(subAssetName) ? o == null : item.name == subAssetName) o = item;
                            }
                        }
                        else
                        {
                            // 单资源读取无需生成 allAssets 数组。
                            var objects = withSubAssets ? rq.allAssets : null;
                            if (objects != null && objects.Length > 0) o = objects[0];
                            o = IndexAssets(assetPath, assetType, subAssetName, o, objects);
                            if (!withSubAssets && o != null) assetObjects[o.name] = o;
                        }

                        if (o == null)
                        {
                            LogF8.LogError(subAssetName.IsNullOrEmpty() ?
                                $"加载资产对象失败，请检查类型：{assetType}，路径：{assetPath}":
                                $"加载资产对象失败，请检查类型：{assetType}，路径：{assetPath}，子资产名称：{subAssetName}");
                            End();
                        }
                        else
                        {
                            End(assetType == null || assetType.IsInstanceOfType(o) ? o : null);
                        }
                    }
                    finally
                    {
                        assetLoadRequestCount--;
                        ProcessPendingUnload();
                    }
                };

            void End(Object o = null)
            {
                assetObject = o;
                if (callback != null)
                    callback(o);
            }
        }
        
        /// <summary>
        /// 派生类型的更新行为可以通过重写来实现。
        /// </summary>
        public virtual void OnUpdate()
        {
            if (assetBundleLoadState == LoaderState.WORKING)
            {
                switch (loadType)
                {
                    case LoaderType.LOCAL_ASYNC:
                        if (assetBundleLoadRequest != null)
                        {
                            if (assetBundleLoadRequest.isDone)
                            {
                                if (!assetBundleLoadRequest.assetBundle)
                                {
                                    assetBundleLoadState = LoaderState.FINISHED;
                                    string errMsg = $"无法加载本地资产捆绑包 {assetBundlePath} ";
                                    LogF8.LogError(errMsg);
                                }
                                else
                                {
                                    assetBundleContent = assetBundleLoadRequest.assetBundle;
                                    GetAssetPaths();
                                    assetBundleLoadState = LoaderState.FINISHED;
                                }
                            }
                        }
                        break;
                    case LoaderType.REMOTE_ASYNC:
                        if (assetBundleDownloadRequest != null && assetBundleDownloadRequest.IsFinishedAssetBundleLoadRequest)
                        {
                            var download = assetBundleDownloadRequest;
                            assetBundleDownloadRequest = null;
                            try
                            {
                                assetBundleContent = download.DownloadedAssetBundle;
                                if (assetBundleContent != null) GetAssetPaths();
                                else
                                {
                                    LoadError = $"无法加载远程资产捆绑包 {assetBundlePath}，{download.DownloadError ?? "未取得有效资源包"}";
                                    if (!clearAfterUnload) LogF8.LogError(LoadError);
                                }
                                assetBundleLoadState = LoaderState.FINISHED;
                            }
                            finally { download.Dispose(); }
                        }
                        break;
                }

                if (assetBundleLoadState == LoaderState.FINISHED)
                    NotifyBundleLoaded();
            }

            if (assetBundleUnloadState == LoaderState.WORKING)
            {
                switch (unloadType)
                {
                    case LoaderType.LOCAL_ASYNC:
                        if (assetBundleUnloadRequest != null)
                        {
                            if (assetBundleUnloadRequest.isDone)
                            {
                                assetBundleUnloadState = LoaderState.FINISHED;
                            }
                        }
                        break;
                }

                if (assetBundleUnloadState == LoaderState.FINISHED)
                {
                    bundleStream?.Close();
                    CompleteUnloadCallbacks();
                }
            }

            ProcessPendingUnload();
        }

        /// <summary>
        /// 清除加载程序内容。
        /// </summary>
        /// <param name="unloadAllLoadedObjects">
        /// 完全卸载。
        /// </param>
        public void Clear(bool unloadAllLoadedObjects = false)
        {
            if (IsUnloading || IsLoadInProgress)
            {
                clearAfterUnload = true;
                if (!IsUnloading) QueuePendingUnload(true);
                // 模块关闭后不再轮询，完成或取消远程读取并让依赖组正常收尾。
                if (assetBundleLoadState == LoaderState.WORKING && assetBundleDownloadRequest != null)
                {
                    assetBundleDownloadRequest.FinishOnShutdown(OnUpdate);
                    return;
                }
                if (assetBundleLoadState == LoaderState.WORKING && assetBundleLoadRequest != null)
                    assetBundleLoadRequest.completed += _ => OnUpdate();
                if (IsUnloading && assetBundleUnloadRequest != null)
                    assetBundleUnloadRequest.completed += _ => OnUpdate();
                return;
            }

            assetBundlePath = "";
            assetPaths.Clear();
            Unload(unloadAllLoadedObjects);

            loadType = LoaderType.NONE;
            unloadType = LoaderType.NONE;

            assetBundleLoadState = LoaderState.NONE;
            assetBundleExpandState = LoaderState.NONE;
            assetBundleUnloadState = LoaderState.NONE;
            
            assetBundleLoadRequest = null;
            assetBundleDownloadRequest?.Dispose();
            assetBundleDownloadRequest = null;
            assetBundleUnloadRequest = null;
            expandCount = 0;
            pendingExpansions = 0;
            expanding.Clear();
            assetLoadRequestCount = 0;

            onLoadFinishedImpl = null;
            onExpandFinishedImpl = null;
            onUnloadFinishedImpl = null;
            unloadPending = false;
            reloadQueued = false;
            pendingUnloadAllLoadedObjects = false;
            clearAfterUnload = false;

            assetObject = null;
            assetObjects.Clear();
            subAssets.Clear();
            fullyExpanded.Clear();
            typedAssets.Clear();
            parentBundleNames.Clear();
            parentBundleRefCounts.Clear();
            dependentNames.Clear();
        }
        
        /// <summary>
        /// 获取已加载完成的依赖项名称数量。
        /// </summary>
        public int GetDependentNamesLoadFinished()
        {
            int loadFinishedCount = 0;
            foreach (var item in dependentNames)
            {
                if (item.Value == true)
                {
                    loadFinishedCount += 1;
                }
            }
            
            return loadFinishedCount;
        }
        
        /// <summary>
        /// 添加依赖项名称。
        /// </summary>
        /// <param name="name">要添加的名称。</param>
        /// <param name="loadFinished">加载是否已完成。</param>
        /// <returns>添加后的依赖项名称数量。</returns>
        public int AddDependentNames(string name = null, bool loadFinished = false)
        {
            if (name == null)
                return dependentNames.Count;

            if (loadFinished && dependentNames.ContainsKey(name))
            {
                dependentNames[name] = loadFinished;
            }
            else
            {
                if (loadFinished == false)
                {
                    dependentNames.TryAdd(name, loadFinished);
                }
            }

            return dependentNames.Count;
        }

        /// <summary>
        /// 移除依赖项名称。
        /// </summary>
        /// <param name="name">要移除的名称。</param>
        /// <returns>移除后的依赖项名称数量。</returns>
        public int RemoveDependentNames(string name)
        {
            if (dependentNames.TryGetValue(name, out bool loadFinished))
                dependentNames.Remove(name);

            return dependentNames.Count;
        }
        
        /// <summary>
        /// 添加父级捆绑包名称。
        /// </summary>
        /// <param name="name">要添加的名称。</param>
        /// <returns>添加后的父级捆绑包名称数量。</returns>
        public int AddParentBundle(string name = null)
        {
            if (name == null)
                return parentBundleNames.Count;

            if (parentBundleRefCounts.TryGetValue(name, out int refCount))
            {
                parentBundleRefCounts[name] = refCount + 1;
            }
            else
            {
                parentBundleRefCounts.Add(name, 1);
                if (!parentBundleNames.Contains(name))
                    parentBundleNames.Add(name);
            }

            return parentBundleNames.Count;
        }

        /// <summary>
        /// 移除父级捆绑包名称。
        /// </summary>
        /// <param name="name">要移除的名称。</param>
        /// <returns>移除后的父级捆绑包名称数量。</returns>
        public int RemoveParentBundle(string name)
        {
            if (parentBundleRefCounts.TryGetValue(name, out int refCount))
            {
                refCount--;
                if (refCount <= 0)
                {
                    parentBundleRefCounts.Remove(name);
                    parentBundleNames.Remove(name);
                }
                else
                {
                    parentBundleRefCounts[name] = refCount;
                }
            }

            return parentBundleNames.Count;
        }

        /// <summary>
        /// 检查给定名称是否为父级捆绑包。
        /// </summary>
        /// <param name="name">要检查的名称。</param>
        /// <returns>如果是父级捆绑包，则为true；否则为false。</returns>
        public bool IsParentBundle(string name)
        {
            return parentBundleRefCounts.TryGetValue(name, out int refCount) && refCount > 0;
        }

        /// <summary>
        /// 检查给定名称是否为最后一个父级捆绑包。
        /// </summary>
        /// <param name="name">要检查的名称。</param>
        /// <returns>如果是最后一个父级捆绑包，则为true；否则为false。</returns>
        public bool IsLastParentBundle(string name)
        {
            return parentBundleRefCounts.Count == 1 &&
                   parentBundleRefCounts.TryGetValue(name, out int refCount) &&
                   refCount > 0;
        }

        public int GetParentBundleRefCount(string name)
        {
            if (string.IsNullOrEmpty(name))
                return 0;

            return parentBundleRefCounts.TryGetValue(name, out int refCount) ? refCount : 0;
        }

        public int TotalParentRefCount
        {
            get
            {
                int totalRefCount = 0;
                foreach (var item in parentBundleRefCounts)
                {
                    totalRefCount += item.Value;
                }

                return totalRefCount;
            }
        }

        /// <summary>
        /// 清除已加载的数据。
        /// </summary>
        private void ClearLoadedData()
        {
            released = true;
            loadType = LoaderType.NONE;
            assetBundleLoadState = LoaderState.NONE;
            assetBundleExpandState = LoaderState.NONE;
            assetBundleContent = null;
            assetObject = null;
            assetObjects.Clear();
            subAssets.Clear();
            fullyExpanded.Clear();
            typedAssets.Clear();
            assetBundleLoadRequest = null;
            assetBundleDownloadRequest?.Dispose();
            assetBundleDownloadRequest = null;
            expandCount = 0;
            pendingExpansions = 0;
            expanding.Clear();
            assetLoadRequestCount = 0;
            onLoadFinishedImpl = null;
            onExpandFinishedImpl = null;
        }
        
        /// <summary>
        /// 清除已卸载的数据。
        /// </summary>
        private void ClearUnloadData()
        {
            if (IsUnloading) return;
            released = false;
            LoadError = null;
            unloadType = LoaderType.NONE;
            assetBundleUnloadState = LoaderState.NONE;
            assetBundleUnloadRequest = null;
            CancelPendingUnload();
        }

        internal void CancelPendingUnload()
        {
            if (!unloadPending || clearAfterUnload) return;
            unloadPending = false;
            pendingUnloadAllLoadedObjects = false;
            CompleteUnloadCallbacks();
        }

        private void FinishExpansion(Object _)
        {
            expandCount++;
            CompleteExpansion();
        }

        private void CompleteExpansion()
        {
            if (--pendingExpansions != 0) return;
            expanding.Clear();
            assetBundleExpandState = LoaderState.FINISHED;
            var waiters = TakeCompletionCallbacks();
            OnExpandFinished callbacks = onExpandFinishedImpl;
            onExpandFinishedImpl = null;
            try
            {
                if (callbacks != null)
                {
                    foreach (OnExpandFinished callback in callbacks.GetInvocationList())
                    {
                        try { callback(); }
                        catch (System.Exception exception) { Debug.LogException(exception); }
                    }
                }
                InvokeCompletionCallbacks(waiters);
            }
            finally
            {
                ProcessPendingUnload();
            }
        }

        private void GetAssetPaths()
        {
            if (assetBundleContent)
            {
                assetPaths.Clear();
                // 流化场景资产包不需要加载AssetObject
                if (assetBundleContent.isStreamedSceneAssetBundle)
                {
                    foreach (var assetName in assetBundleContent.GetAllScenePaths()) // 获取得到是大写和小写并存：Assets/AssetBundles/Scene/scene.unity
                    {
                        assetPaths.Add(assetName.ToLower());
                    }
                    return;
                }
                foreach (var assetName in assetBundleContent.GetAllAssetNames()) // 获取得到是小写：assets/assetbundles/prefabs/cube.prefab
                {
                    assetPaths.Add(assetName);
                }
            }
        }
        
        private string GetSubPath(string fullPath)
        {
            int index = fullPath.IndexOf(keyword);
            if (index != -1)
            {
                // 找到关键词的位置，截取之后的部分
                return fullPath.Substring(index + keyword.Length);
            }
            else
            {
                // 没有找到关键词，返回原始路径
                return fullPath;
            }
        }
        
        /// <summary>
        /// 异步加载请求。
        /// </summary>
        public AssetBundleCreateRequest AssetBundleLoadRequest
        {
            get => assetBundleLoadRequest;
        }
            
        /// <summary>
        /// 此加载程序的资产捆绑包路径。
        /// </summary>
        public string AssetBundlePath
        {
            get => assetBundlePath;
        }

        /// <summary>
        /// 已加载资产捆绑包内容。
        /// </summary>
        public AssetBundle AssetBundleContent
        {
            get => assetBundleContent;
        }

        /// <summary>
        /// 确定资产捆绑包的加载是否完成。
        /// </summary>
        public bool IsLoadFinished
        {
            get => assetBundleLoadState == LoaderState.FINISHED;
        }

        /// <summary>
        /// 确定资源对象的加载是否已完成。
        /// </summary>
        public bool IsExpandFinished
        {
            get => assetBundleExpandState == LoaderState.FINISHED;
        }

        /// <summary>
        /// 确定资产包的卸载是否完成。
        /// </summary>
        public bool IsUnloadFinished
        {
            get => assetBundleUnloadState == LoaderState.FINISHED;
        }

        /// <summary>
        /// 确定资产是否已开始卸载。
        /// </summary>
        public bool IsUnloadCalled
        {
            get => assetBundleUnloadState != LoaderState.NONE || unloadPending;
        }

        public bool IsLoadInProgress => assetBundleLoadState == LoaderState.WORKING ||
                                        assetBundleExpandState == LoaderState.WORKING ||
                                        assetLoadRequestCount > 0 || groupLoadCount > 0 || reloadQueued;

        /// <summary>
        /// 加载进度。
        /// 值的范围从0到1。
        /// </summary>
        public float LoadProgress
        {
            get
            {
                switch (loadType)
                {
                    case LoaderType.LOCAL_SYNC:
                        if (assetBundleLoadState == LoaderState.FINISHED)
                            return 1f;
                        break;
                    case LoaderType.LOCAL_ASYNC:
                        if (assetBundleLoadRequest != null)
                            return assetBundleLoadRequest.progress;
                        break;
                    case LoaderType.REMOTE_ASYNC:
                        if (IsLoadFinished) return 1f;
                        if (assetBundleDownloadRequest != null)
                            return assetBundleDownloadRequest.Progress;
                        break;
                }
                return 0f;
            }
        }

        /// <summary>
        /// 展开进度。
        /// 值的范围从0到1。
        /// </summary>
        public float ExpandProgress
        {
            get
            {
                if (assetPaths == null ||
                    assetPaths.Count == 0)
                    return 0;

                return IsExpandFinished ? 1f : (float)expandCount / Mathf.Max(1, expandCount + pendingExpansions);
            }
        }

        /// <summary>
        /// 卸载进度。
        /// 值的范围从0到1。
        /// </summary>
        public float UnloadProgress
        {
            get
            {
                switch (unloadType)
                {
                    case LoaderType.LOCAL_SYNC:
                        if (assetBundleUnloadState == LoaderState.FINISHED)
                            return 1f;
                        break;
                    case LoaderType.LOCAL_ASYNC:
                        if (assetBundleUnloadRequest != null)
                            return assetBundleUnloadRequest.progress;
                        break;
                }
                return 0f;
            }
        }

        private event OnLoadFinished onLoadFinished
        {
            add 
            {
                if (value == null)
                    return;

                if (assetBundleLoadState == LoaderState.FINISHED)
                    value(assetBundleContent);
                else
                    onLoadFinishedImpl += value;
            }
            remove
            {
                if (value != null)
                    onLoadFinishedImpl -= value;
            }
        }
    }
}
