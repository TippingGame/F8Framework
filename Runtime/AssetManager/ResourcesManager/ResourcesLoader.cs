using System;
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
        // 只有同一文件确实返回多个不同对象时才创建类型索引。
        private Dictionary<Type, Object> typedAssets;
        private Dictionary<string, Object> resouceObjects = new Dictionary<string, Object>();
        // 同一路径可以对应不同类型的资源。只共享类型相同的原生请求，保留订阅顺序。
        private sealed class PendingRead
        {
            public ResourceRequest Request;
            public Object Result;
        }

        private readonly Dictionary<Type, PendingRead> reads = new Dictionary<Type, PendingRead>();
        private readonly List<(PendingRead read, OnAssetObject<Object> callback)> loadCompletedCallbacks =
            new List<(PendingRead, OnAssetObject<Object>)>();
        private int pendingReads;
        private readonly List<Action> clearCompletedCallbacks = new List<Action>();
        private int refCount;
        private bool clearPending;
        private bool forceClearPending;
        private bool invokingLoadCallbacks;
        
        public LoaderType loadType;
        public LoaderState resourceLoadState;
        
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
            resouceObject = null;
            resouceObjects.Clear();
            loadType = LoaderType.NONE;
            resourceLoadState = LoaderState.NONE;
            reads.Clear();
            typedAssets?.Clear();
            pendingReads = 0;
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
            reads.Clear();
            typedAssets?.Clear();
            pendingReads = 0;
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
            if (refCount > HandleReferences)
            {
                refCount--;
            }
            return refCount;
        }

        public int RefCount => refCount;

        public override T GetAssetObject<T>(string subAssetName = null)
        {
            return FindAsset(typeof(T), subAssetName) as T;
        }
        
        internal Object FindAsset(Type type, string subAssetName = null)
        {
            var value = GetAssetObject(subAssetName);
            if (Matches(value, type)) return value;
            if (type != null && typedAssets != null && string.IsNullOrEmpty(subAssetName) &&
                typedAssets.TryGetValue(type, out var cached) && cached != null) return cached;
            return null;
        }

        private void Store(Object value)
        {
            if (value == null) return;
            if (resouceObject != null && value != resouceObject)
            {
                typedAssets ??= new Dictionary<Type, Object>();
                typedAssets[resouceObject.GetType()] = resouceObject;
                typedAssets[value.GetType()] = value;
            }
            resouceObject = value;
        }

        public override Object GetAssetObject(string subAssetName = null)
        {
            // 其他类型的请求还在进行时，已有缓存仍然可读。
            if (string.IsNullOrEmpty(subAssetName)) return resouceObject;
            return TryGetAsset(subAssetName, out var asset) ? asset : null;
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
            return Load(typeof(T)) as T;
        }

        /// <summary>
        /// 同步加载资源。
        /// </summary>
        /// <param name="resourceType">Asset对象的目标对象类型。</param>
        /// <returns>加载的资源对象。</returns>
        public virtual Object Load(System.Type resourceType)
        {
            var cached = FindAsset(resourceType);
            if (cached != null) return cached;

            released = false;
            loadType = LoaderType.SYNC;
            resourceLoadState = LoaderState.WORKING;
            var value = resourceType == null ? Resources.Load(resourcePath) : Resources.Load(resourcePath, resourceType);
            Store(value);
            if (IsLoadInProgress)
                loadType = LoaderType.ASYNC;
            else
                resourceLoadState = LoaderState.FINISHED;
            return value;
        }

        /// <summary>
        /// 同步加载资源。
        /// </summary>
        /// <returns>加载的资源对象。</returns>
        public virtual Object Load()
        {
            return Load((Type)null);
        }

        /// <summary>
        /// 异步加载资源。
        /// </summary>
        /// <typeparam name="T">Asset对象的目标对象类型。</typeparam>
        /// <param name="callback">异步加载完成的回调。</param>
        public virtual void LoadAsync<T>(OnAssetObject<T> callback = null)
            where T : Object
        {
            LoadAsync(typeof(T), callback == null ? null : Adapt(callback));
        }

        /// <summary>
        /// 异步加载资源。
        /// </summary>
        /// <param name="resourceType"></param>
        /// <param name="callback">异步加载完成的回调。</param>
        public virtual void LoadAsync(System.Type resourceType, OnAssetObject<Object> callback = null)
        {
            var cached = FindAsset(resourceType);
            if (cached != null)
            {
                callback?.Invoke(cached);
                return;
            }

            BeginRead(resourceType, callback);
        }

        internal void BeginRead(Type resourceType, OnAssetObject<Object> callback)
        {
            var type = resourceType ?? typeof(Object);
            if (reads.TryGetValue(type, out var read))
            {
                if (callback != null) loadCompletedCallbacks.Add((read, callback));
                return;
            }

            released = false;
            loadType = LoaderType.ASYNC;
            resourceLoadState = LoaderState.WORKING;
            read = new PendingRead { Request = Resources.LoadAsync(resourcePath, type) };
            reads.Add(type, read);
            if (callback != null) loadCompletedCallbacks.Add((read, callback));
            pendingReads++;
            read.Request.completed += OnResourceLoadCompleted;
        }
        
        /// <summary>
        /// 异步加载资源。
        /// </summary>
        /// <param name="callback">异步加载完成的回调。</param>
        public virtual void LoadAsync(OnAssetObject<Object> callback = null)
        {
            LoadAsync(null, callback);
        }

        private static bool Matches(Object value, Type type)
        {
            return value != null && (type == null || type.IsInstanceOfType(value));
        }

        internal static OnAssetObject<Object> Adapt<T>(OnAssetObject<T> callback) where T : Object
        {
            return value => callback(value as T);
        }

        private void OnResourceLoadCompleted(AsyncOperation operation)
        {
            if (--pendingReads != 0) return;

            // 失败的类型探测不能覆盖已有引用持有的资源。
            foreach (var read in reads.Values)
            {
                read.Result = read.Request.asset;
                Store(read.Result);
            }
            reads.Clear();
            resourceLoadState = LoaderState.FINISHED;
            var waiters = TakeCompletionCallbacks();
            var callbacks = loadCompletedCallbacks.ToArray();
            loadCompletedCallbacks.Clear();
            invokingLoadCallbacks = true;
            try
            {
                foreach (var listener in callbacks)
                {
                    try { listener.callback(listener.read.Result); }
                    catch (Exception exception) { Debug.LogException(exception); }
                }
                InvokeCompletionCallbacks(waiters);
            }
            finally
            {
                invokingLoadCallbacks = false;
                if (!IsLoadInProgress) CompletePendingClear();
            }
        }
        
        public virtual Object LoadAll(System.Type assetType = null, string subAssetName = null, bool isLoadAll = false)
        {
            if (!isLoadAll && !string.IsNullOrEmpty(subAssetName) &&
                resouceObjects.TryGetValue(subAssetName, out var cached) && Matches(cached, assetType))
                return cached;

            Object result = Load(assetType);
            if (isLoadAll || !string.IsNullOrEmpty(subAssetName))
            {
                var objects = assetType == null
                    ? Resources.LoadAll(resourcePath)
                    : Resources.LoadAll(resourcePath, assetType);
                foreach (var obj in objects) SetResouceObject(obj.name, obj);
                if (!string.IsNullOrEmpty(subAssetName))
                {
                    resouceObjects.TryGetValue(subAssetName, out result);
                    if (!Matches(result, assetType)) result = null;
                }
                else if (result == null && objects.Length > 0)
                {
                    // 目录没有主资源，仍可能包含多个有效对象。
                    result = objects[0];
                }
            }
            else if (result != null)
            {
                SetResouceObject(resourcePath, result);
            }

            if (result == null)
            {
                LogF8.LogError(subAssetName.IsNullOrEmpty() ?
                    $"加载资产对象失败，请检查类型：{assetType}，路径：{resourcePath}":
                    $"加载资产对象失败，请检查类型：{assetType}，路径：{resourcePath}，子资产名称：{subAssetName}");
            }
            return result;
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
            if (typedAssets != null)
            {
                foreach (var cached in typedAssets.Values)
                    if (cached != null && !(cached is GameObject)) Resources.UnloadAsset(cached);
            }
            foreach (var re in resouceObjects.Values)
            {
                if(re != null && !(re is GameObject))
                    Resources.UnloadAsset(re);
            }
            resouceObjects.Clear();
            released = true;
            loadType = LoaderType.NONE;
            resourceLoadState = LoaderState.NONE;
            reads.Clear();
            typedAssets?.Clear();
            pendingReads = 0;
            refCount = 0;
            clearPending = false;
            forceClearPending = false;
        }

        public bool IsLoadInProgress => pendingReads != 0;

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
                        float progress = 0;
                        foreach (var read in reads.Values) progress += read.Request.progress;
                        return reads.Count == 0 ? 0f : progress / reads.Count;
                }
                return 0f;
            }
        }
    }
}
