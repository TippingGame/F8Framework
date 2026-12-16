using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;

namespace F8Framework.Tests
{
    public class TweenTests
    {
        private Tween manager;

        [SetUp]
        public void Create()
        {
            manager = new Tween();
            manager.OnInit(null);
        }

        [TearDown]
        public void Destroy() => manager.OnTermination();

        [TestCase(-0.25f, 10f)]
        [TestCase(0.25f, 15f)]
        [TestCase(1.5f, 30f)]
        public void SeekingClampsProgressAndInterpolates(float progress, float expected)
        {
            float value = 0;
            var tween = manager.ValueTween(10, 30, 4).SetEase(Ease.Linear).SetOnUpdateFloat(v => value = v);
            manager.SetProgress(tween.ID, progress);
            Assert.AreEqual(expected, value, 0.001f);
            Assert.AreEqual(Mathf.Clamp01(progress) * 4, tween.CurrentTime);
        }

        [Test]
        public void CustomIdTargetsOnlyRelatedTweens()
        {
            var a = manager.ValueTween(0, 10, 2).SetCustomId("group");
            var b = manager.ValueTween(5, 7, 4).SetCustomId("group");
            var c = manager.ValueTween(0, 1, 2).SetCustomId("other");
            manager.SetProgress("group", 0.5f);
            Assert.AreEqual(1f, a.CurrentTime);
            Assert.AreEqual(2f, b.CurrentTime);
            Assert.AreEqual(0f, c.CurrentTime);
        }

        [Test]
        public void CompletionIsIdempotentUntilReplayAndReportsFinalProgress()
        {
            var events = new List<string>();
            var tween = manager.ValueTween(1, 8, 3).SetAutoKill(false)
                .SetOnUpdateFloat(value => events.Add(value.ToString()))
                .SetOnComplete(() => events.Add("done"));
            tween.Complete();
            tween.Complete();
            Assert.IsTrue(tween.IsComplete);
            Assert.AreEqual(1f, tween.Progress);
            CollectionAssert.AreEqual(new[] { "8", "done" }, events);
            tween.ReplayReset();
            Assert.IsFalse(tween.IsComplete);
            Assert.AreEqual(0f, tween.Progress);
            tween.Complete();
            CollectionAssert.AreEqual(new[] { "8", "done", "8", "done" }, events);
        }

        [Test]
        public void TransformTweenAppliesRelativeProgressWithoutAFrameWait()
        {
            var go = new GameObject("scale");
            try
            {
                var tween = manager.ScaleTween(go.transform, Vector3.one * 3, 2).SetEase(Ease.Linear);
                tween.SetProgress(0.5f);
                Assert.AreEqual(Vector3.one * 2, go.transform.localScale);
                tween.Complete();
                Assert.AreEqual(Vector3.one * 3, go.transform.localScale);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void KillingSequenceDetachesUpdateAndClearsCallbacksBeforeReuse()
        {
            var sequence = manager.GetSequence();
            sequence.Append(manager.ValueTween(0, 1, 1));
            sequence.SetOnComplete(() => Assert.Fail("cancelled"));
            Assert.IsTrue(sequence.HasTweens);
            manager.KillSequence(sequence);
            Assert.IsNull(manager.OnUpdateAction);
            var next = manager.GetSequence();
            Assert.IsFalse(next.HasTweens);
            manager.KillAllSequences();
            Assert.IsNull(manager.OnUpdateAction);
        }
    }
}
