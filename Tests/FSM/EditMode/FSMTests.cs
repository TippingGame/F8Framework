using System;
using System.Collections.Generic;
using System.Linq;
using F8Framework.Core;
using NUnit.Framework;

namespace F8Framework.Tests
{
    public class FSMTests
    {
        private class Owner { public bool Ready; }

        private class Idle : FSMState<Owner>
        {
            public int Inits, Enters, Updates, Late, Fixed, Exits, Stops;
            public Action Tick;
            public override void OnInitialization(IFSM<Owner> fsm) => Inits++;
            public override void OnStateEnter(IFSM<Owner> fsm) => Enters++;
            public override void OnStateUpdate(IFSM<Owner> fsm) { Updates++; Tick?.Invoke(); }
            public override void OnStateLateUpdate(IFSM<Owner> fsm) { Late++; Tick?.Invoke(); }
            public override void OnStateFixedUpdate(IFSM<Owner> fsm) { Fixed++; Tick?.Invoke(); }
            public override void OnStateExit(IFSM<Owner> fsm) => Exits++;
            public override void OnTermination(IFSM<Owner> fsm) => Stops++;
        }

        private class Active : Idle { }

        private class InvalidState : Idle
        {
            public override void OnInitialization(IFSM<Owner> fsm) => throw new InvalidOperationException();
        }

        private class ReadySwitch : FSMSwitch<Owner>
        {
            public override bool SwitchFunction(IFSM<Owner> fsm) => fsm.Owner.Ready;
        }

        private FSMManager manager;
        private Owner owner;

        [SetUp]
        public void Create()
        {
            owner = new Owner();
            manager = new FSMManager();
            manager.OnInit(null);
        }

        [TearDown]
        public void Destroy() => manager.OnTermination();

        [Test]
        public void SwitchUsesOwnerAndReportsBothStatesBeforeUpdatingNewState()
        {
            var idle = new Idle();
            var active = new Active();
            idle.AddSwitch(new ReadySwitch(), typeof(Active));
            var fsm = manager.CreateFSM(owner, idle, active);
            fsm.DefaultState = idle;
            fsm.ChangeToDefaultState();
            int changes = 0;
            fsm.OnStateChange += (old, next) =>
            {
                Assert.AreSame(idle, old);
                Assert.AreSame(active, next);
                Assert.AreEqual(0, active.Updates);
                changes++;
            };
            manager.OnUpdate();
            owner.Ready = true;
            manager.OnUpdate();
            Assert.AreEqual(1, changes);
            Assert.AreEqual(1, idle.Inits);
            Assert.AreEqual(1, idle.Updates);
            Assert.AreEqual(1, idle.Exits);
            Assert.AreEqual(1, active.Enters);
            Assert.AreEqual(1, active.Updates);
            Assert.AreSame(active, fsm.CurrentState);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GroupedMachineIsIndexedUpdatedAndDestroyedOnce(bool useList)
        {
            var state = new Idle();
            var fsm = useList
                ? manager.CreateFSM("npc", owner, "scene", new List<FSMState<Owner>> { state })
                : manager.CreateFSM("npc", owner, "scene", state);
            Assert.AreSame(fsm, manager.GetFSM<Owner>("npc"));
            Assert.AreEqual(1, manager.FSMCount);
            Assert.IsTrue(manager.PeekFSMGroup("scene", out var group));
            Assert.AreEqual(1, group.FSMCount);
            fsm.ChangeState<Idle>();
            manager.OnUpdate();
            manager.OnFixedUpdate();
            manager.OnLateUpdate();
            Assert.AreEqual(1, state.Updates);
            Assert.AreEqual(1, state.Fixed);
            Assert.AreEqual(1, state.Late);
            manager.DestoryFSM<Owner>("npc");
            Assert.AreEqual(0, group.FSMCount);
            Assert.AreEqual(0, manager.FSMCount);
            Assert.AreEqual(1, state.Exits);
            Assert.AreEqual(1, state.Stops);
        }

        [Test]
        public void MovingAndRemovingGroupDoesNotDestroyItsMachines()
        {
            var machine = manager.CreateFSM("npc", owner, new Idle());
            manager.SetFSMGroup<Owner>("npc", "first");
            Assert.IsTrue(manager.PeekFSMGroup("first", out var first));
            manager.SetFSMGroup<Owner>("npc", "second");
            Assert.AreEqual(0, first.FSMCount);
            Assert.IsTrue(manager.PeekFSMGroup("second", out var second));
            Assert.AreEqual(1, second.FSMCount);
            manager.RemoveFSMGroup("second");
            Assert.IsFalse(manager.HasFSMGroup("second"));
            Assert.AreSame(machine, manager.GetFSM<Owner>("npc"));
            Assert.IsFalse(machine.IsDestoryed);
        }

        [Test]
        public void ReusedMachineDropsPausedStateDefaultStateAndSubscriptions()
        {
            var first = manager.CreateFSM(owner, new Idle());
            first.DefaultState = first.GetAllState()[0];
            first.OnStateChange += (_, __) => Assert.Fail("Old subscription");
            manager.GetFSM<Owner>().Pause = true;
            manager.DestoryFSM<Owner>();
            Assert.IsNull(first.Owner);
            var state = new Idle();
            var next = manager.CreateFSM(new Owner(), state);
            Assert.IsNull(next.DefaultState);
            next.ChangeState<Idle>();
            manager.OnUpdate();
            Assert.AreEqual(1, state.Updates);
        }

        [Test]
        public void ReturningToDefaultExitsPreviousStateAndReportsTheTransition()
        {
            var idle = new Idle();
            var active = new Active();
            var machine = manager.CreateFSM(owner, idle, active);
            machine.DefaultState = idle;
            machine.ChangeState<Active>();
            FSMState<Owner> previous = null, next = null;
            machine.OnStateChange += (from, to) => { previous = from; next = to; };
            machine.ChangeToDefaultState();
            Assert.AreEqual(1, active.Exits);
            Assert.AreEqual(1, idle.Enters);
            Assert.AreSame(active, previous);
            Assert.AreSame(idle, next);
        }

        [TestCase("Update")]
        [TestCase("FixedUpdate")]
        [TestCase("LateUpdate")]
        public void StateCanReplaceAnotherMachineWithoutPollingItsReplacementEarly(string phase)
        {
            Action poll = manager.OnUpdate;
            if (phase == "FixedUpdate") poll = manager.OnFixedUpdate;
            if (phase == "LateUpdate") poll = manager.OnLateUpdate;
            var first = new Idle();
            int oldCalls = 0, newCalls = 0;
            manager.CreateFSM("first", owner, first).ChangeState<Idle>();
            manager.CreateFSM("second", owner, new Idle { Tick = () => oldCalls++ }).ChangeState<Idle>();
            first.Tick = () =>
            {
                first.Tick = null;
                manager.DestoryFSM<Owner>("second");
                manager.CreateFSM("second", owner, new Idle { Tick = () => newCalls++ }).ChangeState<Idle>();
            };
            poll();
            Assert.AreEqual(0, oldCalls);
            Assert.AreEqual(0, newCalls);
            poll();
            Assert.AreEqual(1, newCalls);
        }

        [Test]
        public void SelfDestructionDoesNotSkipRemainingMachines()
        {
            var first = new Idle { Tick = () => manager.DestoryFSM<Owner>("first") };
            var second = new Idle();
            manager.CreateFSM("first", owner, "test", first).ChangeState<Idle>();
            manager.CreateFSM("second", owner, "test", second).ChangeState<Idle>();
            manager.OnUpdate();
            Assert.AreEqual(1, first.Stops);
            Assert.AreEqual(1, second.Updates);
            Assert.AreEqual(1, manager.FSMCount);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RejectedCreationReleasesTheMachineAndInitializedStates(bool duplicate)
        {
            int Borrowed() => ReferencePool.GetAllReferencePoolInfos()
                .Where(info => typeof(IFSM<Owner>).IsAssignableFrom(info.Type))
                .Sum(info => info.UsingReferenceCount);
            var first = new Idle();
            int before = Borrowed();
            if (duplicate) Assert.Throws<ArgumentException>(() => manager.CreateFSM(owner, first, new Idle()));
            else Assert.Throws<InvalidOperationException>(() => manager.CreateFSM(owner, first, new InvalidState()));
            Assert.AreEqual(0, manager.FSMCount);
            Assert.AreEqual(first.Inits, first.Stops);
            Assert.AreEqual(before, Borrowed());
            Assert.IsNotNull(manager.CreateFSM(owner, new Idle()));
        }

        [Test]
        public void DuplicateOwnerTypeAndNameCannotReplaceAnExistingMachine()
        {
            var first = manager.CreateFSM("unique", owner, new Idle());
            Assert.Throws<ArgumentException>(() => manager.CreateFSM("unique", owner, "group", new Active()));
            Assert.AreSame(first, manager.GetFSM<Owner>("unique"));
            Assert.AreEqual(0, manager.FSMGroupCount);
        }
    }
}
