using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;

namespace F8Framework.Tests
{
    public class StorageTests
    {
        private StorageManager storage;
        private string path;

        [SetUp]
        public void SetUp()
        {
            path = Path.Combine(Application.temporaryCachePath, "F8Storage-" + Guid.NewGuid().ToString("N") + ".json");
            storage = new StorageManager();
            storage.Configure(new StorageManager.Settings
            {
                location = StorageManager.Location.File,
                defaultFilePath = path
            });
        }

        [TearDown]
        public void TearDown()
        {
            try { storage.OnTermination(); }
            finally { File.Delete(path); }
        }

        [TestCase(StorageManager.CompressionType.None, false)]
        [TestCase(StorageManager.CompressionType.Gzip, false)]
        [TestCase(StorageManager.CompressionType.None, true)]
        [TestCase(StorageManager.CompressionType.Gzip, true)]
        public void DiskRoundTripWithIndependentTransforms(StorageManager.CompressionType compression, bool encrypt)
        {
            storage.SetCompression(compression);
            if (encrypt) storage.SetEncrypt(new Util.OptimizedAES("F8StorageFixture"));
            const string value = "存档-F8TestMarker";
            storage.SetString("name", value);
            storage.SetInt("score", -123);
            storage.SetBool("done", true);
            storage.SetVector3("position", new Vector3(1, -2, 3.25f));
            Assert.IsTrue(storage.Save());
            Assert.IsTrue(File.Exists(path));
            if (encrypt) StringAssert.DoesNotContain("F8TestMarker", Encoding.UTF8.GetString(File.ReadAllBytes(path)));
            storage.Configure(storage.Config); // 丢弃内存缓存，重新读取磁盘文件。
            Assert.AreEqual(value, storage.GetString("name"));
            Assert.AreEqual(-123, storage.GetInt("score"));
            Assert.IsTrue(storage.GetBool("done"));
            Assert.AreEqual(new Vector3(1, -2, 3.25f), storage.GetVector3("position"));
        }

        [Test]
        public void PlayerPrefsPreservesLegacyValuesAndOnlyRemovesSelectedKey()
        {
            string key = "F8Storage-" + Guid.NewGuid().ToString("N");
            storage.SetLocation(StorageManager.Location.PlayerPrefs);
            try
            {
                PlayerPrefs.SetInt(key, 42);
                Assert.AreEqual(42, storage.GetInt(key));
                storage.SetFloat(key + "-volume", 0.75f);
                storage.Remove(key);
                Assert.IsFalse(PlayerPrefs.HasKey(key));
                Assert.AreEqual(0.75f, PlayerPrefs.GetFloat(key + "-volume"));
            }
            finally
            {
                PlayerPrefs.DeleteKey(key);
                PlayerPrefs.DeleteKey(key + "-volume");
            }
        }

        [Test]
        public void UserKeysAreIndependentOfGlobalAndOtherUserData()
        {
            storage.SetInt("value", 10);
            storage.SetUser("a");
            storage.SetInt("value", 20, true);
            storage.SetUser("b");
            Assert.AreEqual(-1, storage.GetInt("value", -1, true));
            storage.SetInt("value", 30, true);
            storage.Remove("value", true);
            Assert.AreEqual(-1, storage.GetInt("value", -1, true));
            storage.SetUser("a");
            Assert.AreEqual(20, storage.GetInt("value", user: true));
            Assert.AreEqual(10, storage.GetInt("value"));
        }

        [Test]
        public void DictionaryAndStackPreserveKeysAndPopOrderAcrossReload()
        {
            storage.SetDictionary("items", new Dictionary<int, string> { [2] = "二", [9] = "nine" });
            storage.SetStack("steps", new Stack<int>(new[] { 3, 5, 7 }));
            Assert.IsTrue(storage.Save());
            storage.Configure(storage.Config);
            Assert.AreEqual("二", storage.GetDictionary<int, string>("items")[2]);
            CollectionAssert.AreEqual(new[] { 7, 5, 3 }, storage.GetStack<int>("steps"));
        }

        [Test]
        public void FileClearAlsoResetsCacheAndDoesNotResaveOldValues()
        {
            storage.Set("score", 42);
            storage.Save();
            storage.Clear();
            Assert.AreEqual(-1, storage.Get("score", -1));
            Assert.IsTrue(storage.Save());
            Assert.IsFalse(File.Exists(path));
        }
    }
}
