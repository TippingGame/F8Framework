using System;
using System.IO;
using System.Reflection;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace F8Framework.Tests
{
    public class ConfigurationTests
    {
        private const BindingFlags StaticField = BindingFlags.Static | BindingFlags.NonPublic;
        private readonly FieldInfo game = typeof(F8GamePrefs).GetField("_config", StaticField);
        private readonly FieldInfo editor = typeof(F8EditorPrefs).GetField("_config", StaticField);

        [Test]
        public void MissingKeysDoNotCreateSettingsWhenReadingDefaults()
        {
            WithTemporaryConfigs(() =>
            {
                Assert.AreEqual(4, F8GamePrefs.GetInt("level", 4));
                Assert.AreEqual("new", F8EditorPrefs.GetString("name", "new"));
                Assert.AreEqual(-1, F8EditorPrefs.GetInt("int", -1));
                Assert.IsTrue(F8EditorPrefs.GetBool("bool", true));
                Assert.AreEqual(0.5f, F8EditorPrefs.GetFloat("float", 0.5f));
                Assert.IsFalse(F8GamePrefs.HasKey("level"));
                Assert.IsEmpty(((F8EditorConfig)editor.GetValue(null)).entries);
            });
        }

        [Test]
        public void GameAndEditorSettingsAreIndependentAndChangingTypesInvalidatesEarlierValues()
        {
            WithTemporaryConfigs(() =>
            {
                F8GamePrefs.SetString("key", "player");
                F8EditorPrefs.SetString("key", "editor");
                Assert.AreEqual("player", F8GamePrefs.GetString("key"));
                Assert.AreEqual("editor", F8EditorPrefs.GetString("key"));
                F8GamePrefs.SetBool("key", true);
                F8EditorPrefs.SetFloat("key", 0.25f);
                Assert.AreEqual("default", F8GamePrefs.GetString("key", "default"));
                Assert.AreEqual("default", F8EditorPrefs.GetString("key", "default"));
                Assert.IsTrue(F8GamePrefs.GetBool("key"));
                Assert.AreEqual(0.25f, F8EditorPrefs.GetFloat("key"));
                Assert.AreEqual(1, ((F8GameConfig)game.GetValue(null)).entries.Count);
                Assert.AreEqual(1, ((F8EditorConfig)editor.GetValue(null)).entries.Count);
            });
        }

        private void WithTemporaryConfigs(Action test)
        {
            var oldGame = game.GetValue(null);
            var oldEditor = editor.GetValue(null);
            var temporaryGame = ScriptableObject.CreateInstance<F8GameConfig>();
            var temporaryEditor = ScriptableObject.CreateInstance<F8EditorConfig>();
            try
            {
                game.SetValue(null, temporaryGame);
                editor.SetValue(null, temporaryEditor);
                test();
            }
            finally
            {
                game.SetValue(null, oldGame);
                editor.SetValue(null, oldEditor);
                Object.DestroyImmediate(temporaryEditor);
                Object.DestroyImmediate(temporaryGame);
            }
        }

        [TestCase("")]
        [TestCase("F8ManifestSample")]
        public void ManifestRoundTripsFromFileAndTextAsset(string key)
        {
            const string json = "{\"name\":\"测试清单\",\"version\":12}";
            string path = Path.Combine(Application.temporaryCachePath, "F8Manifest-" + Guid.NewGuid().ToString("N"));
            TextAsset asset = null;
            try
            {
                Assert.IsTrue(F8JsonEncryption.WriteJsonToFile(path, json, key));
                asset = new TextAsset(File.ReadAllText(path));
                Assert.AreEqual(json, F8JsonEncryption.ReadJsonFromTextAsset(asset, key));
                Assert.AreEqual(json, F8JsonEncryption.ReadJsonFromFile(path, key));
                if (key.Length == 0) Assert.AreEqual(json, asset.text);
                else
                {
                    StringAssert.DoesNotContain("测试清单", asset.text);
                    Assert.Throws<InvalidOperationException>(() => F8JsonEncryption.ReadJsonFromTextAsset(asset, ""));
                }
            }
            finally
            {
                if (asset != null) Object.DestroyImmediate(asset);
                File.Delete(path);
            }
        }

        [TestCase("\uFEFF  {\"ok\":true} \n")]
        [TestCase(" [1, 2] ")]
        public void ExistingPlainTextManifestsStayReadableAfterSettingKey(string text)
        {
            Assert.AreEqual(text, F8JsonEncryption.DecryptJsonIfNeeded(text, "F8ManifestSample"));
        }
    }
}
