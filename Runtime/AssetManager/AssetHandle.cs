using System;
using System.Collections;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace F8Framework.Core
{
    public enum AssetHandleStatus : byte
    {
        Pending,
        Succeeded,
        Failed,
        Released
    }

    /// <summary>
    /// 一次资源请求持有一份引用。请在 Unity 主线程上使用，结束时调用 Release 或 Dispose。
    /// </summary>
    public sealed class AssetHandle<T> : IEnumerator, IDisposable
    {
        private AssetManager owner;
        private BaseLoader loader;
        private Action completed;

        public string AssetName { get; }
        public string SubAssetName { get; }
        public Type AssetType { get; }
        public AssetHandleStatus Status { get; private set; }
        public bool IsCompleted => Status != AssetHandleStatus.Pending;
        public bool IsSuccess => Status == AssetHandleStatus.Succeeded;
        public bool IsReleased => Status == AssetHandleStatus.Released;
        public T Result { get; private set; }
        public string Error { get; private set; }
        public float Progress => IsCompleted ? 1f : loader?.Progress ?? 0f;

        internal AssetHandle(string assetName, string subAssetName, Type assetType)
        {
            AssetName = assetName;
            SubAssetName = subAssetName;
            AssetType = assetType;
        }

        // 缓存命中时，底层可能先回调再返回加载器。在绑定完成前不执行调用方的代码。
        internal AssetHandle<T> Bind(AssetManager manager, BaseLoader acquired, Action<AssetHandle<T>> callback)
        {
            if (acquired is ResourcesLoader || acquired is AssetBundleLoader || acquired is EditorLoader)
            {
                owner = manager;
                loader = acquired;
                manager.RegisterHandle(this, acquired);
                if (Status == AssetHandleStatus.Failed) ReturnReference(true);
            }
            if (callback != null) SetOnCompleted(callback);
            return this;
        }

        internal AssetHandle<T> Reject(string reason, Action<AssetHandle<T>> callback)
        {
            Status = AssetHandleStatus.Failed;
            Error = $"{reason}，无法加载 {AssetName}";
            if (callback != null) SetOnCompleted(callback);
            return this;
        }

        internal void CompleteAsset(UnityEngine.Object value)
        {
            if (value != null && value is T result) Complete(result, true);
            else Complete(default, false);
        }

        internal void Complete(T value, bool success)
        {
            if (IsCompleted) return;
            if (success)
            {
                Result = value;
                Status = AssetHandleStatus.Succeeded;
            }
            else
            {
                Status = AssetHandleStatus.Failed;
                string key = string.IsNullOrEmpty(SubAssetName) ? AssetName : AssetName + "/" + SubAssetName;
                Error = (loader as AssetBundleLoader)?.LoadError ??
                    $"加载失败，未取得匹配的资源。资源名 {key}，请求类型 {AssetType}";
                ReturnReference(true);
            }
            Notify();
        }

        /// <summary>所有终态均通知一次，包括提前释放。请求已经结束时立即调用。</summary>
        public void SetOnCompleted(Action<AssetHandle<T>> callback)
        {
            if (callback != null) SetOnCompleted(() => callback(this));
        }

        public void SetOnCompleted(Action callback)
        {
            if (callback == null) return;
            if (!IsCompleted) completed += callback;
            else Invoke(callback);
        }

        private static void Invoke(Action callback)
        {
            try { callback(); }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        private void Notify()
        {
            var callbacks = completed;
            completed = null;
            if (callbacks == null) return;
            foreach (Action callback in callbacks.GetInvocationList()) Invoke(callback);
        }

        /// <summary>
        /// 只释放本次请求。提前释放立即结束此句柄的等待，底层仍按共享加载器的状态延迟卸载。
        /// </summary>
        public void Release(bool unloadAllLoadedObjects = false)
        {
            if (IsReleased) return;
            Status = AssetHandleStatus.Released;
            Result = default;
            ReturnReference(unloadAllLoadedObjects);
            Notify();
        }

        private void ReturnReference(bool unloadAll)
        {
            if (loader == null) return;
            var source = loader;
            var manager = owner;
            loader = null;
            owner = null;
            manager.ReturnHandle(this, source, unloadAll);
        }

        public void Dispose() => Release();
        bool IEnumerator.MoveNext() => !IsCompleted;
        object IEnumerator.Current => null;
        void IEnumerator.Reset() => throw new NotSupportedException();

        public Awaiter GetAwaiter() => new Awaiter(this);

        public readonly struct Awaiter : INotifyCompletion
        {
            private readonly AssetHandle<T> handle;
            internal Awaiter(AssetHandle<T> handle) => this.handle = handle;
            public bool IsCompleted => handle.IsCompleted;
            public void OnCompleted(Action continuation) => handle.SetOnCompleted(continuation);
            public AssetHandle<T> GetResult() => handle;
        }
    }
}
