using System;
using System.Collections.Generic;
using System.Reflection;
using F8Framework.Core;
using NUnit.Framework;
using Mapping = F8Framework.Core.AssetBundleMap.AssetMapping;

namespace F8Framework.Tests
{
    public class HotUpdateManagerTests
    {
        private GameVersion local, remote;
        private Dictionary<string, Mapping> localMap, remoteMap;
        private Func<string> address;
        private HotUpdateManager manager;

        [SetUp]
        public void SetUp()
        {
            local = GameConfig.LocalGameVersion;
            remote = GameConfig.RemoteGameVersion;
            localMap = AssetBundleMap.Mappings;
            remoteMap = GameConfig.RemoteAssetBundleMap;
            address = (Func<string>)typeof(GameConfig).GetField("_assetRemoteAddressGetter",
                BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            GameConfig.LocalGameVersion = new GameVersion("1.9", "https://test.invalid/assets", true);
            GameConfig.RemoteGameVersion = new GameVersion("1.10");
            GameConfig.SetAssetRemoteFinalAddressGetter(null);
            AssetBundleMap.Mappings = new Dictionary<string, Mapping>();
            GameConfig.RemoteAssetBundleMap = new Dictionary<string, Mapping>();
            manager = new HotUpdateManager();
        }

        [TearDown]
        public void TearDown()
        {
            GameConfig.LocalGameVersion = local;
            GameConfig.RemoteGameVersion = remote;
            GameConfig.RemoteAssetBundleMap = remoteMap;
            AssetBundleMap.Mappings = localMap;
            GameConfig.SetAssetRemoteFinalAddressGetter(address);
            manager.OnTermination();
        }

        private static Mapping Bundle(string hash)
        {
            return new Mapping
            {
                AbName = "F8Test-" + Guid.NewGuid().ToString("N") + ".ab",
                Version = "1.10", Size = "768", MD5 = hash
            };
        }

        [TestCase("1.10", "1.9.99", 1)]
        [TestCase("2.1", "2.1.0.0", 0)]
        [TestCase("3.4.0.1", "3.4.1", -1)]
        public void VersionComparesNumericSegments(string a, string b, int order)
        {
            Assert.AreEqual(order, GameConfig.CompareVersions(a, b));
        }

        [Test]
        public void RemoteBaseAddsPlatformOnlyOnceAndNormalizesSeparators()
        {
            string root = "https://test.invalid/game";
            string final = root + "/Remote/" + URLSetting.GetPlatformName();
            Assert.AreEqual(final, GameConfig.BuildAssetRemoteAddress(root));
            Assert.AreEqual(final, GameConfig.BuildAssetRemoteAddress(root + "/Remote/"));
            GameConfig.SetAssetRemoteBaseAddressGetter(() => final + "/");
            Assert.AreEqual(final + "/data/file.ab", GameConfig.CombineAssetRemoteUrl("/data", null, @"\file.ab"));
        }

        [Test]
        public void DownloadPlanIncludesOnlyChangedAndNewBundlesAndTotalsTheirBytes()
        {
            AssetBundleMap.Mappings["same"] = Bundle("same");
            AssetBundleMap.Mappings["changed"] = Bundle("old");
            var map = GameConfig.RemoteAssetBundleMap;
            map["same"] = Bundle("same");
            map["changed"] = Bundle("new");
            map["added"] = Bundle("added");
            map["no checksum"] = Bundle("");
            var result = manager.CheckHotUpdate();
            Assert.AreEqual(1536, result.AllSize);
            CollectionAssert.AreEquivalent(new[] { "changed", "added" }, result.DownloadInfos.ConvertAll(item => item.Name));
            foreach (var item in result.DownloadInfos)
            {
                Assert.AreEqual(768, item.ExpectedSize);
                Assert.AreEqual(map[item.Name].MD5, item.ExpectedMd5);
                StringAssert.StartsWith("https://test.invalid/assets/", item.RemoteUrl);
                StringAssert.EndsWith("/" + map[item.Name].AbName, item.RemoteUrl);
                Assert.IsFalse(item.Append);
            }
        }

        [Test]
        public void DisabledOrCurrentVersionDoesNotScheduleDownloads()
        {
            GameConfig.RemoteAssetBundleMap["new"] = Bundle("new");
            GameConfig.LocalGameVersion.EnableHotUpdate = false;
            Assert.IsEmpty(manager.CheckHotUpdate().DownloadInfos);
            GameConfig.LocalGameVersion.EnableHotUpdate = true;
            GameConfig.LocalGameVersion.Version = "1.10.0";
            Assert.IsEmpty(manager.CheckHotUpdate().DownloadInfos);
        }

        [Test]
        public void ExtractBundlePathHandlesBothSeparators()
        {
            Assert.AreEqual("AssetBundles/a/b", HotUpdateManager.GetAssetBundlesPath(@"root\AssetBundles\a\b"));
            Assert.AreEqual("", HotUpdateManager.GetAssetBundlesPath("root/no-bundle"));
        }
    }
}
