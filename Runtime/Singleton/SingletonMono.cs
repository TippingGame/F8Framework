using UnityEngine;
#if UNITY_6000_7_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif

namespace F8Framework.Core
{
#if UNITY_6000_7_OR_NEWER
    [AutoStaticsCleanup]
#endif
    public partial class SingletonMono<T> : MonoBehaviour where T : Component
    {
        private static T m_instace;
        private static readonly object lockObj = new object();

        public static T Instance
        {
            get
            {
                if (m_instace == null)
                {
                    lock (lockObj)
                    {
#if UNITY_2022_2_OR_NEWER
                        m_instace = FindAnyObjectByType<T>();
#else
                        m_instace = FindObjectOfType<T>();
#endif
                        if (m_instace == null)
                        {
                            GameObject obj = new GameObject(typeof(T).Name, typeof(T));
                            m_instace = obj.GetComponent<T>();
                        }
                    }
                }

                return m_instace;
            }
        }
        private void Awake()
        {
            //防止创建多余单例
            if (m_instace)
            {
                Destroy(gameObject);
                return;
            }
            m_instace = this as T;
            if (this.transform == this.transform.root)
            {
                DontDestroyOnLoad(gameObject);
            }
            Init();
        }
        protected virtual void Init()
        {

        }
        
        public virtual void OnEnterGame()
        {

        }

        public virtual void OnQuitGame()
        {
            
        }
        
        private void OnDestroy()
        {
            if (!ReferenceEquals(m_instace, this)) return;
            OnQuitGame();
            m_instace = null;
        }
    }
}
