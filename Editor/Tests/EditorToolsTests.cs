using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using F8Framework.Core.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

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
    }
}
