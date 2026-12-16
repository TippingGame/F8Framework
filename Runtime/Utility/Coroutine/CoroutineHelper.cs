using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace F8Framework.Core
{
    [DisallowMultipleComponent]
    public class CoroutineHelper : MonoBehaviour
    {
        class DelayTask : IEquatable<DelayTask>, IReference
        {
            public long TaskId;
            public float Delay;
            public float CurrentTime;
            public Action Action;

            public bool Equals(DelayTask other)
            {
                return other.TaskId == this.TaskId;
            }

            public void Clear()
            {
                TaskId = -1;
                Delay = 0;
                CurrentTime = 0;
                Action = null;
            }
        }

        class ConditionTask : IEquatable<ConditionTask>, IReference
        {
            public long TaskId;
            public float Timeout;
            public float CurrentTime;
            public Func<bool> Condition;
            public Action Action;

            public bool Equals(ConditionTask other)
            {
                return other.TaskId == this.TaskId;
            }

            public void Clear()
            {
                TaskId = -1;
                Timeout = 0;
                CurrentTime = 0;
                Condition = null;
                Action = null;
            }
        }

        class CoroutineTask : IReference
        {
            public IEnumerator Enumerator;
            public Action<Coroutine> Callback;
            public long TaskId;

            public void Clear()
            {
                TaskId = -1;
                Enumerator = null;
                Callback = null;
            }
        }

        readonly Queue<CoroutineTask> routines = new Queue<CoroutineTask>();
        static long taskIndex = 0;
        readonly Dictionary<long, DelayTask> delayTaskDict = new Dictionary<long, DelayTask>();
        readonly List<DelayTask> delayTaskList = new List<DelayTask>();
        readonly List<long> taskIds = new List<long>();

        readonly Dictionary<long, ConditionTask> conditionTaskDict = new Dictionary<long, ConditionTask>();
        readonly List<ConditionTask> conditionTaskList = new List<ConditionTask>();

        readonly Dictionary<long, Action> coroutineActions = new Dictionary<long, Action>();
        readonly Queue<long> coroutineActionIds = new Queue<long>();

        /// <summary>
        /// 加入延迟任务
        /// </summary>
        /// <param name="delay">延迟时间，delay>=0</param>
        /// <param name="action">触发的事件</param>
        /// <returns>任务Id</returns>
        public long AddDelayTask(float delay, Action action)
        {
            if (delay < 0)
                delay = 0;
            var taskId = GenerateTaskId();
            var delayTask = ReferencePool.Acquire<DelayTask>();
            delayTask.TaskId = taskId;
            delayTask.CurrentTime = 0;
            delayTask.Delay = delay;
            delayTask.Action = action;

            delayTaskList.Add(delayTask);
            delayTaskDict.Add(delayTask.TaskId, delayTask);
            return delayTask.TaskId;
        }

        /// <summary>
        /// 添加条件任务。包含超时机制，超时自动抛弃任务，不触发。
        /// </summary>
        /// <param name="condition">触发条件，返回值为true时触发action</param>
        /// <param name="action">执行回调函数</param>
        /// <param name="timeout">超时时间，默认int.MaxValue，超时自动抛弃任务</param>
        /// <returns>任务Id</returns>
        public long AddConditionTask(Func<bool> condition, Action action, float timeout)
        {
            if (timeout <= 0)
                timeout = 0;
            var taskId = GenerateTaskId();
            var conditionTask = ReferencePool.Acquire<ConditionTask>();
            conditionTask.TaskId = taskId;
            conditionTask.Timeout = timeout;
            conditionTask.CurrentTime = 0;
            conditionTask.Condition = condition;
            conditionTask.Action = action;

            conditionTaskList.Add(conditionTask);
            conditionTaskDict.Add(conditionTask.TaskId, conditionTask);
            return conditionTask.TaskId;
        }

        /// <summary>
        /// 移除延迟任务，已触发的则自动移除
        /// </summary>
        /// <param name="taskId">任务Id</param>
        public void RemoveDelayTask(long taskId)
        {
            if (delayTaskDict.TryRemove(taskId, out var task))
            {
                delayTaskList.Remove(task);
                ReferencePool.Release(task);
            }
        }

        /// <summary>
        /// 移除条件任务
        /// </summary>
        /// <param name="taskId">任务Id</param>
        public void RemoveConditionTask(long taskId)
        {
            if (conditionTaskDict.TryRemove(taskId, out var task))
            {
                conditionTaskList.Remove(task);
                ReferencePool.Release(task);
            }
        }

        public void StopAllDelayTask()
        {
            var length = delayTaskList.Count;
            for (int i = 0; i < length; i++)
            {
                var task = delayTaskList[i];
                ReferencePool.Release(task);
            }

            delayTaskList.Clear();
            delayTaskDict.Clear();
        }

        public void StopAllConditionTask()
        {
            var length = conditionTaskList.Count;
            for (int i = 0; i < length; i++)
            {
                var task = conditionTaskList[i];
                ReferencePool.Release(task);
            }

            conditionTaskList.Clear();
            conditionTaskDict.Clear();
        }

        /// <summary>
        /// 添加协程任务，每个任务之间完成会相隔一帧
        /// </summary>
        /// <param name="action">事件</param>
        /// <returns>任务Id</returns>
        public long AddCoroutineActionTask(Action action)
        {
            var taskId = GenerateTaskId();
            coroutineActions.Add(taskId, action);
            coroutineActionIds.Enqueue(taskId);
            return taskId;
        }

        /// <summary>
        /// 移除任务
        /// </summary>
        /// <param name="taskId">任务Id</param>
        public void RemoveCoroutineActionTask(long taskId)
        {
            coroutineActions.Remove(taskId);
        }

        /// <summary>
        /// 停止所有协程事件任务
        /// </summary>
        public void StopAllCoroutineActionTask()
        {
            coroutineActionIds.Clear();
            coroutineActions.Clear();
        }

        /// <summary>
        /// 条件协程；
        /// </summary>
        /// <param name="handler">目标条件</param>
        /// <param name="callBack">条件达成后执行的回调</param>
        /// <returns>协程对象</returns>
        public Coroutine PredicateCoroutine(Func<bool> handler, Action callBack)
        {
            return StartCoroutine(EnumPredicateCoroutine(handler, callBack));
        }

        /// <summary>
        /// 嵌套协程；
        /// </summary>
        /// <param name="predicateHandler">条件函数</param>
        /// <param name="nestHandler">条件成功后执行的嵌套协程</param>
        /// <returns>Coroutine></returns>
        public Coroutine PredicateNestCoroutine(Func<bool> predicateHandler, Action nestHandler)
        {
            return StartCoroutine(EnumPredicateNestCoroutine(predicateHandler, nestHandler));
        }

        /// <summary>
        /// 延时协程；
        /// </summary>
        /// <param name="delay">延时的时间</param>
        /// <param name="callBack">延时后的回调函数</param>
        /// <returns>协程对象</returns>
        public Coroutine DelayCoroutine(float delay, Action callBack)
        {
            return StartCoroutine(EnumDelay(delay, callBack));
        }

        public Coroutine StartCoroutine(Action handler)
        {
            return StartCoroutine(EnumCoroutine(handler));
        }

        public Coroutine StartCoroutine(Action handler, Action callback)
        {
            return StartCoroutine(EnumCoroutine(handler, callback));
        }

        /// <summary>
        /// 嵌套协程
        /// </summary>
        /// <param name="routine">执行条件</param>
        /// <param name="callBack">执行条件结束后自动执行回调函数</param>
        /// <returns>Coroutine</returns>
        public Coroutine StartCoroutine(Coroutine routine, Action callBack)
        {
            return StartCoroutine(EnumCoroutine(routine, callBack));
        }

        public void AddCoroutine(IEnumerator routine, Action<Coroutine> callback)
        {
            var task = ReferencePool.Acquire<CoroutineTask>();
            task.Enumerator = routine;
            task.Callback = callback;
            routines.Enqueue(task);
        }

        void Update()
        {
            RefreshRoutineTask();
            RefreshDelayTask();
            RefreshConditionTask();
            RefreshCoroutineActionTask();
        }

        void OnDestroy()
        {
            StopAllDelayTask();
            StopAllConditionTask();
            StopAllCoroutineActionTask();
            while (routines.Count > 0) ReferencePool.Release(routines.Dequeue());
        }

        IEnumerator EnumDelay(float delay, Action callBack)
        {
            yield return new WaitForSeconds(delay);
            callBack?.Invoke();
        }

        IEnumerator EnumCoroutine(Coroutine routine, Action callBack)
        {
            yield return routine;
            callBack?.Invoke();
        }

        IEnumerator EnumCoroutine(Action handler)
        {
            handler?.Invoke();
            yield return null;
        }

        IEnumerator EnumCoroutine(Action handler, Action callack)
        {
            yield return StartCoroutine(handler);
            callack?.Invoke();
        }

        IEnumerator EnumPredicateCoroutine(Func<bool> handler, Action callBack)
        {
            yield return new WaitUntil(handler);
            callBack();
        }

        /// <summary>
        /// 嵌套协程执行体
        /// </summary>
        /// <param name="predicateHandler">条件函数</param>
        /// <param name="nestHandler">条件成功后执行的嵌套协程</param>
        IEnumerator EnumPredicateNestCoroutine(Func<bool> predicateHandler, Action nestHandler)
        {
            yield return new WaitUntil(predicateHandler);
            yield return StartCoroutine(EnumCoroutine(nestHandler));
        }

        void RefreshRoutineTask()
        {
            // 回调新提交的协程延至下次 Update，避免同帧不断追加任务。
            for (int remaining = routines.Count; remaining > 0 && routines.Count > 0; remaining--)
            {
                var task = routines.Dequeue();
                try
                {
                    var coroutine = StartCoroutine(task.Enumerator);
                    task.Callback?.Invoke(coroutine);
                }
                finally
                {
                    ReferencePool.Release(task);
                }
            }
        }

        void RefreshDelayTask()
        {
            // 回调可以取消、创建任务。快照只保存 ID，池中复用的对象不会被当作本轮任务。
            taskIds.Clear();
            foreach (var task in delayTaskList) taskIds.Add(task.TaskId);

            foreach (long id in taskIds)
            {
                if (!delayTaskDict.TryGetValue(id, out var task)) continue;
                task.CurrentTime += Time.deltaTime;
                if (task.CurrentTime < task.Delay) continue;

                var action = task.Action;
                RemoveDelayTask(id);
                InvokeTask(action);
            }
        }

        void RefreshConditionTask()
        {
            taskIds.Clear();
            foreach (var task in conditionTaskList) taskIds.Add(task.TaskId);

            foreach (long id in taskIds)
            {
                if (!conditionTaskDict.TryGetValue(id, out var task)) continue;
                task.CurrentTime += Time.deltaTime;
                if (task.CurrentTime >= task.Timeout)
                {
                    RemoveConditionTask(id);
                    continue;
                }

                try
                {
                    if (task.Condition != null && !task.Condition()) continue;
                }
                catch (Exception e)
                {
                    LogF8.LogError(e);
                }

                // 条件函数本身也可以取消任务。
                if (!conditionTaskDict.ContainsKey(id)) continue;
                var action = task.Action;
                RemoveConditionTask(id);
                InvokeTask(action);
            }
        }

        void RefreshCoroutineActionTask()
        {
            while (coroutineActionIds.Count > 0)
            {
                long id = coroutineActionIds.Dequeue();
                if (!coroutineActions.Remove(id, out var action)) continue;
                InvokeTask(action);
                break;
            }
        }

        static void InvokeTask(Action action)
        {
            try
            {
                action?.Invoke();
            }
            catch (Exception e)
            {
                LogF8.LogError(e);
            }
        }

        long GenerateTaskId()
        {
            if (taskIndex == long.MaxValue)
                taskIndex = 0;
            else
                taskIndex++;
            return taskIndex;
        }
    }
}