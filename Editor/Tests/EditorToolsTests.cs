using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using F8Framework.Core.Editor;
using F8Framework.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace F8Framework.Tests
{
    public class EditorToolsTests
    {
        [TestCase("", true)]
        [TestCase(".ab", true)]
        [TestCase("_v1.bundle", true)]
        [TestCase(".META", false)]
        [TestCase(".manifest", false)]
        [TestCase("a/b", false)]
        [TestCase("..", false)]
        [TestCase(" .ab", false)]
        public void BundleSuffixRejectsReservedNamesAndAmbiguousPaths(string suffix, bool valid)
        {
            Assert.AreEqual(valid, ABBuildTool.TryValidateAssetBundleNameSuffix(suffix, out string error));
            Assert.AreEqual(valid, string.IsNullOrEmpty(error));
        }

        [Test]
        public void DependencySearchPreservesSelectionOrderAndUnreferencedGroups()
        {
            var index = new Dictionary<string, List<string>>
            {
                ["Assets/a.png"] = new List<string> { "Assets/one.mat", "Assets/two.mat" }
            };
            var groups = AssetBeDepend.BuildReferenceGroupsForTest(new[] { "Assets/b.png", "Assets/a.png" }, index);
            Assert.AreEqual("Assets/b.png", groups[0].TargetAssetPath);
            Assert.IsEmpty(groups[0].References);
            CollectionAssert.AreEqual(index["Assets/a.png"], groups[1].References.Select(item => item.AssetPath));
        }

        [Test]
        public void PrefabDependencySearchFindsColliderMaterialAtRoot()
        {
            string prefab = AssetDatabase.GUIDToAssetPath("153bb3bddb034d7419dae57310100c30");
            string material = AssetDatabase.GUIDToAssetPath("9b2c996764cc4165a95e55c8308b500e");
            CollectionAssert.AreEqual(new[] { "Probe" }, AssetBeDepend.FindPrefabReferenceHierarchyPathsForTest(prefab, material));
        }

        [Test]
        public void BuildOptionsRecognizeCaseAndNeverConsumeNextFlagAsValue()
        {
            var args = new[] { "BuildPath-", "build folder", "Version-", "Platform-", "Android" };
            Assert.AreEqual("build folder", BuildPkgTool.GetArgValue(args, "BUILDPATH-"));
            Assert.IsNull(BuildPkgTool.GetArgValue(args, "Version-"));
            Assert.IsNull(BuildPkgTool.GetArgValue(args, "Missing-"));
        }

        [TestCase(true, 5, 8, 8, 8)]
        [TestCase(false, 5, 11, 4, 8)]
        [TestCase(false, 1, 2, 4, 4)]
        public void ImageResizeAlignsToBlocksWithoutZeroDimensions(bool up, int w, int h, int expectedW, int expectedH)
        {
            bool previous = ImageResize4.IsToBig;
            try
            {
                ImageResize4.IsToBig = up;
                Assert.AreEqual(new Vector2Int(expectedW, expectedH), ImageResize4.GetFourSize(w, h));
            }
            finally { ImageResize4.IsToBig = previous; }
        }

        [Test]
        public void PlayModeSceneLabelsDisambiguateOnlyDuplicateNames()
        {
            var paths = new List<string> { "Assets/A/Maps/Game.unity", "Assets/B/Maps/Game.unity", "Assets/Start.unity" };
            var labels = typeof(PlayModeManager).GetMethod("GenerateDisplayNames", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(labels);
            var names = (List<string>)labels.Invoke(new PlayModeManager(), new object[] { paths });
            CollectionAssert.AreEqual(new[] { "A > Maps > Game", "B > Maps > Game", "Start" }, names);
        }

        [Test]
        public void PlayerPrefsTextValidationSupportsRegexAndPredicate()
        {
            var key = new TextValidator(TextValidator.ErrorType.Error, "invalid", "^[a-z]+$");
            var value = new TextValidator(TextValidator.ErrorType.Warning, "missing", text => text.Length > 1);
            Assert.IsTrue(key.Validate("name"));
            Assert.IsFalse(key.Validate("name#"));
            Assert.IsTrue(value.Validate("12"));
            Assert.IsFalse(value.Validate(""));
        }

        [Test]
        public void LocalizationSettingsCanBeEditedOnASeparateCopy()
        {
            var settings = new LocalizationEditorSettings.SettingsDefinition { DefaultLanguage = "English", maxSuggestion = 20 };
            var draft = settings.Clone();
            draft.DefaultLanguage = "Japanese";
            draft.maxSuggestion = 40;
            Assert.AreEqual("English", settings.DefaultLanguage);
            Assert.AreEqual(20, settings.maxSuggestion);
        }

        [TestCase(false, 100f)]
        [TestCase(false, 120f)]
        [TestCase(true, 100f)]
        [TestCase(true, 120f)]
        public void WrapLayoutDoesNotCountAnEmptyFirstLineWhenChildFillsOrExceedsContainer(
            bool isVertical, float childMainSize)
        {
            var root = new GameObject("WrapLayoutGroup test", typeof(RectTransform), typeof(WrapLayoutGroup));
            try
            {
                var rect = root.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(100f, 100f);
                var layout = root.GetComponent<WrapLayoutGroup>();
                layout.isVertical = isVertical;
                layout.spacing = new Vector2(3f, 5f);

                var child = new GameObject("child", typeof(RectTransform));
                child.transform.SetParent(root.transform, false);
                child.GetComponent<RectTransform>().sizeDelta = isVertical
                    ? new Vector2(10f, childMainSize)
                    : new Vector2(childMainSize, 10f);

                layout.CalculateLayoutInputHorizontal();
                if (isVertical)
                {
                    layout.SetLayoutVertical();
                }
                else
                {
                    layout.SetLayoutHorizontal();
                }

                float preferredCrossSize = isVertical
                    ? LayoutUtility.GetPreferredWidth(rect)
                    : LayoutUtility.GetPreferredHeight(rect);
                Assert.AreEqual(10f, preferredCrossSize,
                    "A phantom empty line must not add cross-axis spacing.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ZeroMainAxisSizeChildStillContributesCrossAxisLayoutSize()
        {
            var root = new GameObject("Zero-size WrapLayoutGroup test", typeof(RectTransform), typeof(WrapLayoutGroup));
            try
            {
                var rect = root.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(100f, 100f);
                var layout = root.GetComponent<WrapLayoutGroup>();
                layout.spacing = Vector2.zero;

                var child = new GameObject("zero-width child", typeof(RectTransform));
                child.transform.SetParent(root.transform, false);
                child.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 12f);

                layout.CalculateLayoutInputHorizontal();
                layout.SetLayoutHorizontal();

                Assert.AreEqual(12f, LayoutUtility.GetPreferredHeight(rect));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void DelegateViewParamsAreMarkedAsRuntimeOnly()
        {
            var field = typeof(DelegateComponent).GetField(nameof(DelegateComponent.ViewParams));
            Assert.IsNotNull(field);
            Assert.IsTrue(System.Attribute.IsDefined(field, typeof(System.NonSerializedAttribute)));
        }

        [Test]
        public void HierarchySortUsesSiblingOrderAndKeepsNullsLast()
        {
            var root = new GameObject("F8 hierarchy sort test");
            try
            {
                var laterSibling = new GameObject("later sibling");
                laterSibling.transform.SetParent(root.transform, false);
                var child = new GameObject("child");
                child.transform.SetParent(laterSibling.transform, false);
                var earlierSibling = new GameObject("earlier sibling");
                earlierSibling.transform.SetParent(root.transform, false);
                earlierSibling.transform.SetSiblingIndex(0);
                var laterRoot = new GameObject("later root");
                laterRoot.transform.SetParent(root.transform, false);

                var sortMethod = typeof(BatchRenameTool).GetMethod(
                    "SortObjectsByHierarchyOrder", BindingFlags.Static | BindingFlags.NonPublic);
                Assert.IsNotNull(sortMethod);
                var sorted = (Object[])sortMethod.Invoke(null, new object[]
                {
                    new[] { laterRoot, child, laterSibling, null, earlierSibling }
                });

                CollectionAssert.AreEqual(
                    new Object[] { earlierSibling, laterSibling, child, laterRoot, null }, sorted);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
