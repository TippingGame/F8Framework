using UnityEditor;
using UnityEngine;

namespace F8Framework.Core.Editor
{
    sealed internal class ToolbarFpsSlider : BaseToolbarElement
    {
        internal const float MaxLabelWidth = 50;
        private const int MinFpsValue = 0;
        private const int MaxFpsValue = 999;
        private const string ToolbarFpsSliderKey = "CustomToolbar.ToolbarFpsSlider.Value";

        private int currentFPS;
        private GUIContent buttonContent;

        protected override string Name => "FPS Slider";
        protected override string Tooltip => "Controls Application.targetFrameRate. Set to 0 for unlimited FPS.";

        public override void OnInit()
        {
            this.Width = ToolbarInitializer.SliderWidth;
            buttonContent = new GUIContent("FPS", this.Tooltip);

            currentFPS = F8EditorPrefs.GetInt(ToolbarFpsSliderKey, 0);

            Application.targetFrameRate = currentFPS;
        }

        public override void OnDrawInToolbar()
        {
            buttonContent.text = currentFPS == MinFpsValue ? "FPS (∞)" : "FPS";

            EditorGUILayout.LabelField(buttonContent,
                GUILayout.Width(currentFPS == MinFpsValue ? MaxLabelWidth : 25));

            EditorGUI.BeginChangeCheck();

            currentFPS = Mathf.RoundToInt(EditorGUILayout.Slider(currentFPS, MinFpsValue, MaxFpsValue,
                GUILayout.Width(this.Width)));

            if (EditorGUI.EndChangeCheck())
            {
                Application.targetFrameRate = (currentFPS == MinFpsValue) ? -1 : currentFPS;
                F8EditorPrefs.SetInt(ToolbarFpsSliderKey, currentFPS);
            }
        }
    }
}
