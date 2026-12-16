using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Core.Editor.Tests
{
    public sealed class ConfigDataSourceRegistryTests
    {
        private const string LowSourceId = "tests.low";
        private const string HighSourceId = "tests.high";
        private const string BrokenSourceId = "tests.broken";

        [TearDown]
        public void TearDown()
        {
            ConfigDataSourceRegistry.Unregister(LowSourceId);
            ConfigDataSourceRegistry.Unregister(HighSourceId);
            ConfigDataSourceRegistry.Unregister(BrokenSourceId);
        }

        [Test]
        public void HighestPriorityAvailableSourceWins()
        {
            ConfigDataSourceRegistry.Register(
                new TestSource(LowSourceId, int.MaxValue - 1, "low"));
            ConfigDataSourceRegistry.Register(
                new TestSource(HighSourceId, int.MaxValue, "high"));

            bool loaded = ConfigDataSourceRegistry.TryLoadAll(
                out Dictionary<string, object> data);

            Assert.IsTrue(loaded);
            Assert.AreEqual("high", data["value"]);
        }

        [Test]
        public void UnavailableSourceFallsBackToNextSource()
        {
            ConfigDataSourceRegistry.Register(
                new TestSource(BrokenSourceId, int.MaxValue, "broken", isAvailable: false));
            ConfigDataSourceRegistry.Register(
                new TestSource(LowSourceId, int.MaxValue - 1, "fallback"));

            bool loaded = ConfigDataSourceRegistry.TryLoadAll(
                out Dictionary<string, object> data);

            Assert.IsTrue(loaded);
            Assert.AreEqual("fallback", data["value"]);
        }

        [Test]
        public void FailedLoadDiscardsPartialDataBeforeFallback()
        {
            ConfigDataSourceRegistry.Register(new BrokenSource());
            ConfigDataSourceRegistry.Register(new TestSource(LowSourceId, int.MaxValue - 1, "ok"));
            var data = new Dictionary<string, object> { ["existing"] = 5 };
            LogAssert.Expect(LogType.Error, new Regex("配置数据源加载失败：tests.broken"));
            Assert.IsTrue(ConfigDataSourceRegistry.TryLoadAll(data));
            Assert.IsFalse(data.ContainsKey("partial"));
            Assert.AreEqual(5, data["existing"]);
            Assert.AreEqual("ok", data["value"]);
        }

        [Test]
        public void RegisterReplacesIdIgnoringCaseAndUnregisterIsIdempotent()
        {
            ConfigDataSourceRegistry.Register(new TestSource(HighSourceId, int.MaxValue, "old"));
            ConfigDataSourceRegistry.Register(new TestSource(HighSourceId.ToUpperInvariant(), int.MaxValue, "new"));
            Assert.IsTrue(ConfigDataSourceRegistry.TryLoadAll(out var data));
            Assert.AreEqual("new", data["value"]);
            Assert.IsTrue(ConfigDataSourceRegistry.Unregister(HighSourceId));
            Assert.IsFalse(ConfigDataSourceRegistry.Unregister(HighSourceId));
        }

        private sealed class BrokenSource : IConfigDataSource
        {
            public string Id => BrokenSourceId;
            public int Priority => int.MaxValue;
            public bool IsAvailable => true;

            public void LoadAll(IDictionary<string, object> destination)
            {
                destination["partial"] = true;
                throw new System.InvalidOperationException("test failure");
            }
        }

        private sealed class TestSource : IConfigDataSource
        {
            private readonly string value;
            private readonly bool isAvailable;

            public TestSource(
                string id,
                int priority,
                string value,
                bool isAvailable = true)
            {
                Id = id;
                Priority = priority;
                this.value = value;
                this.isAvailable = isAvailable;
            }

            public string Id { get; }
            public int Priority { get; }
            public bool IsAvailable => isAvailable;

            public void LoadAll(IDictionary<string, object> destination)
            {
                destination["value"] = value;
            }
        }
    }
}
