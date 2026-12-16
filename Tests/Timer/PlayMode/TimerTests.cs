using System.Collections;
using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class TimerTests
    {
        private TimerManager manager;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            ModuleCenter.CreateModule<MessageManager>();
            manager = ModuleCenter.CreateModule<TimerManager>();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ModuleCenter.DestroyModule<TimerManager>();
            ModuleCenter.DestroyModule<MessageManager>();
            yield return null;
        }

        [Test]
        public void DelayPreservesRemainderAcrossCatchUpPauseAndReset()
        {
            var timer = new Timer();
            timer.Init(this, 1, step: 2, delay: 3, field: 5);
            Assert.AreEqual(0, timer.Update(2));
            Assert.AreEqual(3, timer.Update(6));
            timer.IsPaused = true;
            Assert.AreEqual(0, timer.Update(100));
            timer.IsPaused = false;
            Assert.AreEqual(1, timer.Update(1));
            timer.IsFinish = true;
            timer.Field = 0;
            timer.Reset();
            Assert.IsFalse(timer.IsFinish);
            Assert.AreEqual(5, timer.Field);
            Assert.AreEqual(0, timer.Update(2));
            Assert.AreEqual(1, timer.Update(1));
        }

        [Test]
        public void FrameTimerPausesRestartsAndCompletesOnceAfterLastTick()
        {
            var events = new List<string>();
            int id = manager.AddTimerFrame(this, 2, 2, 2, () => events.Add("tick"), () => events.Add("done"), true);
            manager.OnUpdate();
            manager.Pause(id);
            manager.OnUpdate();
            Assert.IsEmpty(events);
            manager.Resume(id);
            manager.OnUpdate();
            CollectionAssert.AreEqual(new[] { "tick" }, events);
            manager.Restart(id);
            for (int i = 0; i < 6; i++) manager.OnUpdate();
            CollectionAssert.AreEqual(new[] { "tick", "tick", "tick", "done" }, events);
        }

        [Test]
        public void CancelledIdCannotStopReusedTimer()
        {
            int cancelled = manager.AddTimerFrame(1, () => Assert.Fail("cancelled"), true);
            manager.RemoveTimer(cancelled);
            manager.OnUpdate();
            int calls = 0;
            int next = manager.AddTimerFrame(1, () => calls++, true);
            Assert.AreNotEqual(cancelled, next);
            manager.RemoveTimer(cancelled);
            manager.OnUpdate();
            manager.OnUpdate();
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void NewlyCreatedTimerWaitsUntilNextPoll()
        {
            int calls = 0;
            manager.AddTimerFrame(1, () => manager.AddTimerFrame(1, () => calls++, true), true);
            manager.OnUpdate();
            Assert.AreEqual(0, calls);
            manager.OnUpdate();
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void LoopCanRemoveItselfDuringCatchUp()
        {
            int id = 0, calls = 0;
            id = manager.AddTimerFrame(this, 0.25f, 0.25f, -1, () =>
            {
                calls++;
                manager.RemoveTimer(id);
            }, null, true);
            manager.OnUpdate();
            manager.OnUpdate();
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void PausingDuringCatchUpStopsRemainingTicksUntilResumed()
        {
            int id = 0, calls = 0;
            id = manager.AddTimerFrame(this, 0.25f, 0.25f, -1, () =>
            {
                if (++calls == 1) manager.Pause(id);
            }, null, true);
            manager.OnUpdate();
            manager.OnUpdate();
            Assert.AreEqual(1, calls);
            manager.Resume(id);
            manager.OnUpdate();
            Assert.AreEqual(5, calls);
        }

        [Test]
        public void FocusEventsSuspendAndResumeTimers()
        {
            manager.AddListenerApplicationFocus();
            int calls = 0;
            manager.AddTimerFrame(1, true, () => calls++, true);
            MessageManager.Instance.DispatchEvent(MessageEvent.NotApplicationFocus);
            manager.OnUpdate();
            Assert.AreEqual(0, calls);
            MessageManager.Instance.DispatchEvent(MessageEvent.ApplicationFocus);
            manager.OnUpdate();
            Assert.AreEqual(1, calls);
        }

        [UnityTest]
        public IEnumerator TerminationWithoutFocusSubscriptionDoesNotRequireMessageManager()
        {
            ModuleCenter.DestroyModule<MessageManager>();
            yield return null;
            Assert.IsTrue(ModuleCenter.DestroyModule<TimerManager>());
            Assert.IsFalse(ModuleCenter.Contains<MessageManager>());
        }

        [UnityTest]
        public IEnumerator DestroyedOwnerCancelsBothTickAndCompletion()
        {
            var owner = new GameObject("timer owner");
            manager.AddTimerFrame(owner, 1, 1, 1, () => Assert.Fail("tick"), () => Assert.Fail("complete"), true);
            Object.Destroy(owner);
            yield return null;
            manager.OnUpdate();
            manager.OnUpdate();
        }
    }
}
