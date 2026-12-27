using UnityEngine;

namespace F8Framework.Core.Editor
{
    sealed internal class ToolbarSpace : BaseToolbarElement
    {
#if UNITY_6000_3_OR_NEWER
        internal const float Spacing = 6;
#else
        internal const float Spacing = 25;
#endif
        protected override string Name => "Layout Space";

        public override void OnDrawInToolbar()
        {
            GUILayout.Space(Spacing);
        }
    }
}
