using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace F8Framework.Core
{
    /// <summary>
    /// 一个资源加载器。
    /// 管理资源的加载行为。
    /// </summary>
    public class ResourcesLoader : BaseLoader
    {
        public string resourcePath = "";
        private Object resouceObject;
        private Dictionary<string, Object> resouceObjects = new Dictionary<string, Object>();
        private readonly List<Action<Object>> loadCompletedCallbacks = new List<Action<Object>>();
        private readonly List<Action> clearCompletedCallbacks = new List<Action>();
        private int refCount;
        private bool clearPending;
        private bool forceClearPending;
        private bool invokingLoadCallbacks;
        
        public LoaderType loadType;
        public LoaderState resourceLoadState;
        private ResourceRequest resourceLoadRequest;
        
        public override bool LoaderSuccess => resourceLoadState == LoaderState.FINISHED;
        
        public override float Progress => LoadProgress;
        
        /// <summary>
        /// 加载类型：同步或异步本地加载。
        /// </summary>
        public enum LoaderType : byte
        {
            NONE,
            SYNC,
            ASYNC
        }

        /// <summary>
        /// 加载器的状态枚举。
        /// </summary>
        public enum LoaderState : byte
        {
            NONE,
            WORKING,
            FINISHED
        }

        /// <summary>
        /// 初始化加载器。
        /// 您的派生类型的初始化行为可以通过覆盖来实现。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        public virtual void Init(string resourcePath)
        {
            released = false;
            this.resourcePath = resourcePath;
            loadType = LoaderType.NONE;
            resourceLoadState = LoaderState.NONE;
            resourceLoadRequest = null;
            refCount = 0;
            loadCompletedCallbacks.Clear();
            clearCompletedCallbacks.Clear();
            clearPending = false;
            forceClearPending = false;
            invokingLoadCallbacks = false;
        }

        /// <summary>
        /// 使用预加载的资源对象初始化加载器。
        /// 您的派生类型的初始化行为可以通过覆盖来实现。
        /// </summary>
        /// <param name="resourcePath">资源文件夹的相对路径。</param>
        /// <param name="obj">预加载的资源对象。</param>
        public virtual void Init(
            string resourcePath, 
            Object obj)
        {
            released = false;
            this.resourcePath = resourcePath;
            loadType = LoaderType.SYNC;
            resouceObject = obj;
            resourceLoadState = LoaderState.FINISHED;
            resourceLoadRequest = null;
            refCount = 0;
            resouceObjects.Clear();
            loadCompletedCallbacks.Clear();
            clearCompletedCallbacks.Clear();
            clearPending = false;
            forceClearPending = false;
            invokingLoadCallbacks = false;
        }

        public int Retain()
        {
            int count = ++refCount;
            if (count > 0 && !forceClearPending)
            {
                clearPending = false;
            }
            return count;
        }

        public int Release()
        {
            if (refCount > 0)
            {
                refCount--;
            }
            return refCount;
        }

        public int RefCount => refCount;

        public override T GetAssetObject<T>(string subAssetName = null)
        {
            if (IsLoadFinished)
            {
                if (subAssetName.IsNullOrEmpty())
                {
                    return this.ResouceObject as T;
                }
                else
                {
                    if (TryGetAsset(subAssetName, out Object obj))
                    {
                        return obj as T;
                    }
                }
            }
            
            return null;
        }
        
        public override Object GetAssetObject(string subAssetName = null)
        {
            if (IsLoadFinished)
            {
                if (subAssetName.IsNullOrEmpty())
                {
                    return this.ResouceObject;
                }
                else
                {
                    if (TryGetAsset(subAssetName, out Object obj))
                    {
                        return obj;
                    }
                }
            }

            return null;
        }
        
        /// <summary>
        /// 获取所有已加载的资产对象。
        /// </summary>
        /// <returns></returns>
        public override Dictionary<string, TObject> GetAllAssetObject<TObject>()
        {
            Dictionary<string, TObject> allAsset = new Dictionary<string, TObject>();
            foreach (var item in resouceObjects)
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
            return resouceObjects;
        }
        
        /// <summary>
        /// 同步加载资源。
        /// </summary>
        /// <typeparam name="T">Asset对象的目标对象类型。</typeparam>
        /// <returns>加载的资源对象。</returns>
        public virtual T Load<T>()
            where T : Object
        {
            if (resourceLoadState == LoaderState.FINISHED)
            {
                if (resouceObject&& resouceObject.GetType() == typeof(T))
                {
                    return resouceObject as T;
                }
            }

            released = false;
            loadType = LoaderType.SYNC;
            resourceLoadState = LoaderState.WORKING;
            resouceObject = Resources.Load<T>(resourcePath);
            resourceLoadState = LoaderState.FINISHED;
            return resouceObject as T;
        }

        /// <summary>
        /// 同步加载资源。
        /// </summary>
        /// <param name="resourceType">Asset对象的目标对象类型。</param>
        /// <returns>加载的资源对象。</returns>
        public virtual Object Load(System.Type resourceType)
        {
            if (resourceLoadState == LoaderState.FINISHED)
            {
                if (resouceObject&& resouceObject.GetType() == resourceType)
                {
                    return resouceObject;
                }
            }

            released = false;
            loadType = LoaderType.SYNC;
            resourceLoadState = LoaderState.WORKING;
            resouceObject = Resources.Load(resourcePath, resourceType);
            resourceLoadState = LoaderState.FINISHED;
            return resouceObject;
        }

        /// <summary>
        /// 同步加载资源。
        /// </summary>
        /// <returns>加载的资源对象。</returns>
        public virtual Object Load()
        {
            if (resourceLoadState == LoaderState.FINISHED)
            {
                if (resouceObject)
                {
                    return resouceObject;
                }
            }

            released = false;
            loadType = LoaderType.SYNC;
            resourceLoadState = LoaderState.WORKING;
            resouceObject = Resources.Load(resourcePath);
            resourceLoadState = LoaderState.FINISHED;
            return resouceObject;
        }

        /// <summary>
        /// 异步加载资源。
        /// </summary>
        /// <typeparam name="T">Asset对象的目标对象类型。</typeparam>
        /// <param name="callback">异步加载完成的回调。</param>
        public virtual void LoadAsync<T>(OnAssetObject<T> callback = null)
            where T : Object
        {
            if (resourceLoadState == LoaderState.FINISHED)
            {
                bool missingAsset = !resouceObject;
                bool wrongType = !missingAsset && resouceObject.GetType() != typeof(T);

                if (!missingAsset && !wrongType)
                {
                    callback?.Invoke(resouceObject as T);
                    return;
                }

                if (missingAsset || wrongType)
                {
                    resourceLoadState = LoaderState.NONE;
                }
            }
            
            if (resourceLoadState == LoaderState.NONE)
            {
                released = false;
                loadType = LoaderType.ASYNC;
                resourceLoadState = LoaderState.WORKING;
                resourceLoadRequest = Resources.LoadAsync<T>(resourcePath);
                resourceLoadRequest.completed += OnResourceLoadCompleted;
            }

            loadCompletedCallbacks.Add(asset => callback?.Invoke(asset as T));
        }

        /// <summary>
        /// 异步加载资源。
        /// </summary>
        /// <param name="resourceType"></param>
        /// <param name="callback">异步加载完成的回调。</param>
        public virtual void LoadAsync(System.Type resourceType, OnAssetObject<Object> callback = null)
        {
            if (resourceLoadState == LoaderState.FINISHED)
            {
                bool missingAsset = !resouceObject;
                bool wrongType = !missingAsset && resouceObject.GetType() != resourceType;

                if (!missingAsset && !wrongType)
                {
                    callback?.Invoke(resouceObject);
                    return;
                }

                if (missingAsset || wrongType)
                {
                    resourceLoadState = LoaderState.NONE;
                }
            }
            
            if (resourceLoadState == LoaderState.NONE)
            {
                released = false;
                loadType = LoaderType.ASYNC;
                resourceLoadState = LoaderState.WORKING;
                resourceLoadRequest = Resources.LoadAsync(resourcePath, resourceType);
                resourceLoadRequest.completed += OnResourceLoadCompleted;
            }

            loadCompletedCallbacks.Add(asset =>
            {
                if (asset != null && !resourceType.IsAssignableFrom(asset.GetType()))
                {
                    LogF8.LogError("与输入的资产类型不一致：" + resourcePath);
                    callback?.Invoke(null);
                }
                else
                {
                    callback?.Invoke(asset);
                }
            });
        }
        
        /// <summary>
        /// 异步加载资源。
        /// </summary>
        /// <param name="callback">异步加载完成的回调。</param>
        public virtual void LoadAsync(OnAssetObject<Object> callback = null)
        {
            if (resourceLoadState == LoaderState.FINISHED)
            {
                bool missingAsset = !resouceObject;

                if (!missingAsset)
                {
                    callback?.Invoke(resouceObject);
                    return;
                }

                if (missingAsset)
                {
                    resourceLoadState = LoaderState.NONE;
                }
            }
            
            if (resourceLoadState == LoaderState.NONE)
            {
                released = false;
                loadType = LoaderType.ASYNC;
                resourceLoadState = LoaderState.WORKING;
                resourceLoadRequest = Resources.LoadAsync(resourcePath);
                resourceLoadRequest.completed += OnResourceLoadCompleted;
            }

            loadCompletedCallbacks.Add(asset => callback?.Invoke(asset));
        }

        private void OnResourceLoadCompleted(AsyncOperation operation)
        {
            // 同步读取可能在异步请求途中把状态改为 FINISHED，实际请求以 Unity 的回调为准。
            Object loadedAsset = ((ResourceRequest)operation).asset;
            resourceLoadRequest = null;
            resouceObject = loadedAsset;
            resourceLoadState = LoaderState.FINISHED;

            Action<Object>[] callbacks = loadCompletedCallbacks.ToArray();
            loadCompletedCallbacks.Clear();
            invokingLoadCallbacks = true;
            foreach (Action<Object> callback in callbacks)
            {
                try
                {
                    callback?.Invoke(loadedAsset);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }

            try
            {
                base.OnComplete();
            }
            finally
            {
                invokingLoadCallbacks = false;
                if (!IsLoadInProgress)
                    CompletePendingClear();
            }
        }
        
        public virtual Object LoadAll(System.Type assetType = null, string subAssetName = null, bool isLoadAll = false)
        {
            if (resourceLoadState == LoaderState.FINISHED && subAssetName != null)
            {
                if (resouceObjects.TryGetValue(subAssetName, out var o))
                {
                    if (o.GetType() == assetType)
                    {
                        return o;
                    }
                    resourceLoadState = LoaderState.NONE;
                }
                else
                {
                    resourceLoadState = LoaderState.NONE;
                }
            }
            
            released = false;
            loadType = LoaderType.SYNC;
            resourceLoadState = LoaderState.WORKING;
            Object _resouceObject = null;
            if (isLoadAll)
            {
                resouceObject = assetType == null
                    ? Resources.Load(resourcePath)
                    : Resources.Load(resourcePath, assetType);
                var objects = assetType == null
                    ? Resources.LoadAll(resourcePath)
                    : Resources.LoadAll(resourcePath, assetType);
                foreach (var obj in objects)
                {
                    SetResouceObject(obj.name, obj);
                    if (obj.name.Equals(subAssetName))
                    {
                        _resouceObject = obj;
                    }
                }
            }
            else
            {
                if (subAssetName.IsNullOrEmpty())
                {
                    resouceObject = assetType == null
                        ? Resources.Load(resourcePath)
                        : Resources.Load(resourcePath, assetType);
                    SetResouceObject(resourcePath, resouceObject);
                    _resouceObject = resouceObject;
                }
                else
                {
                    resouceObject = assetType == null
                        ? Resources.Load(resourcePath)
                        : Resources.Load(resourcePath, assetType);
                    var objects = assetType == null
                        ? Resources.LoadAll(resourcePath)
                        : Resources.LoadAll(resourcePath, assetType);
                    foreach (var obj in objects)
                    {
                        SetResouceObject(obj.name, obj);
                        if (obj.name.Equals(subAssetName))
                        {
                            _resouceObject = obj;
                        }
                    }
                }
            }
            
            resourceLoadState = LoaderState.FINISHED;
            if (_resouceObject == null)
            {
                LogF8.LogError(subAssetName.IsNullOrEmpty() ?
                    $"加载资产对象失败，请检查类型：{assetType}，路径：{resourcePath}":
                    $"加载资产对象失败，请检查类型：{assetType}，路径：{resourcePath}，子资产名称：{subAssetName}");
                return _resouceObject;
            }
            if (assetType == null || assetType.IsAssignableFrom(_resouceObject.GetType()))
            {
                return _resouceObject;
            }
            
            return null;
        }
        
        /// <summary>
        /// 清除加载器内容。
        /// </summary>
        public void Clear()
        {
            Clear(null, true);
        }

        public void Clear(Action callback, bool force = true)
        {
            if (callback != null)
            {
                clearCompletedCallbacks.Add(callback);
            }

            if (IsLoadInProgress || invokingLoadCallbacks)
            {
                clearPending = true;
                forceClearPending |= force;
                return;
            }

            ClearImmediately();
            CompleteClearCallbacks();
        }

        private void CompletePendingClear()
        {
            if (clearPending && (forceClearPending || refCount <= 0))
            {
                ClearImmediately();
            }
            else
            {
                clearPending = false;
            }

            CompleteClearCallbacks();
        }

        private void CompleteClearCallbacks()
        {
            Action[] callbacks = clearCompletedCallbacks.ToArray();
            clearCompletedCallbacks.Clear();
            foreach (Action callback in callbacks)
            {
                try
                {
                    callback?.Invoke();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        private void ClearImmediately()
        {
            if(resouceObject != null && !(resouceObject is GameObject))
                Resources.UnloadAsset(resouceObject);
            resouceObject = null;
            foreach (var re in resouceObjects.Values)
            {
                if(re != null && !(re is GameObject))
                    Resources.UnloadAsset(re);
            }
            resouceObjects.Clear();
            released = true;
            loadType = LoaderType.NONE;
            resourceLoadState = LoaderState.NONE;
            resourceLoadRequest = null;
            refCount = 0;
            clearPending = false;
            forceClearPending = false;
        }

        public bool IsLoadInProgress => resourceLoadRequest != null;

        /// <summary>
        /// 加载的资源对象。
        /// </summary>
        public Object ResouceObject
        {
            get => resouceObject;
        }

        public bool TryGetAsset(string resourcePath, out Object obj)
        {
            if (resouceObjects.TryGetValue(resourcePath, out var o))
            {
                obj = o;
                return true;
            }
            obj = null;
            return false;
        }
        
        public void SetResouceObject(string resourcePath, Object obj)
        {
            if (resourcePath == null ||
                obj == null)
            {
                LogF8.LogError("加载资产对象Object为空，请检查类型和路径：" + resourcePath);
                return;
            }

            resouceObjects[resourcePath] = obj;
        }
        
        /// <summary>
        /// 确定资源加载是否完成。
        /// </summary>
        public bool IsLoadFinished
        {
            get => resourceLoadState == LoaderState.FINISHED;
        }

        /// <summary>
        /// 加载进度。
        /// 值范围从0到1。
        /// </summary>
        public float LoadProgress
        {
            get
            {
                if (IsLoadFinished) return 1f;
                switch (loadType)
                {
                    case LoaderType.SYNC:
                        if (resourceLoadState == LoaderState.FINISHED)
                            return 1f;
                        break;
                    case LoaderType.ASYNC:
                        if (resourceLoadRequest != null)
                            return resourceLoadRequest.progress;
                        break;
                }
                return 0f;
            }
        }
    }
}
