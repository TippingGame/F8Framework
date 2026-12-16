using System;
using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;

namespace F8Framework.Tests
{
    public class BlackboardTests
    {
        [Test]
        public void ReplacingValueTypeInvalidatesPreviousTypedReads()
        {
            var board = new Blackboard();
            board.SetValue("key", 5);
            Assert.IsTrue(board.TryGetValue<int>("key", out int value));
            Assert.AreEqual(5, value);
            board.SetValue("key", "changed");
            Assert.IsFalse(board.HasValue<int>("key"));
            Assert.AreEqual(typeof(string), board.GetValueType("key"));
            Assert.AreEqual(42, board.GetValue("key", 42));
            Assert.AreEqual("changed", board.GetValue<string>("key"));
            CollectionAssert.AreEquivalent(new[] { "key" }, board.GetAllKeys());
        }

        [Test]
        public void TypedCallbacksObserveCommittedValueAndUnsubscribe()
        {
            var board = new Blackboard();
            var seen = new List<int>();
            Action<string, int> listener = (key, value) =>
            {
                Assert.AreEqual(value, board.GetValue<int>(key));
                seen.Add(value);
            };
            board.RegisterValueChanged(listener);
            board.SetValue("count", 1);
            board.SetValue("count", 2);
            board.SetValue("name", "sample");
            board.UnregisterValueChanged(listener);
            board.SetValue("count", 3);
            CollectionAssert.AreEqual(new[] { 1, 2 }, seen);
        }

        [Test]
        public void OnlyExistingKeysEmitRemovalAndKeySnapshotsStayIndependent()
        {
            var board = new Blackboard();
            var removed = new List<string>();
            board.RegisterValueRemoved(removed.Add);
            board.SetValue<string>("a", null);
            board.SetValue("b", true);
            var keys = board.GetAllKeys();
            board.RemoveValue("a");
            board.RemoveValue("a");
            board.UnregisterValueRemoved(removed.Add);
            board.RemoveValue("b");
            board.SetValue("another", 1);
            board.Clear();
            CollectionAssert.AreEqual(new[] { "a" }, removed);
            CollectionAssert.AreEquivalent(new[] { "a", "b" }, keys);
            Assert.IsEmpty(board.GetAllKeys());
        }
    }
}
