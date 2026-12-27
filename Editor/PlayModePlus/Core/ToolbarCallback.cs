using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

#if UNITY_6000_3_OR_NEWER
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("F8Framework.EditorTools.EditModeTests")]
#endif

namespace F8Framework.Core.Editor
{
      /// <summary>
      /// Provides a callback system for injecting custom GUI elements into Unity's toolbar.
      /// This class uses reflection to access Unity's internal toolbar system and allows
      /// adding custom controls to the left and right of the play mode buttons.
      /// </summary>
      [InitializeOnLoad]
      public static class ToolbarCallback
      {
            public static Action OnToolbarGUILeftOfCenter;
            public static Action OnToolbarGUIRightOfCenter;

#if UNITY_6000_3_OR_NEWER
            private static int setupAttempts;
            private const int MaxSetupAttempts = 200;
            internal static float LeftWidth { get; private set; }
            internal static float RightWidth { get; private set; }

            static ToolbarCallback()
            {
                  EditorApplication.update -= Initialize;
                  EditorApplication.update += Initialize;
            }

            private static void Initialize()
            {
                  setupAttempts++;

                  Type mainToolbarWindowType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.MainToolbarWindow");

                  if (mainToolbarWindowType == null)
                  {
                        EditorApplication.update -= Initialize;

                        return;
                  }

                  Object[] toolbars = Resources.FindObjectsOfTypeAll(mainToolbarWindowType);

                  if (toolbars.Length == 0)
                  {
                        if (setupAttempts > MaxSetupAttempts)
                        {
                              LogF8.LogWarning("[CustomToolbar] Could not find MainToolbarWindow instance after multiple attempts. Aborting.");
                              EditorApplication.update -= Initialize;
                        }

                        return;
                  }

                  if (!TryInstall(((EditorWindow)toolbars[0]).rootVisualElement))
                  {
                        if (setupAttempts > MaxSetupAttempts)
                        {
                              LogF8.LogWarning("[CustomToolbar] Could not find the main toolbar's side sections.");
                              EditorApplication.update -= Initialize;
                        }

                        return;
                  }

                  EditorApplication.update -= Initialize;
            }

            internal static bool TryInstall(VisualElement root)
            {
                  var before = root?.Q(className: "unity-overlay-container__before-spacer-container");
                  var after = root?.Q(className: "unity-overlay-container__after-spacer-container");
                  if (before == null || after == null || before.parent != after.parent)
                        return false;

                  // Unity sizes both sections to keep Play centered. Adding siblings to the
                  // sections shrinks the middle section without shrinking its Play buttons.
                  // Use the free space beside each section's native overlay content instead.
                  if (before.Q("F8_LeftDock") == null)
                        before.hierarchy.Add(CreateDock("F8_LeftDock", true));
                  if (after.Q("F8_RightDock") == null)
                        after.hierarchy.Insert(0, CreateDock("F8_RightDock", false));

                  return true;
            }

            private static IMGUIContainer CreateDock(string name, bool left)
            {
                  var dock = new IMGUIContainer
                  {
                        name = name,
                        style =
                        {
                              flexBasis = 0,
                              flexGrow = 1,
                              minWidth = 0,
                              // Keep the dock measurable even before the first controls are drawn.
                              height = EditorGUIUtility.singleLineHeight + (left ? 0 : 2),
                              alignSelf = Align.Center,
                              overflow = Overflow.Hidden
                        }
                  };
                  dock.onGUIHandler = () =>
                  {
                        if (left)
                        {
                              LeftWidth = dock.contentRect.width;
                              OnToolbarGUILeftOfCenter?.Invoke();
                        }
                        else
                        {
                              RightWidth = dock.contentRect.width;
                              OnToolbarGUIRightOfCenter?.Invoke();
                        }
                  };
                  return dock;
            }

#else

            private readonly static Type UnityToolbarType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Toolbar");
            private readonly static FieldInfo UnityToolbarRootField = UnityToolbarType?.GetField("m_Root", BindingFlags.NonPublic | BindingFlags.Instance);
            private static ScriptableObject currentToolbar;

            static ToolbarCallback()
            {
                  EditorApplication.update -= TryInitialize;
                  EditorApplication.update += TryInitialize;
            }

            private static void TryInitialize()
            {
                  if (currentToolbar == null)
                  {
                        Object[] toolbars = Resources.FindObjectsOfTypeAll(UnityToolbarType);

                        if (toolbars.Length == 0)
                        {
                              return;
                        }

                        currentToolbar = (ScriptableObject)toolbars[0];
                  }

                  InjectToolbarElements();
                  EditorApplication.update -= TryInitialize;
            }

            private static void InjectToolbarElements()
            {
                  if (UnityToolbarRootField?.GetValue(currentToolbar) is not VisualElement root)
                  {
                        return;
                  }

                  VisualElement zoneLeft = root.Q("ToolbarZoneLeftAlign");
                  VisualElement zoneRight = root.Q("ToolbarZoneRightAlign");

                  if (zoneLeft == null || zoneRight == null)
                  {
                        LogF8.LogError("[CUSTOM TOOLBAR]: Could not find Toolbar containers. Elements will not be drawn.");

                        return;
                  }

                  var leftContainer = new IMGUIContainer(static () => OnToolbarGUILeftOfCenter?.Invoke())
                  {
                              style =
                              {
                                          flexGrow = 1,
                                          flexDirection = FlexDirection.Row,
                                          justifyContent = Justify.FlexEnd,
                                          alignItems = Align.Center
                              }
                  };
                  zoneLeft.Add(leftContainer);

                  var rightContainer = new IMGUIContainer(static () => OnToolbarGUIRightOfCenter?.Invoke())
                  {
                              style =
                              {
                                          flexGrow = 1,
                                          flexDirection = FlexDirection.Row,
                                          justifyContent = Justify.FlexStart,
                                          alignItems = Align.Center
                              }
                  };
                  rightContainer.style.flexGrow = 1;
                  zoneRight.Add(rightContainer);
            }

#endif
      }
}
