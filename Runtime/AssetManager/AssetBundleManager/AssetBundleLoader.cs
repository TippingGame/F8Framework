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
        private Dictionary<string, Object> assetObjects = new Dictionary<string, Object>();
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
            ClearUnloadData();
            if (assetBundleLoadState == LoaderState.FINISHED &&
                assetBundleContent == null)
                assetBundleLoadState = LoaderState.NONE;

            if (assetBundleLoadState == LoaderState.FINISHED)
                return assetBundleContent;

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
                if (onLoadFinishedImpl != null)
                {
                    onLoadFinishedImpl(assetBundleContent);
                    onLoadFinishedImpl = null;
                }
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
            if (assetBundleContent == null)
            {
                assetBundleExpandState = LoaderState.NONE;
                return;
            }
            
            if (assetBundleExpandState == LoaderState.FINISHED || assetBundleExpandState == LoaderState.WORKING)
            {
                bool missingAsset = !assetObjects.ContainsKey(assetPath);
                bool wrongType = assetType != null && !missingAsset && assetObjects[assetPath].GetType() != assetType;
                bool missingSubAsset = subAssetName != null && !assetObjects.ContainsKey(subAssetName);

                if (missingAsset || wrongType || missingSubAsset || isLoadAll || isSubAsset)
                {
                    assetBundleExpandState = LoaderState.NONE;
                }
            }
            
            if (assetBundleExpandState == LoaderState.FINISHED)
                return;

            expandCount = 0;
            if (isLoadAll)
            {
                for (int i = 0; i < assetPaths.Count; i++)
                {
                    if (assetPaths[i].Equals(assetPath))
                    {
                        LoadAssetObject(assetPaths[i], assetType, subAssetName, isLoadAll, isSubAsset);
                    }
                    else
                    {
                        LoadAssetObject(assetPaths[i], null, subAssetName, isLoadAll, isSubAsset);
                    }
                }
            }
            else
            {
                for (int i = 0; i < assetPaths.Count; i++)
                {
                    if (assetPaths[i].Equals(assetPath))
                    {
                        LoadAssetObject(assetPaths[i], assetType, subAssetName, isLoadAll, isSubAsset);
                    }
                }
            }
            expandCount = assetPaths.Count;

            assetBundleExpandState = LoaderState.FINISHED;
            if (onExpandFinishedImpl != null)
            {
                onExpandFinishedImpl();
                onExpandFinishedImpl = null;
                base.OnComplete();
            }
            return;
        }

        /// <summary>
        /// 异步展开资产。
        /// 对于无法在Unity中展开的流场景资产束类型，
        /// 此扩展函数将忽略它，并直接将其标记为已扩展。
        /// </summary>
        public virtual void ExpandAsync(string assetPath, System.Type assetType = null, string subAssetName = null, OnExpandFinished callback = null, bool isLoadAll = false, bool isSubAsset = false)
        {
            bool cached = IsExpandFinished && !isLoadAll && !isSubAsset &&
                          assetObjects.TryGetValue(assetPath, out var asset) && asset != null &&
                          (assetType == null || assetType.IsInstanceOfType(asset)) &&
                          (string.IsNullOrEmpty(subAssetName) || assetObjects.ContainsKey(subAssetName));
            if (cached)
            {
                callback?.Invoke();
                return;
            }

            // 同一包里的不同资源可以并发读取，最后一个请求完成后才能通知所有等待者。
            onExpandFinishedImpl += callback;
            if (pendingExpansions == 0) expandCount = 0;
            assetBundleExpandState = LoaderState.WORKING;
            if (assetBundleContent == null || assetPaths.Count == 0 || (!isLoadAll && !assetPaths.Contains(assetPath)))
            {
                pendingExpansions++;
                FinishExpansion(null);
                return;
            }

            if (isLoadAll)
            {
                pendingExpansions += assetPaths.Count;
                foreach (string path in assetPaths)
                    LoadAssetObjectAsync(path, path == assetPath ? assetType : null, subAssetName, FinishExpansion, true, isSubAsset);
            }
            else
            {
                pendingExpansions++;
                LoadAssetObjectAsync(assetPath, assetType, subAssetName, FinishExpansion, false, isSubAsset);
            }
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

            Object o = null;
            if (isLoadAll)
            {
                var objects = assetType == null ? 
                    assetBundleContent.LoadAllAssets() :
                    assetBundleContent.LoadAllAssets(assetType);
                o = objects?[0];
                foreach (var obj in objects)
                {
                    SetAssetObject(obj.name, obj);
                    if (!subAssetName.IsNullOrEmpty() && obj.name.Equals(subAssetName))
                    {
                        o = obj;
                    }
                }
            }
            else
            {
                if (subAssetName.IsNullOrEmpty())
                {
                    if (!isSubAsset)
                    {
                        o = assetType == null ? 
                            assetBundleContent.LoadAsset(assetPath) :
                            assetBundleContent.LoadAsset(assetPath, assetType);
                        SetAssetObject(assetPath, o);
                    }
                    else
                    {
                        var objects = assetType == null ? 
                            assetBundleContent.LoadAssetWithSubAssets(assetPath) :
                            assetBundleContent.LoadAssetWithSubAssets(assetPath, assetType);
                        o = objects?[0];
                        foreach (var obj in objects)
                        {
                            SetAssetObject(obj.name, obj);
                        }
                    }
                }
                else
                {
                    var objects = assetType == null ? 
                        assetBundleContent.LoadAssetWithSubAssets(assetPath) :
                        assetBundleContent.LoadAssetWithSubAssets(assetPath, assetType);
                    foreach (var obj in objects)
                    {
                        SetAssetObject(obj.name, obj);
                        if (obj.name.Equals(subAssetName))
                        {
                            o = obj;
                        }
                    }
                }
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

            AssetBundleRequest rq;
            if (isLoadAll)
            {
                rq = assetType == null ? 
                    assetBundleContent.LoadAllAssetsAsync() :
                    assetBundleContent.LoadAllAssetsAsync(assetType);
            }
            else
            {
                if (subAssetName.IsNullOrEmpty())
                {
                    if (!isSubAsset)
                    {
                        rq = assetType == null ? 
                            assetBundleContent.LoadAssetAsync(assetPath) :
                            assetBundleContent.LoadAssetAsync(assetPath, assetType);
                    }
                    else
                    {
                        rq = assetType == null ? 
                            assetBundleContent.LoadAssetWithSubAssetsAsync(assetPath) :
                            assetBundleContent.LoadAssetWithSubAssetsAsync(assetPath, assetType);
                    }
                }
                else
                {
                    rq = assetType == null ? 
                        assetBundleContent.LoadAssetWithSubAssetsAsync(assetPath) :
                        assetBundleContent.LoadAssetWithSubAssetsAsync(assetPath, assetType);
                }
            }
            
            assetLoadRequestCount++;
            rq.completed +=
                ao => {
                    try
                    {
                        Object o = rq.asset;
                        var allAssets = rq.allAssets;
                        if ((isLoadAll || isSubAsset) && allAssets.Length != 0)
                            o = allAssets[0];
                        if (o != null) SetAssetObject(assetPath, o);
                        foreach (var obj in allAssets)
                        {
                            SetAssetObject(obj.name, obj);
                            if (!subAssetName.IsNullOrEmpty() && obj.name.Equals(subAssetName))
                            {
                                o = obj;
                            }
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
                        if (assetBundleDownloadRequest != null)
                        {
                            if (assetBundleDownloadRequest.IsFinished && assetBundleDownloadRequest.IsFinishedAssetBundleLoadRequest)
                            {
                                if (!assetBundleDownloadRequest.DownloadedAssetBundle)
                                {
                                    assetBundleLoadState = LoaderState.FINISHED;
                                    string errMsg = $"无法加载远程资产捆绑包 {assetBundlePath} ，请重试";
                                    LogF8.LogError(errMsg);
                                }
                                else
                                {
                                    assetBundleContent = assetBundleDownloadRequest.DownloadedAssetBundle;
                                    GetAssetPaths();
                                    assetBundleLoadState = LoaderState.FINISHED;
                                }
                            }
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
                // 模块关闭后不再轮询，交由 Unity 回调继续完成本地加载和卸载。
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
            assetBundleLoadRequest = null;
            assetBundleDownloadRequest?.Dispose();
            assetBundleDownloadRequest = null;
            expandCount = 0;
            pendingExpansions = 0;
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
            if (--pendingExpansions != 0) return;

            assetBundleExpandState = LoaderState.FINISHED;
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
                base.OnComplete();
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
        /// 设置资产对象。
        /// </summary>
        /// <param name="assetPath">资产路径。</param>
        /// <param name="obj">要设置的对象。</param>
        private void SetAssetObject(string assetPath, Object obj)
        {
            if (assetPath == null ||
                obj == null)
            {
                LogF8.LogError("加载资产对象Object为空，请检查类型和路径：" + assetPath);
                return;
            }

            assetObjects[assetPath] = obj;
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
