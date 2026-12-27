#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace F8Framework.Core
{
    public static class F8EditorPrefs
    {
        private static F8EditorConfig _config;
        private const string ConfigPath = "Assets/F8Framework/Editor/F8EditorConfig.asset";
        
        private static F8EditorConfig LoadConfig()
        {
            if (BuildPipeline.isBuildingPlayer)
            {
                if (_config == null)
                {
                    _config = AssetDatabase.LoadAssetAtPath<F8EditorConfig>(ConfigPath);
                }
                return _config ?? ScriptableObject.CreateInstance<F8EditorConfig>();
            }
            if (_config == null)
            {
                _config = AssetDatabase.LoadAssetAtPath<F8EditorConfig>(ConfigPath);
                if (_config == null)
                {
                    _config = ScriptableObject.CreateInstance<F8EditorConfig>();
                    FileTools.CheckFileAndCreateDirWhenNeeded(ConfigPath);
                    AssetDatabase.CreateAsset(_config, ConfigPath);
                    AssetDatabase.SaveAssets();
                    
                    LogF8.Log($"创建编辑器配置文件: {ConfigPath}");
                }
            }
            return _config;
        }
        
        private static void SaveConfig()
        {
            if (BuildPipeline.isBuildingPlayer) return;
            EditorUtility.SetDirty(_config);
            AssetDatabase.SaveAssetIfDirty(_config);
        }
        
        public static string GetString(string key, string defaultValue = default)
        {
            var entry = LoadConfig().entries.Find(e => e.key == key);
            return entry != null && entry.valueType == F8EditorConfig.ConfigEntry.ValueType.String ?
                entry.stringValue : defaultValue;
        }

        public static void SetString(string key, string value)
        {
            if (BuildPipeline.isBuildingPlayer) return;
            var entry = LoadConfig().GetOrCreateEntry(key);
            if (entry.valueType == F8EditorConfig.ConfigEntry.ValueType.String && entry.stringValue == value)
            {
                return;
            }
            entry.stringValue = value;
            entry.valueType = F8EditorConfig.ConfigEntry.ValueType.String;
            SaveConfig();
        }

        public static bool GetBool(string key, bool defaultValue = default)
        {
            // 资源路由会频繁读取开关，避免为 List.Find 创建捕获 key 的闭包。
            var entries = LoadConfig().entries;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry == null || entry.key != key) continue;
                return entry.valueType == F8EditorConfig.ConfigEntry.ValueType.Bool ? entry.boolValue : defaultValue;
            }
            return defaultValue;
        }

        public static void SetBool(string key, bool value)
        {
            if (BuildPipeline.isBuildingPlayer) return;
            var entry = LoadConfig().GetOrCreateEntry(key);
            if (entry.valueType == F8EditorConfig.ConfigEntry.ValueType.Bool && entry.boolValue == value)
            {
                return;
            }
            entry.boolValue = value;
            entry.valueType = F8EditorConfig.ConfigEntry.ValueType.Bool;
            SaveConfig();
        }

        public static int GetInt(string key, int defaultValue = default)
        {
            var entry = LoadConfig().entries.Find(e => e.key == key);
            return entry != null && entry.valueType == F8EditorConfig.ConfigEntry.ValueType.Int ?
                entry.intValue : defaultValue;
        }

        public static void SetInt(string key, int value)
        {
            if (BuildPipeline.isBuildingPlayer) return;
            var entry = LoadConfig().GetOrCreateEntry(key);
            if (entry.valueType == F8EditorConfig.ConfigEntry.ValueType.Int && entry.intValue == value)
            {
                return;
            }
            entry.intValue = value;
            entry.valueType = F8EditorConfig.ConfigEntry.ValueType.Int;
            SaveConfig();
        }

        public static float GetFloat(string key, float defaultValue = default)
        {
            var entry = LoadConfig().entries.Find(e => e.key == key);
            return entry != null && entry.valueType == F8EditorConfig.ConfigEntry.ValueType.Float ?
                entry.floatValue : defaultValue;
        }

        public static void SetFloat(string key, float value)
        {
            if (BuildPipeline.isBuildingPlayer) return;
            var entry = LoadConfig().GetOrCreateEntry(key);
            if (entry.valueType == F8EditorConfig.ConfigEntry.ValueType.Float && entry.floatValue == value)
            {
                return;
            }
            entry.floatValue = value;
            entry.valueType = F8EditorConfig.ConfigEntry.ValueType.Float;
            SaveConfig();
        }

        public static bool HasKey(string key)
        {
            return LoadConfig().entries.Exists(e => e.key == key);
        }
    }
}
#endif