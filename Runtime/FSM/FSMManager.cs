using System.Collections.Generic;
using System;
using System.Linq;

namespace F8Framework.Core
{
    // 有限状态机管理器类
    [UpdateRefresh]
    [FixedUpdateRefresh]
    [LateUpdateRefresh]
    public sealed class FSMManager : ModuleSingleton<FSMManager>, IModule
    {
        // 单个状态机字典
        Dictionary<TypeStringPair, FSMBase> fsmDict;
        
        // 状态机群组字典
        Dictionary<string, FSMGroup> fsmGroupDict;
        
        // FSM 缓存列表
        readonly List<FSMBase> fsmCache = new List<FSMBase>();
        
        // 获取 FSM 数量
        public int FSMCount { get { return fsmDict.Count; } }
        
        // 获取 FSM 群组数量
        public int FSMGroupCount { get { return fsmGroupDict.Count; } }
        
        // 根据类型获取 FSM
        public FSMBase GetFSM<T>(string name = "") where T : class
        {
            Type type = typeof(T);
            return GetFSM(type, name);
        }
        
        // 根据类型获取 FSM
        public FSMBase GetFSM(Type type, string name = "")
        {
            fsmDict.TryGetValue(new TypeStringPair(type, name), out var fsm);
            return fsm;
        }
        
        // 获取所有 FSM
        public IList<FSMBase> GetAllFSMs()
        {
            return fsmDict.Values.ToArray();
        }
        
        // 检查是否存在指定名称的 FSM
        public bool HasFSM<T>(string name = "") where T : class
        {
            return HasFSM(typeof(T), name);
        }
        
        // 检查是否存在指定名称的 FSM
        public bool HasFSM(Type type, string name = "")
        {
            return fsmDict.ContainsKey(new TypeStringPair(type, name));
        }
        
        // 创建 FSM
        public IFSM<T> CreateFSM<T>(T owner, IList<FSMState<T>> states) where T : class
        {
            return CreateFSM(string.Empty, owner, string.Empty, states);
        }
        
        // 创建 FSM
        public IFSM<T> CreateFSM<T>(T owner, params FSMState<T>[] states) where T : class
        {
            return CreateFSM(string.Empty, owner, string.Empty, states);
        }
        
        // 创建 FSM
        public IFSM<T> CreateFSM<T>(T owner, string fsmGroupName, IList<FSMState<T>> states) where T : class
        {
            return CreateFSM(string.Empty, owner, fsmGroupName, states);
        }
        
        // 创建 FSM
        public IFSM<T> CreateFSM<T>(T owner, string fsmGroupName, params FSMState<T>[] states) where T : class
        {
            return CreateFSM(string.Empty, owner, fsmGroupName, states);
        }
        
        // 创建 FSM
        public IFSM<T> CreateFSM<T>(string name, T owner, IList<FSMState<T>> states) where T : class
        {
            return CreateFSM<T>(name, owner, string.Empty, states);
        }
        
        // 创建 FSM
        public IFSM<T> CreateFSM<T>(string name, T owner, params FSMState<T>[] states) where T : class
        {
            return CreateFSM<T>(name, owner, string.Empty, states);
        }
        
        // 创建 FSM
        public IFSM<T> CreateFSM<T>(string name, T owner, Blackboard blackboard, IList<FSMState<T>> states) where T : class
        {
            return CreateFSM<T>(name, owner, string.Empty, blackboard, states);
        }
        
        // 创建 FSM
        public IFSM<T> CreateFSM<T>(string name, T owner, string fsmGroupName, IList<FSMState<T>> states) where T : class
        {
            return CreateFSM(name, owner, fsmGroupName, null, states);
        }
        
        // 创建 FSM
        public IFSM<T> CreateFSM<T>(string name, T owner, string fsmGroupName, Blackboard blackboard, IList<FSMState<T>> states) where T : class
        {
            // 主表统一管理查询、轮询和销毁，分组只保留同一实例的索引。
            var key = new TypeStringPair(typeof(T), name);
            if (fsmDict.ContainsKey(key))
                throw new ArgumentException($"FSMManager : FSM {typeof(T)} 已存在");
            var fsm = FSM<T>.Create(name, owner, blackboard, states);
            fsmDict.Add(key, fsm);
            if (!string.IsNullOrEmpty(fsmGroupName)) GetOrCreateGroup(fsmGroupName).AddFSM(key, fsm);
            return fsm;
        }

        private FSMGroup GetOrCreateGroup(string name)
        {
            if (!fsmGroupDict.TryGetValue(name, out var group))
            {
                group = ReferencePool.Acquire<FSMGroup>();
                group.GroupName = name;
                fsmGroupDict.Add(name, group);
            }
            return group;
        }

        // 创建 FSM
        public IFSM<T> CreateFSM<T>(string name, T owner, string fsmGroupName, params FSMState<T>[] states) where T : class
        {
            return CreateFSM(name, owner, fsmGroupName, null, states);
        }
        
        // 创建 FSM
        public IFSM<T> CreateFSM<T>(string name, T owner, string fsmGroupName, Blackboard blackboard, params FSMState<T>[] states) where T : class
        {
            return CreateFSM(name, owner, fsmGroupName, blackboard, (IList<FSMState<T>>)states);
        }

        // 销毁 FSM
        public void DestoryFSM<T>(string name = "") where T : class
        {
            DestoryFSM(typeof(T), name);
        }
        
        // 销毁 FSM
        public void DestoryFSM(Type type, string name = "")
        {
            var key = new TypeStringPair(type, name);
            if (!fsmDict.TryRemove(key, out var fsm)) return;
            if (!string.IsNullOrEmpty(fsm.GroupName))
                fsmGroupDict[fsm.GroupName].RemoveFSM(key);
            // 必须在归还对象之前失效快照，防止同一帧从池中取出的新状态机被提前轮询。
            for (int i = 0; i < fsmCache.Count; i++)
            {
                if (ReferenceEquals(fsmCache[i], fsm)) fsmCache[i] = null;
            }
            fsm.Shutdown();
        }

        // 查找 FSM 群组
        public bool PeekFSMGroup(string fsmGroupName, out IFSMGroup fsmGroup)
        {
            var rst = fsmGroupDict.TryGetValue(fsmGroupName, out var group);
            fsmGroup = group;
            return rst;
        }
        
        // 移除 FSM 群组
        public void RemoveFSMGroup(string fsmGroupName)
        {
            if (!fsmGroupDict.TryRemove(fsmGroupName, out var fsmGroup))
                return;
            var dict = fsmGroup.FSMDict;
            foreach (var fsm in dict)
            {
                fsm.Value.GroupName = string.Empty;
            }
            ReferencePool.Release(fsmGroup);
        }
        
        // 检查是否存在 FSM 群组
        public bool HasFSMGroup(string fsmGroupName)
        {
            return fsmGroupDict.ContainsKey(fsmGroupName);
        }
        
        // 设置 FSM 群组
        public void SetFSMGroup<T>(string name, string fsmGroupName) where T : class
        {
            var fsmKey = new TypeStringPair(typeof(T), name);
            if (!fsmDict.TryGetValue(fsmKey, out var fsm) || fsm.GroupName == fsmGroupName) return;
            if (!string.IsNullOrEmpty(fsm.GroupName))
                fsmGroupDict[fsm.GroupName].RemoveFSM(fsmKey);
            if (!string.IsNullOrEmpty(fsmGroupName))
                GetOrCreateGroup(fsmGroupName).AddFSM(fsmKey, fsm);
        }
        
        // 设置 FSM 群组
        public void SetFSMGroup<T>(string fsmGroupName) where T : class
        {
            SetFSMGroup<T>(string.Empty, fsmGroupName);
        }
        
        // 销毁所有 FSM
        public void DestoryAllFSM()
        {
            var removed = fsmDict.Values.ToArray();
            fsmDict.Clear();
            for (int i = 0; i < fsmCache.Count; i++) fsmCache[i] = null;
            foreach (var group in fsmGroupDict.Values) ReferencePool.Release(group);
            fsmGroupDict.Clear();
            foreach (var fsm in removed) fsm.Shutdown();
        }
        
        // 在初始化时调用
        public void OnInit(object createParam)
        {
            fsmGroupDict = new Dictionary<string, FSMGroup>();
            fsmDict = new Dictionary<TypeStringPair, FSMBase>();
        }

        // 在更新时调用
        public void OnUpdate() => Refresh(fsm => fsm.OnRefresh());

        public void OnLateUpdate() => Refresh(fsm => fsm.OnLateRefresh());

        public void OnFixedUpdate() => Refresh(fsm => fsm.OnFixedRefresh());

        private void Refresh(Action<FSMBase> tick)
        {
            // 每次只遍历进入时存在的状态机。嵌套轮询使用同一缓存的不同区间。
            int start = fsmCache.Count;
            fsmCache.AddRange(fsmDict.Values);
            int end = fsmCache.Count;
            try
            {
                for (int i = start; i < end; i++)
                {
                    var fsm = fsmCache[i];
                    if (fsm != null) tick(fsm);
                }
            }
            finally
            {
                fsmCache.RemoveRange(start, end - start);
            }
        }

        public void OnTermination()
        {
            DestoryAllFSM();
            fsmDict = null;
            fsmGroupDict = null;
            base.Destroy();
        }
    }
}