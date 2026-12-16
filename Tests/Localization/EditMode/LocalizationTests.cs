using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class LocalizationTests
    {
        private class Row : ILocalizationItem
        {
            public string Id => TextId;
            public string TextId { get; set; } = "hello";
            public IReadOnlyList<string> LanguageNames { get; set; } = new[] { "English", "French" };
            public IReadOnlyList<string> LanguageValues { get; set; } = new[] { "Hello {0}", "Bonjour {0}" };
        }

        private Localization localization;
        private F8EditorConfig config, previous;
        private readonly FieldInfo configField = typeof(F8EditorPrefs).GetField("_config",
            BindingFlags.NonPublic | BindingFlags.Static);

        [SetUp]
        public void SetUp()
        {
            previous = (F8EditorConfig)configField.GetValue(null);
            config = ScriptableObject.CreateInstance<F8EditorConfig>();
            configField.SetValue(null, config);
            F8EditorPrefs.SetString(LocalizationConst.CurrentLanguageKey, "English");
            localization = new Localization();
        }

        [TearDown]
        public void TearDown()
        {
            localization.OnTermination();
            configField.SetValue(null, previous);
            Object.DestroyImmediate(config);
        }

        [Test]
        public void FormattingUsesRequestedLanguageWithoutChangingCurrentLanguage()
        {
            localization.OnInit(new Hashtable { { 1, new Row() } });
            Assert.AreEqual("Bonjour Ana", localization.GetTextFromIdLanguage("hello", "French", "Ana"));
            Assert.AreEqual("Hello Ana", localization.GetTextFromId("hello", "Ana"));
            Assert.AreEqual("English", localization.CurrentLanguageName);
            Assert.IsFalse(localization.Has("absent"));
            Assert.IsNull(localization.GetTextFromId("absent"));
        }

        [Test]
        public void CyclingWrapsInBothDirectionsAndPersistsSelection()
        {
            localization.Load(new Hashtable { { 1, new Row() } });
            Assert.AreEqual("French", localization.ActivatePreviousLanguage());
            Assert.AreEqual("French", F8EditorPrefs.GetString(LocalizationConst.CurrentLanguageKey));
            Assert.AreEqual("English", localization.ActivateNextLanguage());
            Assert.AreEqual(0, localization.CurrentLanguageIndex);
        }

        [Test]
        public void ExactLanguageTakesPrecedenceOverLongerPrefixMatch()
        {
            var row = new Row
            {
                LanguageNames = new[] { "English (US)", "English" },
                LanguageValues = new[] { "color", "colour" }
            };
            localization.Load(new Hashtable { { 1, row } });
            Assert.AreEqual("colour", localization.GetTextFromId("hello"));
            Assert.AreEqual("color", localization.GetDictionaryFromId("hello")["English (US)"]);
        }

        [Test]
        public void MalformedAndDuplicateRowsDoNotReplaceValidTranslation()
        {
            LogAssert.Expect(LogType.Error, new Regex("出现重复"));
            LogAssert.Expect(LogType.Error, new Regex("语言名称和值数量不一致"));
            localization.Load(new SortedList
            {
                { 1, new Row() },
                { 2, new Row { LanguageValues = new[] { "bad", "bad" } } },
                { 3, new Row { TextId = "other", LanguageValues = new[] { "bad" } } }
            });
            CollectionAssert.AreEqual(new[] { "hello" }, localization.GetAllIds());
            Assert.AreEqual("Hello A", localization.GetTextFromId("hello", "A"));
        }

        [Test]
        public void MissingTranslationHasEmptyValueAndUnknownLanguageFallsBack()
        {
            localization.Load(new Hashtable { { 1, new Row { LanguageValues = new[] { "ok", null } } } });
            Assert.AreEqual("", localization.GetTextFromIdLanguage("hello", "French"));
            LogAssert.Expect(LogType.Error, "不可用的语言名称: unknown");
            Assert.AreEqual("ok", localization.GetTextFromIdLanguage("hello", "unknown"));
        }
    }
}
