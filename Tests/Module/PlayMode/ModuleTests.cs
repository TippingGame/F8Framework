using System;
using System.Collections;
using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class ModuleTests
    {
        public class Probe : IModule
        {
            public object Parameter;
            public int Starts, Stops;
            public Action Tick;
            public void OnInit(object parameter) { Parameter = parameter; Starts++; }
            public void OnUpdate() => Tick();
            public void OnLateUpdate() => Tick();
            public void OnFixedUpdate() => Tick();
            public void OnTermination() => Stops++;
        }

        [UpdateRefresh, LateUpdateRefresh, FixedUpdateRefresh]
        public class First : Probe { }

        [UpdateRefresh, LateUpdateRefresh, FixedUpdateRefresh]
        public class Second : Probe { }

        [TearDown]
        public void TearDown()
        {
            ModuleCenter.DestroyModule<First>();
            ModuleCenter.DestroyModule<Second>();
            ModuleCenter.DestroyModule<Probe>();
        }

        [Test]
        public void DuplicateCreationPreservesInitialParameterAndTerminatesOnlyOnce()
        {
            var parameter = new object();
            var module = ModuleCenter.CreateModule<Probe>(parameter);
            Assert.AreSame(module, ModuleCenter.CreateModule<Probe>(new object()));
            Assert.AreSame(module, ModuleCenter.GetModule<Probe>());
            Assert.AreSame(parameter, module.Parameter);
            Assert.AreEqual(1, module.Starts);
            Assert.IsTrue(ModuleCenter.DestroyModule<Probe>());
            Assert.IsFalse(ModuleCenter.Contains(typeof(Probe)));
            Assert.IsFalse(ModuleCenter.DestroyModule<Probe>());
            Assert.AreEqual(1, module.Stops);
            Assert.AreNotSame(module, ModuleCenter.CreateModule<Probe>());
        }

        [UnityTest]
        public IEnumerator EachPhaseHonoursPriorityAndSkipsUnmarkedModules()
        {
            var order = new List<int>();
            ModuleCenter.CreateModule<Second>(20).Tick = () => order.Add(2);
            ModuleCenter.CreateModule<First>(10).Tick = () => order.Add(1);
            ModuleCenter.CreateModule<Probe>().Tick = () => Assert.Fail("No update attributes");
            yield return null;
            ModuleCenter.Update();
            ModuleCenter.FixedUpdate();
            ModuleCenter.LateUpdate();
            CollectionAssert.AreEqual(new[] { 1, 2, 1, 2, 1, 2 }, order);
        }

        [Test]
        public void DefaultPriorityFollowsCreationOrder()
        {
            var order = new List<int>();
            ModuleCenter.CreateModule<First>().Tick = () => order.Add(1);
            ModuleCenter.CreateModule<Second>().Tick = () => order.Add(2);
            ModuleCenter.LateUpdate();
            CollectionAssert.AreEqual(new[] { 1, 2 }, order);
        }

        [UnityTest]
        public IEnumerator SelfRemovalDoesNotSkipNextModuleInAnyPhase()
        {
            foreach (Action tick in new Action[] { ModuleCenter.Update, ModuleCenter.FixedUpdate, ModuleCenter.LateUpdate })
            {
                yield return null;
                var first = ModuleCenter.CreateModule<First>();
                first.Tick = () => ModuleCenter.DestroyModule<First>();
                int calls = 0;
                ModuleCenter.CreateModule<Second>().Tick = () => calls++;
                tick();
                Assert.AreEqual(1, first.Stops);
                Assert.AreEqual(1, calls, tick.Method.Name);
                ModuleCenter.DestroyModule<Second>();
            }
        }

        [Test]
        public void ModuleCreatedDuringCallbackStartsNextPollInPriorityOrder()
        {
            var order = new List<string>();
            var first = ModuleCenter.CreateModule<First>(20);
            first.Tick = () =>
            {
                order.Add("first");
                first.Tick = () => order.Add("first");
                ModuleCenter.CreateModule<Second>(10).Tick = () => order.Add("second");
            };
            ModuleCenter.LateUpdate();
            CollectionAssert.AreEqual(new[] { "first" }, order);
            ModuleCenter.LateUpdate();
            CollectionAssert.AreEqual(new[] { "first", "second", "first" }, order);
        }

        [Test]
        public void ThrowingAfterSelfRemovalDoesNotLeaveAnOldInstanceInTheNextPoll()
        {
            var first = ModuleCenter.CreateModule<First>();
            first.Tick = () =>
            {
                ModuleCenter.DestroyModule<First>();
                throw new InvalidOperationException("update");
            };
            Assert.Throws<InvalidOperationException>(ModuleCenter.FixedUpdate);
            int calls = 0;
            ModuleCenter.CreateModule<First>().Tick = () => calls++;
            ModuleCenter.FixedUpdate();
            Assert.AreEqual(1, first.Stops);
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void RemovingUpcomingModuleSkipsItInCurrentAndLaterPhases()
        {
            ModuleCenter.CreateModule<First>().Tick = () => ModuleCenter.DestroyModule<Second>();
            var second = ModuleCenter.CreateModule<Second>();
            second.Tick = () => Assert.Fail("Already terminated");
            ModuleCenter.FixedUpdate();
            ModuleCenter.LateUpdate();
            Assert.AreEqual(1, second.Stops);
        }
    }
}
