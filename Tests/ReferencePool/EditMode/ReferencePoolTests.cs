using System.Linq;
using System.Collections;
using System.Reflection;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class ReferencePoolTests
    {
        public class Item : IReference
        {
            public string Value;
            public int Clears;
            public System.Action OnClear;

            public override bool Equals(object obj) => obj is Item item && item.Value == Value;
            public override int GetHashCode() => Value?.GetHashCode() ?? 0;

            public void Clear()
            {
                Value = null;
                Clears++;
                OnClear?.Invoke();
            }
        }

        private bool strict;
        private ReferencePoolInfo Info => ReferencePool.GetAllReferencePoolInfos().Single(i => i.Type == typeof(Item));

        [SetUp]
        public void SetUp()
        {
            strict = ReferencePool.EnableStrictCheck;
            ReferencePool.EnableStrictCheck = true;
            ReferencePool.RemoveAll<Item>();
        }

        [OneTimeTearDown]
        public void RemoveTestPool()
        {
            // RemoveAll 清空队列后仍保留统计项。只移除该测试类型，不影响其他池。
            var field = typeof(ReferencePool).GetField("SReferenceCollections", BindingFlags.Static | BindingFlags.NonPublic);
            var collections = (IDictionary)field.GetValue(null);
            lock (collections) collections.Remove(typeof(Item));
        }

        [TearDown]
        public void TearDown()
        {
            ReferencePool.RemoveAll<Item>();
            ReferencePool.EnableStrictCheck = strict;
        }

        [Test]
        public void TypedAndRuntimeTypeApisShareClearedObjectsAndCounters()
        {
            var before = Info;
            var item = ReferencePool.Acquire<Item>();
            item.Value = "transient";
            ReferencePool.Release(item);
            var reused = (Item)ReferencePool.Acquire(typeof(Item));
            Assert.AreSame(item, reused);
            Assert.IsNull(reused.Value);
            Assert.AreEqual(1, reused.Clears);
            Assert.AreEqual(before.UsingReferenceCount + 1, Info.UsingReferenceCount);
            ReferencePool.Release(reused);
            Assert.AreEqual(before.UsingReferenceCount, Info.UsingReferenceCount);
            Assert.AreEqual(before.AcquireReferenceCount + 2, Info.AcquireReferenceCount);
            Assert.AreEqual(before.ReleaseReferenceCount + 2, Info.ReleaseReferenceCount);
            Assert.AreEqual(before.AddReferenceCount + 1, Info.AddReferenceCount);
        }

        [Test]
        public void RemovingMoreThanAvailableKeepsBorrowedObjectAlive()
        {
            ReferencePool.Add(typeof(Item), 3);
            var item = ReferencePool.Acquire<Item>();
            item.Value = "held";
            int removed = Info.RemoveReferenceCount;
            ReferencePool.Remove<Item>(10);
            Assert.AreEqual(removed + 2, Info.RemoveReferenceCount);
            Assert.AreEqual(0, Info.UnusedReferenceCount);
            Assert.AreEqual("held", item.Value);
            ReferencePool.Release(item);
            Assert.AreEqual(1, Info.UnusedReferenceCount);
        }

        [Test]
        public void StrictDuplicateReleaseDoesNotClearTwiceOrCorruptCounts()
        {
            var item = ReferencePool.Acquire<Item>();
            ReferencePool.Release(item);
            var before = Info;
            LogAssert.Expect(LogType.Error, "The reference has been released.");
            ReferencePool.Release(item);
            Assert.AreEqual(1, item.Clears);
            Assert.AreEqual(1, Info.UnusedReferenceCount);
            Assert.AreEqual(before.ReleaseReferenceCount, Info.ReleaseReferenceCount);
            Assert.AreEqual(before.UsingReferenceCount, Info.UsingReferenceCount);
        }

        [Test]
        public void StrictCheckDistinguishesDifferentReferencesWithEqualValues()
        {
            var a = ReferencePool.Acquire<Item>();
            var b = ReferencePool.Acquire<Item>();
            Assert.AreNotSame(a, b);
            Assert.AreEqual(a, b);
            ReferencePool.Release(a);
            ReferencePool.Release(b);
            Assert.AreEqual(2, Info.UnusedReferenceCount);
            Assert.AreEqual(1, a.Clears);
            Assert.AreEqual(1, b.Clears);
        }

        [Test]
        public void StrictCheckRejectsReentrantReleaseWhileClearing()
        {
            var item = ReferencePool.Acquire<Item>();
            item.OnClear = () =>
            {
                item.OnClear = null;
                ReferencePool.Release(item);
            };
            LogAssert.Expect(LogType.Error, "The reference has been released.");
            ReferencePool.Release(item);
            Assert.AreEqual(1, item.Clears);
            Assert.AreEqual(1, Info.UnusedReferenceCount);
        }

        [Test]
        public void FailedClearLeavesReferenceBorrowedAndAllowsRetry()
        {
            var item = ReferencePool.Acquire<Item>();
            var before = Info;
            item.OnClear = () => throw new System.InvalidOperationException();
            Assert.Throws<System.InvalidOperationException>(() => ReferencePool.Release(item));
            Assert.AreEqual(0, Info.UnusedReferenceCount);
            Assert.AreEqual(before.UsingReferenceCount, Info.UsingReferenceCount);
            item.OnClear = null;
            ReferencePool.Release(item);
            Assert.AreSame(item, ReferencePool.Acquire<Item>());
            ReferencePool.Release(item);
        }

        [Test]
        public void NegativeCountsDoNotDecreaseCumulativeStatistics()
        {
            var before = Info;
            ReferencePool.Add<Item>(-1);
            ReferencePool.Add(typeof(Item), -2);
            ReferencePool.Remove(typeof(Item), -3);
            Assert.AreEqual(before.AddReferenceCount, Info.AddReferenceCount);
            Assert.AreEqual(before.RemoveReferenceCount, Info.RemoveReferenceCount);
            Assert.AreEqual(0, Info.UnusedReferenceCount);
        }

        [Test]
        public void StrictCheckRejectsInvalidTypeBeforeCreatingAPool()
        {
            int count = ReferencePool.Count;
            LogAssert.Expect(LogType.Error, "Reference type 'System.Object' is invalid.");
            Assert.IsNull(ReferencePool.Acquire(typeof(object)));
            Assert.AreEqual(count, ReferencePool.Count);
        }
    }
}
