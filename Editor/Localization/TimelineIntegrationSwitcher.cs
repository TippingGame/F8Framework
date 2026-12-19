using UnityEditor;

namespace F8Framework.Core.Editor
{
	public static class TimelineIntegrationSwitcher
	{
		const string Define = "LOCALIZER_TIMELINE";

		public static void EnsureIntegrationState()
		{
			if (Enabled && !LocalizationEditorSettings.current.enableTimeline) Disable();
			if (!Enabled && LocalizationEditorSettings.current.enableTimeline) Enable();
		}

		internal static void Enable()
		{
			if (Enabled) return;

			var symbols = $"{CurrentSymbols};{Define}";
#if UNITY_2021_2_OR_NEWER
			PlayerSettings.SetScriptingDefineSymbols(UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(Target), symbols);
#else
			PlayerSettings.SetScriptingDefineSymbolsForGroup(Target, symbols);
#endif
		}

		internal static void Disable()
		{
			if (!Enabled) return;

			var symbols = CurrentSymbols.Replace(Define, "");
#if UNITY_2021_2_OR_NEWER
			PlayerSettings.SetScriptingDefineSymbols(UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(Target), symbols);
#else
			PlayerSettings.SetScriptingDefineSymbolsForGroup(Target, symbols);
#endif
		}

		static bool Enabled => CurrentSymbols.Contains(Define);
#if UNITY_2021_2_OR_NEWER
		static string CurrentSymbols => PlayerSettings.GetScriptingDefineSymbols(UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(Target));
#else
		static string CurrentSymbols => PlayerSettings.GetScriptingDefineSymbolsForGroup(Target);
#endif
		static BuildTargetGroup Target => EditorUserBuildSettings.selectedBuildTargetGroup;
	}
}
