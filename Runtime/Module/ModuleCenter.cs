using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace F8Framework.Core
{
	public static class ModuleCenter
	{
		private class ModuleWrapper
		{
			public int Priority = 0;
			public IModule Module = null;
			public bool ShouldBeRemoved = false;
			
			public ModuleWrapper(IModule module, int priority)
			{
				Module = module;
				Priority = priority;
			}
		}

		private static MonoBehaviour _behaviour;
		private static List<ModuleWrapper> _coms = new List<ModuleWrapper>(32);
		private static List<ModuleWrapper> _comsUpdate = new List<ModuleWrapper>(32);
		private static List<ModuleWrapper> _comsLateUpdate = new List<ModuleWrapper>(32);
		private static List<ModuleWrapper> _comsFixedUpdate = new List<ModuleWrapper>(32);
		
		private static bool _isDirty = false;
		private static bool _isDirtyLate = false;
		private static bool _isDirtyFixed = false;
		private static long _frame = 0;
		private static int _lastUpdateFrame = -1;

		/// <summary>
		/// 初始化框架
		/// </summary>
		public static void Initialize(MonoBehaviour behaviour)
		{
			if (behaviour == null)
				LogF8.LogError("MonoBehaviour 为空。");
			if (_behaviour != null)
			{
				LogF8.LogModule($"{nameof(ModuleCenter)} 已初始化。");
				return;
			}

			UnityEngine.Object.DontDestroyOnLoad(behaviour.gameObject);
			_behaviour = behaviour;

			behaviour.StartCoroutine(CheckFrame());
		}

		/// <summary>
		/// 检测ModuleCenter更新方法
		/// </summary>
		private static IEnumerator CheckFrame()
		{
			var wait = new WaitForSeconds(1f);
			yield return wait;

			// 说明：初始化之后，如果忘记更新ModuleCenter
			if (_frame == 0)
			{
				LogF8.LogModule($"暂未调用轮询方法：ModuleCenter.Update");
				LogF8.LogModule($"暂未调用轮询方法：ModuleCenter.LateUpdate");
				LogF8.LogModule($"暂未调用轮询方法：ModuleCenter.FixedUpdate");
			}
		}

		/// <summary>
		/// 更新框架
		/// </summary>
		public static void Update()
		{
			if (_frame < 3)
			{
				if (_lastUpdateFrame == Time.frameCount)
				{
					LogF8.LogError("ModuleCenter.Update 请勿重复调用");
				}
				_lastUpdateFrame = Time.frameCount;
				_frame++;
			}
			
			Refresh(_comsUpdate, ref _isDirty, module => module.OnUpdate());
		}

		public static void LateUpdate()
		{
			Refresh(_comsLateUpdate, ref _isDirtyLate, module => module.OnLateUpdate());
		}

		public static void FixedUpdate()
		{
			Refresh(_comsFixedUpdate, ref _isDirtyFixed, module => module.OnFixedUpdate());
		}

		private static int _refreshDepth;
		private static bool _pendingRemoval;

		private static void Refresh(List<ModuleWrapper> modules, ref bool dirty, Action<IModule> tick)
		{
			if (dirty)
			{
				dirty = false;
				modules.Sort((left, right) => left.Priority.CompareTo(right.Priority));
			}

			// 回调中可能销毁当前或其他模块。遍历时只标记，退出最外层后再移除。
			_refreshDepth++;
			try
			{
				int count = modules.Count;
				for (int i = 0; i < count; i++)
				{
					var wrapper = modules[i];
					if (!wrapper.ShouldBeRemoved) tick(wrapper.Module);
				}
			}
			finally
			{
				if (--_refreshDepth == 0 && _pendingRemoval) RemoveTerminatedModules();
			}
		}

		private static void RemoveTerminatedModules()
		{
			_comsUpdate.RemoveAll(wrapper => wrapper.ShouldBeRemoved);
			_comsLateUpdate.RemoveAll(wrapper => wrapper.ShouldBeRemoved);
			_comsFixedUpdate.RemoveAll(wrapper => wrapper.ShouldBeRemoved);
			_pendingRemoval = false;
		}

		/// <summary>
		/// 查询游戏模块是否存在
		/// </summary>
		public static bool Contains<T>() where T : class, IModule
		{
			System.Type type = typeof(T);
			return Contains(type);
		}

		/// <summary>
		/// 查询游戏模块是否存在
		/// </summary>
		public static bool Contains(System.Type moduleType)
		{
			for (int i = 0; i < _coms.Count; i++)
			{
				if (_coms[i].Module.GetType() == moduleType)
					return true;
			}
			return false;
		}

		/// <summary>
		/// 创建游戏模块
		/// </summary>
		/// <typeparam name="T">模块类</typeparam>
		/// <param name="priority">运行时的优先级，优先级越小越早执行。如果没有设置优先级，那么会按照添加顺序执行</param>
		public static T CreateModule<T>(int priority = 0) where T : class, IModule
		{
			return CreateModule<T>(null, priority);
		}

		/// <summary>
		/// 创建游戏模块
		/// </summary>
		/// <typeparam name="T">模块类</typeparam>
		/// <param name="createParam">创建参数</param>
		/// <param name="priority">运行时的优先级，优先级越小越早执行。如果没有设置优先级，那么会按照添加顺序执行</param>
		public static T CreateModule<T>(System.Object createParam, int priority = 0) where T : class, IModule
		{
			if (priority < 0)
			{
				LogF8.LogModule("模块优先级不能为负");
				priority = 0;
			}
			
			if (Contains(typeof(T)))
			{
				LogF8.LogModule($"游戏模块 {typeof(T).Name} 已存在");
				return GetModule<T>();
			}
			
			// 如果没有设置优先级
			if (priority == 0)
			{
				int minPriority = GetMaxPriority();
				priority = ++minPriority;
			}

			LogF8.LogModule($"创建游戏模块: {typeof(T).Name}");

			T module = null;

			// 检查类型是否是 MonoBehaviour 的子类
			if (typeof(MonoBehaviour).IsAssignableFrom(typeof(T)))
			{
				GameObject obj = new GameObject(typeof(T).Name, typeof(T));
				module = obj.GetComponent<T>();
			}
			else
			{
				module = Activator.CreateInstance<T>();
			}

			ModuleWrapper wrapper = new ModuleWrapper(module, priority);
			wrapper.Module.OnInit(createParam);
			_coms.Add(wrapper);
			_coms.Sort((left, right) =>
			{
				if (left.Priority < right.Priority)
					return -1;
				else if (left.Priority == right.Priority)
					return 0;
				else
					return 1;
			});
			if (typeof(T).GetCustomAttributes(typeof(UpdateRefreshAttribute), false).Length > 0)
			{
				_comsUpdate.Add(wrapper);
				_isDirty = true;
			}
			if (typeof(T).GetCustomAttributes(typeof(LateUpdateRefreshAttribute), false).Length > 0)
			{
				_comsLateUpdate.Add(wrapper);
				_isDirtyLate = true;
			}
			if (typeof(T).GetCustomAttributes(typeof(FixedUpdateRefreshAttribute), false).Length > 0)
			{
				_comsFixedUpdate.Add(wrapper);
				_isDirtyFixed = true;
			}
			_frame = 1;
			return module;
		}

		/// <summary>
		/// 销毁模块
		/// </summary>
		/// <typeparam name="T">模块类</typeparam>
		public static bool DestroyModule<T>()
		{
			var moduleType = typeof(T);
			ModuleWrapper target = null;
			for (int i = _coms.Count - 1; i >= 0; i--)
			{
				if (_coms[i].Module.GetType() == moduleType)
				{
					target = _coms[i];
					_coms.RemoveAt(i);
					break;
				}
			}

			if (target == null)
			{
				return false;
			}

			target.ShouldBeRemoved = true;
			if (_refreshDepth == 0) RemoveTerminatedModules();
			else _pendingRemoval = true;

			target.Module.OnTermination();
			return true;
		}

		/// <summary>
		/// 获取游戏模块
		/// </summary>
		/// <typeparam name="T">模块类</typeparam>
		public static T GetModule<T>() where T : class, IModule
		{
			System.Type type = typeof(T);
			for (int i = 0; i < _coms.Count; i++)
			{
				if (_coms[i].Module.GetType() == type)
					return _coms[i].Module as T;
			}

			LogF8.LogError($"未找到游戏模块 {type}");
			return null;
		}

		/// <summary>
		/// 获取当前模块里最大的优先级数值
		/// </summary>
		private static int GetMaxPriority()
		{
			int maxPriority = int.MinValue; // 初始化为 int 类型的最小值
			for (int i = 0; i < _coms.Count; i++)
			{
				if (_coms[i].Priority > maxPriority)
					maxPriority = _coms[i].Priority;
			}
			return maxPriority; // 大于等于零
		}
		
		/// <summary>
		/// 获取初始化MonoBehaviour
		/// </summary>
		public static MonoBehaviour GetBehaviour()
		{
			if (_behaviour == null)
				LogF8.LogError($"{nameof(ModuleCenter)} 未初始化。使用 ModuleCenter.Initialize");
			return _behaviour;
		}
	}
}