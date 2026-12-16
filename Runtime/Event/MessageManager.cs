using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace F8Framework.Core
{
    public class MessageManager : ModuleSingletonMono<MessageManager>, IMessageManager, IModule
    {
        private const int MaxAsyncDispatchPerFrame = 1;
        internal Dictionary<int, List<IEventDataBase>> events = new Dictionary<int, List<IEventDataBase>>();
        private readonly List<IEventDataBase> delects = new List<IEventDataBase>();
        internal HashSet<IEventDataBase> callStack = new HashSet<IEventDataBase>();
        internal Dictionary<int, Queue<IEventDataBase>> dispatchInvokes = new Dictionary<int, Queue<IEventDataBase>>();
        private readonly Queue<AsyncDispatchTask> _asyncDispatchTasks = new Queue<AsyncDispatchTask>();
        private readonly HashSet<IEventDataBase> _asyncInvokingCallStack = new HashSet<IEventDataBase>();
        private Coroutine _asyncDispatchCoroutine;

        private sealed class AsyncDispatchTask
        {
            public Queue<IEventDataBase> Targets;
            public Action<IEventDataBase> Invoker;
        }

        private void MessageLoop(string debugInfo)
        {
            LogF8.LogError("消息死循环：{0}", debugInfo);
        }

        private void NotActionLog(string eventId, string actionName)
        {
            LogF8.LogEvent("函数不存在：【{0}】【{1}】", eventId, actionName);
        }

        private void NotListenerLog(string debugInfo)
        {
            LogF8.LogEvent("监听者不存在：{0}", debugInfo);
        }

        private void NotEventLogDispatch(string eventId)
        {
            LogF8.LogEvent("没有创建监听，接收到事件：【{0}】", eventId);
        }

        private void NotEventLogRemove(string eventId)
        {
            LogF8.LogEvent("没有创建监听，移除监听：【{0}】", eventId);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
            {
                DispatchEvent(MessageEvent.ApplicationFocus);
            }
            else
            {
                DispatchEvent(MessageEvent.NotApplicationFocus);
            }
        }

        private void OnApplicationQuit()
        {
            DispatchEvent(MessageEvent.ApplicationQuit);
        }

        private bool IsInCallStack(IEventDataBase eventData)
        {
            return callStack.Contains(eventData) || _asyncInvokingCallStack.Contains(eventData);
        }

        private Queue<IEventDataBase> GetOrCreateDispatchQueue(int eventId)
        {
            if (!dispatchInvokes.TryGetValue(eventId, out var queue))
            {
                queue = new Queue<IEventDataBase>();
                dispatchInvokes[eventId] = queue;
            }

            return queue;
        }

        private List<IEventDataBase> GetOrCreateEventList(int eventId)
        {
            if (!events.TryGetValue(eventId, out var eventList))
            {
                eventList = new List<IEventDataBase>();
                events[eventId] = eventList;
            }

            return eventList;
        }

        private void AddEventListenerInternal(int eventId, IEventDataBase eventData)
        {
            var eventList = GetOrCreateEventList(eventId);
            if (eventList.Contains(eventData))
            {
                LogF8.LogEvent("【{0}】不能允许存在重复的事件处理函数。", eventId);
                return;
            }

            eventList.Add(eventData);
        }

        private void RemoveEventListenerInternal<TEventData>(int eventId, Func<TEventData, bool> predicate, string actionName = null)
            where TEventData : class, IEventDataBase
        {
            if (!events.TryGetValue(eventId, out var eventList))
            {
                NotEventLogRemove(eventId.ToString());
                return;
            }

            if (eventList.Count == 0)
            {
                if (!string.IsNullOrEmpty(actionName))
                {
                    NotActionLog(eventId.ToString(), actionName);
                }
                return;
            }

            delects.Clear();

            foreach (var itemObj in eventList)
            {
                if (itemObj is TEventData eventData && predicate(eventData))
                {
                    if (eventData is EventDataBase eventDataBase)
                    {
                        eventDataBase.Handle = null;
                    }
                    delects.Add(itemObj);
                }
            }

            foreach (var deletion in delects)
            {
                eventList.Remove(deletion);
            }

            delects.Clear();
        }

        private Queue<IEventDataBase> CollectDispatchTargets(int eventId)
        {
            if (!events.TryGetValue(eventId, out var eventDatas))
            {
                NotEventLogDispatch(eventId.ToString());
                return null;
            }

            var queue = new Queue<IEventDataBase>();

            foreach (var obj in eventDatas)
            {
                if (IsInCallStack(obj))
                {
                    MessageLoop(obj.LogDebugInfo());
                    continue;
                }

                if (obj.EventDataShouldBeInvoked())
                {
                    queue.Enqueue(obj);
                }
                else
                {
                    NotListenerLog(obj.LogDebugInfo());
                }
            }

            return queue;
        }

        private void InvokeEventData(IEventDataBase eventDataBase)
        {
            if (eventDataBase is IInvokableEventData eventData)
            {
                eventData.Invoke();
            }
        }

        private void InvokeEventData<T1>(IEventDataBase eventDataBase, T1 arg1)
        {
            if (eventDataBase is IInvokableEventData<T1> eventData)
            {
                eventData.Invoke(arg1);
            }
        }

        private void InvokeEventData<T1, T2>(IEventDataBase eventDataBase, T1 arg1, T2 arg2)
        {
            if (eventDataBase is IInvokableEventData<T1, T2> eventData)
            {
                eventData.Invoke(arg1, arg2);
            }
        }

        private void InvokeEventData<T1, T2, T3>(IEventDataBase eventDataBase, T1 arg1, T2 arg2, T3 arg3)
        {
            if (eventDataBase is IInvokableEventData<T1, T2, T3> eventData)
            {
                eventData.Invoke(arg1, arg2, arg3);
            }
        }

        private void InvokeEventData<T1, T2, T3, T4>(IEventDataBase eventDataBase, T1 arg1, T2 arg2, T3 arg3, T4 arg4)
        {
            if (eventDataBase is IInvokableEventData<T1, T2, T3, T4> eventData)
            {
                eventData.Invoke(arg1, arg2, arg3, arg4);
            }
        }

        private void InvokeEventData<T1, T2, T3, T4, T5>(IEventDataBase eventDataBase, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5)
        {
            if (eventDataBase is IInvokableEventData<T1, T2, T3, T4, T5> eventData)
            {
                eventData.Invoke(arg1, arg2, arg3, arg4, arg5);
            }
        }

        private void InvokeEventData<T1, T2, T3, T4, T5, T6>(IEventDataBase eventDataBase, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6)
        {
            if (eventDataBase is IInvokableEventData<T1, T2, T3, T4, T5, T6> eventData)
            {
                eventData.Invoke(arg1, arg2, arg3, arg4, arg5, arg6);
            }
        }

        private void InvokeEventData<T1, T2, T3, T4, T5, T6, T7>(IEventDataBase eventDataBase, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7)
        {
            if (eventDataBase is IInvokableEventData<T1, T2, T3, T4, T5, T6, T7> eventData)
            {
                eventData.Invoke(arg1, arg2, arg3, arg4, arg5, arg6, arg7);
            }
        }

        private Coroutine EnqueueAsyncDispatch(int eventId, Action<IEventDataBase> invoker)
        {
            var queue = CollectDispatchTargets(eventId);
            if (queue == null)
            {
                return _asyncDispatchCoroutine;
            }

            if (queue.Count == 0)
            {
                return _asyncDispatchCoroutine;
            }

            _asyncDispatchTasks.Enqueue(new AsyncDispatchTask
            {
                Targets = queue,
                Invoker = invoker
            });

            // StartCoroutine 会同步执行第一个回调，此时协程句柄尚未返回。
            if (_asyncDispatchCoroutine == null && _asyncInvokingCallStack.Count == 0)
            {
                _asyncDispatchCoroutine = StartCoroutine(ProcessAsyncDispatchQueue());
            }

            return _asyncDispatchCoroutine;
        }

        private IEnumerator ProcessAsyncDispatchQueue()
        {
            while (_asyncDispatchTasks.Count > 0)
            {
                int dispatchCount = 0;

                while (_asyncDispatchTasks.Count > 0 && dispatchCount < MaxAsyncDispatchPerFrame)
                {
                    var task = _asyncDispatchTasks.Peek();
                    var eventData = task.Targets.Dequeue();
                    if (task.Targets.Count == 0) _asyncDispatchTasks.Dequeue();
                    if (eventData.EventDataShouldBeInvoked())
                    {
                        _asyncInvokingCallStack.Add(eventData);
                        try
                        {
                            task.Invoker?.Invoke(eventData);
                        }
                        catch (Exception e)
                        {
                            // 异步回调的异常仍需上报，但不能让唯一的分发协程中断。
                            Debug.LogException(e);
                        }
                        finally
                        {
                            _asyncInvokingCallStack.Remove(eventData);
                        }
                    }
                    else
                    {
                        NotListenerLog(eventData.LogDebugInfo());
                    }

                    dispatchCount++;
                }

                if (_asyncDispatchTasks.Count > 0)
                {
                    yield return null;
                }
            }

            _asyncDispatchCoroutine = null;
        }

        private void StopAsyncDispatch()
        {
            _asyncDispatchTasks.Clear();
            // 回调中清空时，让当前协程自行结束或继续处理回调新加入的任务。
            if (_asyncInvokingCallStack.Count > 0) return;

            if (_asyncDispatchCoroutine != null)
            {
                StopCoroutine(_asyncDispatchCoroutine);
                _asyncDispatchCoroutine = null;
            }
        }

        public void AddEventListener<T>(T eventName, Action listener, object handle) where T : Enum, IConvertible
        {
            AddEventListener((int)(object)eventName, listener, handle);
        }

        public void AddEventListener(int eventId, Action listener, object handle)
        {
            AddEventListenerInternal(eventId, new EventData(eventId, listener, handle));
        }

        public void AddEventListener<T, T1>(T eventName, Action<T1> listener, object handle) where T : Enum, IConvertible
        {
            AddEventListener((int)(object)eventName, listener, handle);
        }

        public void AddEventListener<T1>(int eventId, Action<T1> listener, object handle)
        {
            AddEventListenerInternal(eventId, new EventData<T1>(eventId, listener, handle));
        }

        public void AddEventListener<T, T1, T2>(T eventName, Action<T1, T2> listener, object handle) where T : Enum, IConvertible
        {
            AddEventListener((int)(object)eventName, listener, handle);
        }

        public void AddEventListener<T1, T2>(int eventId, Action<T1, T2> listener, object handle)
        {
            AddEventListenerInternal(eventId, new EventData<T1, T2>(eventId, listener, handle));
        }

        public void AddEventListener<T, T1, T2, T3>(T eventName, Action<T1, T2, T3> listener, object handle) where T : Enum, IConvertible
        {
            AddEventListener((int)(object)eventName, listener, handle);
        }

        public void AddEventListener<T1, T2, T3>(int eventId, Action<T1, T2, T3> listener, object handle)
        {
            AddEventListenerInternal(eventId, new EventData<T1, T2, T3>(eventId, listener, handle));
        }

        public void AddEventListener<T, T1, T2, T3, T4>(T eventName, Action<T1, T2, T3, T4> listener, object handle) where T : Enum, IConvertible
        {
            AddEventListener((int)(object)eventName, listener, handle);
        }

        public void AddEventListener<T1, T2, T3, T4>(int eventId, Action<T1, T2, T3, T4> listener, object handle)
        {
            AddEventListenerInternal(eventId, new EventData<T1, T2, T3, T4>(eventId, listener, handle));
        }

        public void AddEventListener<T, T1, T2, T3, T4, T5>(T eventName, Action<T1, T2, T3, T4, T5> listener, object handle) where T : Enum, IConvertible
        {
            AddEventListener((int)(object)eventName, listener, handle);
        }

        public void AddEventListener<T1, T2, T3, T4, T5>(int eventId, Action<T1, T2, T3, T4, T5> listener, object handle)
        {
            AddEventListenerInternal(eventId, new EventData<T1, T2, T3, T4, T5>(eventId, listener, handle));
        }

        public void AddEventListener<T, T1, T2, T3, T4, T5, T6>(T eventName, Action<T1, T2, T3, T4, T5, T6> listener, object handle) where T : Enum, IConvertible
        {
            AddEventListener((int)(object)eventName, listener, handle);
        }

        public void AddEventListener<T1, T2, T3, T4, T5, T6>(int eventId, Action<T1, T2, T3, T4, T5, T6> listener, object handle)
        {
            AddEventListenerInternal(eventId, new EventData<T1, T2, T3, T4, T5, T6>(eventId, listener, handle));
        }

        public void AddEventListener<T, T1, T2, T3, T4, T5, T6, T7>(T eventName, Action<T1, T2, T3, T4, T5, T6, T7> listener, object handle) where T : Enum, IConvertible
        {
            AddEventListener((int)(object)eventName, listener, handle);
        }

        public void AddEventListener<T1, T2, T3, T4, T5, T6, T7>(int eventId, Action<T1, T2, T3, T4, T5, T6, T7> listener, object handle)
        {
            AddEventListenerInternal(eventId, new EventData<T1, T2, T3, T4, T5, T6, T7>(eventId, listener, handle));
        }

        public void RemoveEventListener<T>(T eventName, Action listener, object handle = null) where T : Enum, IConvertible
        {
            RemoveEventListener((int)(object)eventName, listener, handle);
        }

        public void RemoveEventListener(int eventId, Action listener, object handle = null)
        {
            RemoveEventListenerInternal<EventData>(eventId, eventData => eventData.Listener == listener && eventData.Handle == handle, listener?.Method.Name);
        }

        public void RemoveEventListener<T, T1>(T eventName, Action<T1> listener, object handle = null) where T : Enum, IConvertible
        {
            RemoveEventListener((int)(object)eventName, listener, handle);
        }

        public void RemoveEventListener<T1>(int eventId, Action<T1> listener, object handle = null)
        {
            RemoveEventListenerInternal<EventData<T1>>(eventId, eventData => eventData.Listener == listener && eventData.Handle == handle, listener?.Method.Name);
        }

        public void RemoveEventListener<T, T1, T2>(T eventName, Action<T1, T2> listener, object handle = null) where T : Enum, IConvertible
        {
            RemoveEventListener((int)(object)eventName, listener, handle);
        }

        public void RemoveEventListener<T1, T2>(int eventId, Action<T1, T2> listener, object handle = null)
        {
            RemoveEventListenerInternal<EventData<T1, T2>>(eventId, eventData => eventData.Listener == listener && eventData.Handle == handle, listener?.Method.Name);
        }

        public void RemoveEventListener<T, T1, T2, T3>(T eventName, Action<T1, T2, T3> listener, object handle = null) where T : Enum, IConvertible
        {
            RemoveEventListener((int)(object)eventName, listener, handle);
        }

        public void RemoveEventListener<T1, T2, T3>(int eventId, Action<T1, T2, T3> listener, object handle = null)
        {
            RemoveEventListenerInternal<EventData<T1, T2, T3>>(eventId, eventData => eventData.Listener == listener && eventData.Handle == handle, listener?.Method.Name);
        }

        public void RemoveEventListener<T, T1, T2, T3, T4>(T eventName, Action<T1, T2, T3, T4> listener, object handle = null) where T : Enum, IConvertible
        {
            RemoveEventListener((int)(object)eventName, listener, handle);
        }

        public void RemoveEventListener<T1, T2, T3, T4>(int eventId, Action<T1, T2, T3, T4> listener, object handle = null)
        {
            RemoveEventListenerInternal<EventData<T1, T2, T3, T4>>(eventId, eventData => eventData.Listener == listener && eventData.Handle == handle, listener?.Method.Name);
        }

        public void RemoveEventListener<T, T1, T2, T3, T4, T5>(T eventName, Action<T1, T2, T3, T4, T5> listener, object handle = null) where T : Enum, IConvertible
        {
            RemoveEventListener((int)(object)eventName, listener, handle);
        }

        public void RemoveEventListener<T1, T2, T3, T4, T5>(int eventId, Action<T1, T2, T3, T4, T5> listener, object handle = null)
        {
            RemoveEventListenerInternal<EventData<T1, T2, T3, T4, T5>>(eventId, eventData => eventData.Listener == listener && eventData.Handle == handle, listener?.Method.Name);
        }

        public void RemoveEventListener<T, T1, T2, T3, T4, T5, T6>(T eventName, Action<T1, T2, T3, T4, T5, T6> listener, object handle = null) where T : Enum, IConvertible
        {
            RemoveEventListener((int)(object)eventName, listener, handle);
        }

        public void RemoveEventListener<T1, T2, T3, T4, T5, T6>(int eventId, Action<T1, T2, T3, T4, T5, T6> listener, object handle = null)
        {
            RemoveEventListenerInternal<EventData<T1, T2, T3, T4, T5, T6>>(eventId, eventData => eventData.Listener == listener && eventData.Handle == handle, listener?.Method.Name);
        }

        public void RemoveEventListener<T, T1, T2, T3, T4, T5, T6, T7>(T eventName, Action<T1, T2, T3, T4, T5, T6, T7> listener, object handle = null) where T : Enum, IConvertible
        {
            RemoveEventListener((int)(object)eventName, listener, handle);
        }

        public void RemoveEventListener<T1, T2, T3, T4, T5, T6, T7>(int eventId, Action<T1, T2, T3, T4, T5, T6, T7> listener, object handle = null)
        {
            RemoveEventListenerInternal<EventData<T1, T2, T3, T4, T5, T6, T7>>(eventId, eventData => eventData.Listener == listener && eventData.Handle == handle, listener?.Method.Name);
        }

        public void RemoveEventListener<T>(T eventName)
        {
            RemoveEventListener((int)(object)eventName);
        }

        public void RemoveEventListener(int eventId)
        {
            if (events.ContainsKey(eventId) && events[eventId].Count > 0)
            {
                events.Remove(eventId);
            }
        }

        public void DispatchEvent<T>(T eventName) where T : Enum, IConvertible
        {
            DispatchEvent((int)(object)eventName);
        }

        public void DispatchEvent(int eventId)
        {
            var queue = CollectDispatchTargets(eventId);
            if (queue == null)
            {
                return;
            }

            while (queue.Count > 0)
            {
                var obj = queue.Dequeue();
                callStack.Add(obj);
                try { InvokeEventData(obj); }
                finally { callStack.Remove(obj); }
            }
        }

        public Coroutine DispatchEventAsync<T>(T eventName) where T : Enum, IConvertible
        {
            return DispatchEventAsync((int)(object)eventName);
        }

        public Coroutine DispatchEventAsync(int eventId)
        {
            return EnqueueAsyncDispatch(eventId, InvokeEventData);
        }

        public void DispatchEvent<T, T1>(T eventName, T1 arg1) where T : Enum, IConvertible
        {
            DispatchEvent((int)(object)eventName, arg1);
        }

        public void DispatchEvent<T1>(int eventId, T1 arg1)
        {
            var queue = CollectDispatchTargets(eventId);
            if (queue == null)
            {
                return;
            }

            while (queue.Count > 0)
            {
                var obj = queue.Dequeue();
                callStack.Add(obj);
                try { InvokeEventData(obj, arg1); }
                finally { callStack.Remove(obj); }
            }
        }

        public Coroutine DispatchEventAsync<T, T1>(T eventName, T1 arg1) where T : Enum, IConvertible
        {
            return DispatchEventAsync((int)(object)eventName, arg1);
        }

        public Coroutine DispatchEventAsync<T1>(int eventId, T1 arg1)
        {
            return EnqueueAsyncDispatch(eventId, eventData => InvokeEventData(eventData, arg1));
        }

        public void DispatchEvent<T, T1, T2>(T eventName, T1 arg1, T2 arg2) where T : Enum, IConvertible
        {
            DispatchEvent((int)(object)eventName, arg1, arg2);
        }

        public void DispatchEvent<T1, T2>(int eventId, T1 arg1, T2 arg2)
        {
            var queue = CollectDispatchTargets(eventId);
            if (queue == null)
            {
                return;
            }

            while (queue.Count > 0)
            {
                var obj = queue.Dequeue();
                callStack.Add(obj);
                try { InvokeEventData(obj, arg1, arg2); }
                finally { callStack.Remove(obj); }
            }
        }

        public Coroutine DispatchEventAsync<T, T1, T2>(T eventName, T1 arg1, T2 arg2) where T : Enum, IConvertible
        {
            return DispatchEventAsync((int)(object)eventName, arg1, arg2);
        }

        public Coroutine DispatchEventAsync<T1, T2>(int eventId, T1 arg1, T2 arg2)
        {
            return EnqueueAsyncDispatch(eventId, eventData => InvokeEventData(eventData, arg1, arg2));
        }

        public void DispatchEvent<T, T1, T2, T3>(T eventName, T1 arg1, T2 arg2, T3 arg3) where T : Enum, IConvertible
        {
            DispatchEvent((int)(object)eventName, arg1, arg2, arg3);
        }

        public void DispatchEvent<T1, T2, T3>(int eventId, T1 arg1, T2 arg2, T3 arg3)
        {
            var queue = CollectDispatchTargets(eventId);
            if (queue == null)
            {
                return;
            }

            while (queue.Count > 0)
            {
                var obj = queue.Dequeue();
                callStack.Add(obj);
                try { InvokeEventData(obj, arg1, arg2, arg3); }
                finally { callStack.Remove(obj); }
            }
        }

        public Coroutine DispatchEventAsync<T, T1, T2, T3>(T eventName, T1 arg1, T2 arg2, T3 arg3) where T : Enum, IConvertible
        {
            return DispatchEventAsync((int)(object)eventName, arg1, arg2, arg3);
        }

        public Coroutine DispatchEventAsync<T1, T2, T3>(int eventId, T1 arg1, T2 arg2, T3 arg3)
        {
            return EnqueueAsyncDispatch(eventId, eventData => InvokeEventData(eventData, arg1, arg2, arg3));
        }

        public void DispatchEvent<T, T1, T2, T3, T4>(T eventName, T1 arg1, T2 arg2, T3 arg3, T4 arg4) where T : Enum, IConvertible
        {
            DispatchEvent((int)(object)eventName, arg1, arg2, arg3, arg4);
        }

        public void DispatchEvent<T1, T2, T3, T4>(int eventId, T1 arg1, T2 arg2, T3 arg3, T4 arg4)
        {
            var queue = CollectDispatchTargets(eventId);
            if (queue == null)
            {
                return;
            }

            while (queue.Count > 0)
            {
                var obj = queue.Dequeue();
                callStack.Add(obj);
                try { InvokeEventData(obj, arg1, arg2, arg3, arg4); }
                finally { callStack.Remove(obj); }
            }
        }

        public Coroutine DispatchEventAsync<T, T1, T2, T3, T4>(T eventName, T1 arg1, T2 arg2, T3 arg3, T4 arg4) where T : Enum, IConvertible
        {
            return DispatchEventAsync((int)(object)eventName, arg1, arg2, arg3, arg4);
        }

        public Coroutine DispatchEventAsync<T1, T2, T3, T4>(int eventId, T1 arg1, T2 arg2, T3 arg3, T4 arg4)
        {
            return EnqueueAsyncDispatch(eventId, eventData => InvokeEventData(eventData, arg1, arg2, arg3, arg4));
        }

        public void DispatchEvent<T, T1, T2, T3, T4, T5>(T eventName, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5) where T : Enum, IConvertible
        {
            DispatchEvent((int)(object)eventName, arg1, arg2, arg3, arg4, arg5);
        }

        public void DispatchEvent<T1, T2, T3, T4, T5>(int eventId, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5)
        {
            var queue = CollectDispatchTargets(eventId);
            if (queue == null)
            {
                return;
            }

            while (queue.Count > 0)
            {
                var obj = queue.Dequeue();
                callStack.Add(obj);
                try { InvokeEventData(obj, arg1, arg2, arg3, arg4, arg5); }
                finally { callStack.Remove(obj); }
            }
        }

        public Coroutine DispatchEventAsync<T, T1, T2, T3, T4, T5>(T eventName, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5) where T : Enum, IConvertible
        {
            return DispatchEventAsync((int)(object)eventName, arg1, arg2, arg3, arg4, arg5);
        }

        public Coroutine DispatchEventAsync<T1, T2, T3, T4, T5>(int eventId, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5)
        {
            return EnqueueAsyncDispatch(eventId, eventData => InvokeEventData(eventData, arg1, arg2, arg3, arg4, arg5));
        }

        public void DispatchEvent<T, T1, T2, T3, T4, T5, T6>(T eventName, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6) where T : Enum, IConvertible
        {
            DispatchEvent((int)(object)eventName, arg1, arg2, arg3, arg4, arg5, arg6);
        }

        public void DispatchEvent<T1, T2, T3, T4, T5, T6>(int eventId, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6)
        {
            var queue = CollectDispatchTargets(eventId);
            if (queue == null)
            {
                return;
            }

            while (queue.Count > 0)
            {
                var obj = queue.Dequeue();
                callStack.Add(obj);
                try { InvokeEventData(obj, arg1, arg2, arg3, arg4, arg5, arg6); }
                finally { callStack.Remove(obj); }
            }
        }

        public Coroutine DispatchEventAsync<T, T1, T2, T3, T4, T5, T6>(T eventName, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6) where T : Enum, IConvertible
        {
            return DispatchEventAsync((int)(object)eventName, arg1, arg2, arg3, arg4, arg5, arg6);
        }

        public Coroutine DispatchEventAsync<T1, T2, T3, T4, T5, T6>(int eventId, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6)
        {
            return EnqueueAsyncDispatch(eventId, eventData => InvokeEventData(eventData, arg1, arg2, arg3, arg4, arg5, arg6));
        }

        public void DispatchEvent<T, T1, T2, T3, T4, T5, T6, T7>(T eventName, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7) where T : Enum, IConvertible
        {
            DispatchEvent((int)(object)eventName, arg1, arg2, arg3, arg4, arg5, arg6, arg7);
        }

        public void DispatchEvent<T1, T2, T3, T4, T5, T6, T7>(int eventId, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7)
        {
            var queue = CollectDispatchTargets(eventId);
            if (queue == null)
            {
                return;
            }

            while (queue.Count > 0)
            {
                var obj = queue.Dequeue();
                callStack.Add(obj);
                try { InvokeEventData(obj, arg1, arg2, arg3, arg4, arg5, arg6, arg7); }
                finally { callStack.Remove(obj); }
            }
        }

        public Coroutine DispatchEventAsync<T, T1, T2, T3, T4, T5, T6, T7>(T eventName, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7) where T : Enum, IConvertible
        {
            return DispatchEventAsync((int)(object)eventName, arg1, arg2, arg3, arg4, arg5, arg6, arg7);
        }

        public Coroutine DispatchEventAsync<T1, T2, T3, T4, T5, T6, T7>(int eventId, T1 arg1, T2 arg2, T3 arg3, T4 arg4, T5 arg5, T6 arg6, T7 arg7)
        {
            return EnqueueAsyncDispatch(eventId, eventData => InvokeEventData(eventData, arg1, arg2, arg3, arg4, arg5, arg6, arg7));
        }

        public void Clear()
        {
            StopAsyncDispatch();
            events.Clear();
            delects.Clear();
            callStack.Clear();
            dispatchInvokes.Clear();
        }

        public void OnInit(object createParam)
        {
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
            Clear();
            Destroy(gameObject);
        }
    }
}
