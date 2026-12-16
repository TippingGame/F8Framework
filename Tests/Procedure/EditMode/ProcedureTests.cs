using System;
using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;

namespace F8Framework.Tests
{
    public class ProcedureTests
    {
        // 使用封闭泛型作为测试节点，避免实际游戏的自动发现注册测试类型。
        private sealed class Stage<T> : ProcedureNode
        {
            public readonly List<string> Calls = new List<string>();
            public override void OnInit(ProcedureProcessor processor) => Calls.Add("init");
            public override void OnEnter(ProcedureProcessor processor) => Calls.Add("enter");
            public override void OnUpdate(ProcedureProcessor processor) => Calls.Add("update");
            public override void OnExit(ProcedureProcessor processor) => Calls.Add("exit");
            public override void OnDestroy(ProcedureProcessor processor) => Calls.Add("destroy");
        }

        private ProcedureProcessor processor;
        private Stage<int> first;
        private Stage<string> second;
        private readonly List<Type> added = new List<Type>();
        private readonly List<Type> removed = new List<Type>();

        [SetUp]
        public void SetUp()
        {
            added.Clear();
            removed.Clear();
            processor = new ProcedureProcessor(null);
            processor.OnProcedureNodeAdd += added.Add;
            processor.OnProcedureNodeRemove += removed.Add;
            first = new Stage<int>();
            second = new Stage<string>();
            processor.AddNodes(first, second);
        }

        [Test]
        public void DuplicateNodeDoesNotReplaceOriginalOrEmitAnotherAdd()
        {
            Assert.IsFalse(processor.AddNode(new Stage<int>()));
            Assert.IsTrue(processor.PeekNode(first.GetType(), out var node));
            Assert.AreSame(first, node);
            Assert.AreEqual(2, processor.NodeCount);
            CollectionAssert.AreEqual(new[] { first.GetType(), second.GetType() }, added);
        }

        [Test]
        public void TransitionReportsTypesAndUpdatesOnlyCurrentNode()
        {
            var changes = new List<(Type, Type)>();
            processor.OnProcedureNodeChange += (before, after) => changes.Add((before, after));
            processor.ChangeNode(first.GetType());
            processor.Refresh();
            processor.ChangeNode(second.GetType());
            processor.ChangeNode(typeof(Stage<double>));
            processor.Refresh();
            CollectionAssert.AreEqual(new[] { "init", "enter", "update", "exit" }, first.Calls);
            CollectionAssert.AreEqual(new[] { "init", "enter", "update" }, second.Calls);
            CollectionAssert.AreEqual(new[] { ((Type)null, first.GetType()), (first.GetType(), second.GetType()) }, changes);
        }

        [Test]
        public void RemovingActiveNodeExitsBeforeDestroyAndStopsPolling()
        {
            processor.ChangeNode(first.GetType());
            Assert.IsTrue(processor.RemoveNode(first.GetType()));
            Assert.IsFalse(processor.RemoveNode(first.GetType()));
            processor.Refresh();
            Assert.IsNull(processor.CurrentNode);
            CollectionAssert.AreEqual(new[] { "init", "enter", "exit", "destroy" }, first.Calls);
            CollectionAssert.AreEqual(new[] { first.GetType() }, removed);
        }

        [Test]
        public void ClearIsIdempotentAndNeverPollsReleasedNodes()
        {
            processor.ChangeNode(second.GetType());
            processor.ClearAllNode();
            processor.ClearAllNode();
            processor.Refresh();
            Assert.IsNull(processor.CurrentNode);
            Assert.AreEqual(0, processor.NodeCount);
            CollectionAssert.AreEqual(new[] { "init", "destroy" }, first.Calls);
            CollectionAssert.AreEqual(new[] { "init", "enter", "exit", "destroy" }, second.Calls);
        }
    }
}
