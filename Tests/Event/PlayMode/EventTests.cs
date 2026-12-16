using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class EventTests
    {
        private enum Signal { Changed = 51 }

        private MessageManager messages;

        [SetUp]
        public void SetUp()
        {
            messages = ModuleCenter.CreateModule<MessageManager>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ModuleCenter.DestroyModule<MessageManager>();
            yield return null;
        }

        [Test]
        public void EnumAndIntegerAddressSameTypedListenerWithoutDuplicates()
        {
            var seen = new List<string>();
            Action<int, string> listener = (id, name) => seen.Add(name + id);
            messages.AddEventListener(Signal.Changed, listener, this);
            messages.AddEventListener(51, listener, this);
            messages.DispatchEvent(51, 7, "item");
            messages.RemoveEventListener(51, listener, this);
            messages.DispatchEvent(Signal.Changed, 8, "next");
            CollectionAssert.AreEqual(new[] { "item7" }, seen);
        }

        [Test]
        public void ScopedListenersUseDispatcherAsDefaultOwnerAndClearIndependently()
        {
            var local = new EventDispatcher();
            int scoped = 0, global = 0;
            local.AddEventListener(1, () => scoped++);
            messages.AddEventListener(1, () => global++, this);
            local.DispatchEvent(1);
            local.Clear();
            messages.DispatchEvent(1);
            Assert.AreEqual(1, scoped);
            Assert.AreEqual(2, global);
        }

        [Test]
        public void ScopedTypedListenersCanBeRemovedWithoutPassingTheirOwner()
        {
            var local = new EventDispatcher();
            var seen = new List<int>();
            Action<int> one = seen.Add;
            Action<int, int> two = (a, b) => seen.Add(a + b);
            Action<int, int, int> three = (a, b, c) => seen.Add(a + b + c);
            Action<int, int, int, int> four = (a, b, c, d) => seen.Add(a + b + c + d);
            Action<int, int, int, int, int> five = (a, b, c, d, e) => seen.Add(a + b + c + d + e);
            Action<int, int, int, int, int, int> six = (a, b, c, d, e, f) => seen.Add(a + b + c + d + e + f);
            Action<int, int, int, int, int, int, int> seven = (a, b, c, d, e, f, g) => seen.Add(a + b + c + d + e + f + g);
            local.AddEventListener(1, one);
            local.AddEventListener(2, two);
            local.AddEventListener(3, three);
            local.AddEventListener(4, four);
            local.AddEventListener(5, five);
            local.AddEventListener(6, six);
            local.AddEventListener(7, seven);
            void Dispatch()
            {
                local.DispatchEvent(1, 1);
                local.DispatchEvent(2, 1, 2);
                local.DispatchEvent(3, 1, 2, 3);
                local.DispatchEvent(4, 1, 2, 3, 4);
                local.DispatchEvent(5, 1, 2, 3, 4, 5);
                local.DispatchEvent(6, 1, 2, 3, 4, 5, 6);
                local.DispatchEvent(7, 1, 2, 3, 4, 5, 6, 7);
            }
            Dispatch();
            local.RemoveEventListener(1, one);
            local.RemoveEventListener(2, two);
            local.RemoveEventListener(3, three);
            local.RemoveEventListener(4, four);
            local.RemoveEventListener(5, five);
            local.RemoveEventListener(6, six);
            local.RemoveEventListener(7, seven);
            Dispatch();
            CollectionAssert.AreEqual(new[] { 1, 3, 6, 10, 15, 21, 28 }, seen);
        }

        [Test]
        public void RemovingIdFromDispatcherDoesNotRemoveOtherOwners()
        {
            var local = new EventDispatcher();
            int count = 0;
            local.AddEventListener(1, () => Assert.Fail(), local);
            messages.AddEventListener(1, () => count++, this);
            local.RemoveEventListener(1);
            messages.DispatchEvent(1);
            Assert.AreEqual(1, count);
        }

        [UnityTest]
        public IEnumerator DuplicateComponentCannotResetActiveMessageManager()
        {
            var extra = new GameObject("duplicate").AddComponent<MessageManager>();
            yield return null;
            Assert.IsTrue(extra == null);
            Assert.AreSame(messages, MessageManager.Instance);
        }

        [Test]
        public void ThrowingListenerDoesNotPoisonNextDispatch()
        {
            int calls = 0;
            messages.AddEventListener(1, () =>
            {
                if (++calls == 1) throw new InvalidOperationException("first dispatch");
            }, this);
            Assert.Throws<InvalidOperationException>(() => messages.DispatchEvent(1));
            messages.DispatchEvent(1);
            Assert.AreEqual(2, calls);
        }

        [Test]
        public void NestedDispatchKeepsOuterRecursionGuardUntilCallbackReturns()
        {
            int calls = 0;
            messages.AddEventListener(2, () => { }, this);
            messages.AddEventListener(1, () =>
            {
                if (++calls > 1) return;
                messages.DispatchEvent(2);
                messages.DispatchEvent(1);
            }, this);
            LogAssert.Expect(LogType.Error, new Regex("消息死循环"));
            messages.DispatchEvent(1);
            Assert.AreEqual(1, calls);
        }

        [UnityTest]
        public IEnumerator AsyncListenersRunInOrderAcrossFramesAndCanRestart()
        {
            var order = new List<int>();
            messages.AddEventListener<int>(1, value => order.Add(value), this);
            messages.AddEventListener<int>(1, value => order.Add(value + 1), this);
            messages.DispatchEventAsync(1, 10);
            CollectionAssert.AreEqual(new[] { 10 }, order);
            for (int i = 0; i < 5 && order.Count < 2; i++) yield return null;
            CollectionAssert.AreEqual(new[] { 10, 11 }, order);
            messages.DispatchEventAsync(1, 20);
            messages.Clear();
            yield return null;
            CollectionAssert.AreEqual(new[] { 10, 11, 20 }, order);
        }

        [UnityTest]
        public IEnumerator EnqueuingDuringFirstCallbackPreservesFrameBudgetAndFifoOrder()
        {
            var order = new List<int>();
            var frames = new List<int>();
            Action<int> record = i => { order.Add(i); frames.Add(Time.frameCount); };
            messages.AddEventListener(2, () => record(3), this);
            messages.AddEventListener(1, () =>
            {
                record(1);
                messages.DispatchEventAsync(2);
            }, this);
            messages.AddEventListener(1, () => record(2), this);
            messages.DispatchEventAsync(1);
            for (int i = 0; i < 5 && order.Count < 3; i++) yield return null;
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, order);
            Assert.Less(frames[0], frames[1]);
            Assert.Less(frames[1], frames[2]);
        }

        [UnityTest]
        public IEnumerator ClearingFromAsyncCallbackCancelsPendingWorkAndAllowsFreshDispatch()
        {
            int calls = 0;
            messages.AddEventListener(1, () =>
            {
                calls++;
                messages.Clear();
            }, this);
            messages.DispatchEventAsync(1);
            yield return null;
            messages.AddEventListener(2, () => calls++, this);
            messages.DispatchEventAsync(2);
            yield return null;
            Assert.AreEqual(2, calls);
        }

        [UnityTest]
        public IEnumerator ExceptionOnLaterFrameDoesNotBlockFutureAsyncDispatches()
        {
            var seen = new List<int>();
            messages.AddEventListener(1, () => seen.Add(1), this);
            messages.AddEventListener(1, () => throw new InvalidOperationException("async listener failed"), this);
            messages.AddEventListener(2, () => seen.Add(2), this);
            LogAssert.Expect(LogType.Exception, new Regex("InvalidOperationException: async listener failed"));
            messages.DispatchEventAsync(1);
            yield return null;
            yield return null;
            messages.DispatchEventAsync(2);
            yield return null;
            CollectionAssert.AreEqual(new[] { 1, 2 }, seen);
        }

        [UnityTest]
        public IEnumerator ClearDuringDispatchDiscardsPendingListeners()
        {
            int calls = 0;
            messages.AddEventListener(1, messages.Clear, this);
            messages.AddEventListener(1, () => calls++, this);
            messages.DispatchEventAsync(1);
            yield return null;
            yield return null;
            Assert.AreEqual(0, calls);
        }

        [UnityTest]
        public IEnumerator DestroyedOwnerIsIgnoredAndOtherListenersContinue()
        {
            var owner = new GameObject("temporary listener");
            messages.AddEventListener(1, () => Assert.Fail("Owner was destroyed"), owner);
            int calls = 0;
            messages.AddEventListener(1, () => calls++, this);
            UnityEngine.Object.Destroy(owner);
            yield return null;
            messages.DispatchEvent(1);
            Assert.AreEqual(1, calls);
        }
    }
}
