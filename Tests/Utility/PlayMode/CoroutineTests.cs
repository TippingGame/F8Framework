using System.Collections;
using System.Collections.Generic;
using System.Linq;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class CoroutineTests
    {
        private CoroutineHelper helper;

        [SetUp]
        public void SetUp() => helper = new GameObject("F8 coroutine tests").AddComponent<CoroutineHelper>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (helper == null) yield break;
            helper.StopAllDelayTask();
            helper.StopAllConditionTask();
            helper.StopAllCoroutineActionTask();
            Object.Destroy(helper.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DestroyingHostReturnsAllPendingTasksWithoutInvokingThem()
        {
            int Borrowed() => ReferencePool.GetAllReferencePoolInfos()
                .Where(info => info.Type.DeclaringType == typeof(CoroutineHelper))
                .Sum(info => info.UsingReferenceCount);
            int before = Borrowed();
            int calls = 0;
            helper.enabled = false;
            helper.AddConditionTask(() => false, () => calls++, 60);
            helper.AddDelayTask(60, () => calls++);
            helper.AddCoroutine(EmptyRoutine(), _ => calls++);
            helper.AddCoroutineActionTask(() => calls++);
            Object.Destroy(helper.gameObject);
            yield return null;
            Assert.AreEqual(0, calls);
            Assert.AreEqual(before, Borrowed());
        }

        private static IEnumerator EmptyRoutine()
        {
            yield return null;
        }

        [UnityTest]
        public IEnumerator CoroutineQueuedByStartCallbackWaitsForNextUpdate()
        {
            var frames = new List<int>();
            helper.AddCoroutine(EmptyRoutine(), routine =>
            {
                frames.Add(Time.frameCount);
                helper.AddCoroutine(EmptyRoutine(), next => frames.Add(Time.frameCount));
            });
            for (int i = 0; i < 5 && frames.Count < 2; i++) yield return null;
            Assert.AreEqual(2, frames.Count);
            Assert.Greater(frames[1], frames[0]);
        }

        [UnityTest]
        public IEnumerator ImmediateDelayRunsOnceAndRemovedTaskStaysCancelled()
        {
            var results = new List<string>();
            long cancelled = helper.AddDelayTask(0, () => results.Add("removed"));
            helper.AddDelayTask(-1, () => results.Add("due"));
            helper.RemoveDelayTask(cancelled);
            yield return null;
            yield return null;
            CollectionAssert.AreEqual(new[] { "due" }, results);
        }

        [UnityTest]
        public IEnumerator ConditionOnlyFiresOnceAndTimeoutNeverCallsBack()
        {
            bool ready = false;
            var results = new List<string>();
            helper.AddConditionTask(() => ready, () => results.Add("ready"), 10);
            helper.AddConditionTask(() => ready, () => results.Add("expired"), 0);
            yield return null;
            Assert.IsEmpty(results);
            ready = true;
            yield return null;
            yield return null;
            CollectionAssert.AreEqual(new[] { "ready" }, results);
        }

        [UnityTest]
        public IEnumerator ActionTasksRunOnePerFrameAndSkipCancelledIds()
        {
            var frames = new List<int>();
            helper.AddCoroutineActionTask(() => frames.Add(Time.frameCount));
            long cancelled = helper.AddCoroutineActionTask(() => Assert.Fail("cancelled"));
            helper.AddCoroutineActionTask(() => frames.Add(Time.frameCount));
            helper.RemoveCoroutineActionTask(cancelled);
            for (int i = 0; i < 6 && frames.Count < 2; i++) yield return null;
            Assert.AreEqual(2, frames.Count);
            Assert.AreEqual(frames[0] + 1, frames[1]);
        }

        [UnityTest]
        public IEnumerator ActionCanClearQueueAndRestartItFromCallback()
        {
            var results = new List<string>();
            helper.AddCoroutineActionTask(() =>
            {
                results.Add("first");
                helper.StopAllCoroutineActionTask();
                helper.AddCoroutineActionTask(() => results.Add("new"));
            });
            helper.AddCoroutineActionTask(() => results.Add("old"));
            for (int i = 0; i < 5; i++) yield return null;
            CollectionAssert.AreEqual(new[] { "first", "new" }, results);
        }

        [UnityTest]
        public IEnumerator CancelledConditionCannotInvokeActionOfReusedTask()
        {
            int calls = 0;
            long id = 0;
            id = helper.AddConditionTask(() =>
            {
                helper.RemoveConditionTask(id);
                helper.AddConditionTask(() => false, () => calls++, 10);
                return true;
            }, () => calls++, 10);
            yield return null;
            yield return null;
            Assert.AreEqual(0, calls);
        }

        [UnityTest]
        public IEnumerator DelayCanCancelNextTaskAndQueueAReplacement()
        {
            var results = new List<string>();
            long next = 0;
            helper.AddDelayTask(0, () =>
            {
                results.Add("first");
                helper.RemoveDelayTask(next);
                helper.AddDelayTask(0, () => results.Add("replacement"));
            });
            next = helper.AddDelayTask(0, () => results.Add("cancelled"));
            yield return null;
            CollectionAssert.AreEqual(new[] { "first" }, results);
            yield return null;
            CollectionAssert.AreEqual(new[] { "first", "replacement" }, results);
        }

        [UnityTest]
        public IEnumerator ConditionCanCancelItsPeerWithoutSkippingThirdTask()
        {
            var results = new List<string>();
            long next = 0;
            helper.AddConditionTask(() => true, () =>
            {
                results.Add("first");
                helper.RemoveConditionTask(next);
            }, 10);
            next = helper.AddConditionTask(() => true, () => results.Add("cancelled"), 10);
            helper.AddConditionTask(() => true, () => results.Add("third"), 10);
            yield return null;
            yield return null;
            CollectionAssert.AreEqual(new[] { "first", "third" }, results);
        }
    }
}
