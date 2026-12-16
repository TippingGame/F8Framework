using System;
using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;

namespace F8Framework.Tests
{
    public class ExtensionsTests
    {
        [TestCase("a[b]c", "[", "]", false, "b")]
        [TestCase("a[b]c", "[", "]", true, "[b]")]
        [TestCase("before<id>42</id>after", "<id>", "</id>", false, "42")]
        [TestCase("first[]last[xyz]", "[", "]", false, "xyz")]
        [TestCase("missing]", "[", "]", false, "")]
        [TestCase("]reverse[", "[", "]", true, "")]
        [TestCase("[]", "[", "]", false, "")]
        public void BetweenHonoursMarkerLengthsAndInclusion(string input, string start, string end,
            bool include, string expected)
        {
            Assert.AreEqual(expected, input.Between(start, end, include));
        }

        [Test]
        public void BetweenRejectsIdenticalDelimiters()
        {
            Assert.Throws<ArgumentException>(() => "a|b|c".Between("|", "|"));
        }

        [Test]
        public void WrappedIndicesHandleBothEndsAndEmptyFallback()
        {
            var values = new List<int> { 2, 4, 6 };
            Assert.AreEqual(6, values.AtWrapped(-1));
            Assert.AreEqual(4, values.AtWrapped(7));
            values.SetAtWrapped(-3, 5);
            Assert.AreEqual(5, values[0]);
            values.Clear();
            Assert.AreEqual(-1, values.AtWrappedOrDefault(2, -1));
        }

        [Test]
        public void RemovingFromEndsPreservesMiddleAndReturnsDefaultWhenEmpty()
        {
            var items = new List<string> { "a", "b", "c" };
            Assert.AreEqual("c", items.RemoveLast());
            Assert.AreEqual("a", items.RemoveFirst());
            Assert.AreEqual("b", items.RemoveLast());
            Assert.IsNull(items.RemoveFirst());
            Assert.IsNull(items.RemoveLast());
        }

        [Test]
        public void MultipleSearchTermsRespectCaseSensitivity()
        {
            var terms = new[] { "unknown", "good" };
            Assert.IsTrue("Good morning".Contains(terms));
            Assert.IsFalse("Good morning".Contains(terms, false));
            Assert.IsFalse("sample".Contains(Array.Empty<string>()));
        }
    }
}
