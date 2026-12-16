using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;

namespace F8Framework.Tests
{
    public class ActivityModuleTests
    {
        // 测试时显式创建闭合类型，避免业务自动发现测试模块。
        public class Activity<T> : ActivityModule
        {
            public bool HasLevel, HasTicket, IsSeason;
            public int InitCount, Disposals;
            public readonly List<string> Changes = new List<string>();

            protected override void Init()
            {
                InitCount++;
                AddUnlockCondition(() => HasLevel);
                AddVisibleCondition(() => IsSeason);
                AddOpenCondition(() => IsSeason);
                AddOpenCondition(() => HasTicket);
            }

            protected override void OnDispose() => Disposals++;
            protected override void OnUnlockStateChanged(bool from, bool to) => Changes.Add("unlock");
            protected override void OnVisibleStateChanged(bool from, bool to) => Changes.Add("visible");
            protected override void OnOpenStateChanged(bool from, bool to) => Changes.Add("open");
            protected override void OnStateChanged(ActivityModuleState from, ActivityModuleState to) => Changes.Add("state");
        }

        [TearDown]
        public void TearDown() => ActivityModule.ReleaseActivityModule<Activity<int>>();

        [Test]
        public void OpenGenericModuleCannotBeCreatedByDiscoveryOrExplicitLookup()
        {
            CollectionAssert.DoesNotContain(ActivityModule.GetActivityModuleTypes(), typeof(Activity<>));
            Assert.IsNull(ActivityModule.GetActivityModule(typeof(Activity<>)));
            Assert.IsNull(ActivityModule.GetActivityModule(typeof(string)));
        }

        [Test]
        public void ConditionsCombineAndOnlyChangedFlagsNotifyInOrder()
        {
            var module = ActivityModule.GetActivityModule<Activity<int>>();
            var states = new List<ActivityModuleState>();
            module.StateChanged += (source, from, to) =>
            {
                Assert.AreSame(module, source);
                Assert.AreEqual(source.State, to);
                states.Add(to);
            };
            module.HasTicket = true;
            module.IsSeason = true;
            module.RefreshState();
            Assert.IsEmpty(module.Changes);
            module.HasLevel = true;
            module.RefreshState();
            module.RefreshState();
            module.HasTicket = false;
            module.RefreshState();
            CollectionAssert.AreEqual(new[] { "unlock", "visible", "open", "state", "open", "state" }, module.Changes);
            CollectionAssert.AreEqual(new[] { new ActivityModuleState(true, true, true),
                new ActivityModuleState(true, true, false) }, states);
        }

        [Test]
        public void ReleaseDisposesOnceAndNextLookupInitializesANewModule()
        {
            var first = ActivityModule.GetActivityModule<Activity<int>>();
            Assert.AreSame(first, ActivityModule.GetActivityModule(typeof(Activity<int>)));
            Assert.IsTrue(first.IsInitialized);
            Assert.AreEqual(1, first.InitCount);
            Assert.IsTrue(ActivityModule.ReleaseActivityModule<Activity<int>>());
            Assert.IsFalse(ActivityModule.ReleaseActivityModule<Activity<int>>());
            Assert.AreEqual(1, first.Disposals);
            Assert.AreNotSame(first, ActivityModule.GetActivityModule<Activity<int>>());
        }
    }
}
