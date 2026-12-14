using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Object = UnityEngine.Object;

namespace F8Framework.Core
{
    public class BaseLoader : IEnumerator
    {
        public virtual bool LoaderSuccess => false;
        public virtual float Progress => 0f;
        // 等待完成和仍持有资源是两件事。提前释放的句柄也必须结束 yield / await。
        protected bool released;
        public bool IsCompleted => LoaderSuccess || released;
        internal static BaseLoader Empty => new BaseLoader { released = true };

        private Action onComplete;
        
        protected virtual void OnComplete()
        {
            var callbacks = onComplete;
            onComplete = null;
            callbacks?.Invoke();
        }
        public void SetOnCompleted(Action onComplete)
        {
            if (IsCompleted)
            {
                onComplete?.Invoke();
                return;
            }

            this.onComplete += onComplete;
        }
        
        public virtual T GetAssetObject<T>(string subAssetName = null) where T : Object
        {
            return null;
        }

        public virtual Object GetAssetObject(string subAssetName = null)
        {
            return null;
        }
        
        public virtual Dictionary<string, TObject> GetAllAssetObject<TObject>() where TObject : Object
        {
            return null;
        }
        
        public virtual Dictionary<string, Object> GetAllAssetObject()
        {
            return null;
        }
        
        bool IEnumerator.MoveNext()
        {
            return !IsCompleted;
        }

        object IEnumerator.Current
        {
            get
            {
                if (IsCompleted)
                {
                    LogF8.LogError("加载已完成，请使用GetAssetObject方法获取资产！");
                }

                return null;
            }
        }

        void IEnumerator.Reset() => throw new NotSupportedException();
        
        [EditorBrowsable(EditorBrowsableState.Never)]
        public virtual LoaderAwaiter GetAwaiter() {
            return new LoaderAwaiter(this);
        }
    }
    
    [EditorBrowsable(EditorBrowsableState.Never)]
    public readonly struct LoaderAwaiter : INotifyCompletion
    {
        private readonly BaseLoader loader;

        internal LoaderAwaiter(BaseLoader loader)
        {
            this.loader = loader;
        }

        public bool IsCompleted => loader.IsCompleted;  // 判断是否完成

        // 必须实现 INotifyCompletion 接口
        public void OnCompleted(Action continuation)
        {
            loader.SetOnCompleted(() =>
            {
                try
                {
                    continuation?.Invoke();
                }
                catch (Exception e)
                {
                    LogF8.LogException(e);
                }
            });
        }

        // GetResult 是必须实现的方法，用来返回最终的结果
        public BaseLoader GetResult()
        {
            return loader;
        }
    }
}
