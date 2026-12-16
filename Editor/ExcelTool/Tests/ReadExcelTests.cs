using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace F8Framework.ExcelData.Editor.Tests
{
    public class ReadExcelTests
    {
        [Test]
        public void QuotedCommasStayInsideSingleStringCells()
        {
            var cells = (List<string>)ReadExcel.ParseValue("list<str>", "[\"a,b\",\"c\"]", "Fixture");
            CollectionAssert.AreEqual(new[] { "a,b", "c" }, cells);
        }

        [Test]
        public void NestedArraysPreserveInnerBoundaries()
        {
            var data = (int[][])ReadExcel.ParseValue("int[][]", "[[1,2],[3,-4,5]]", "Fixture");
            Assert.AreEqual(2, data.Length);
            CollectionAssert.AreEqual(new[] { 1, 2 }, data[0]);
            CollectionAssert.AreEqual(new[] { 3, -4, 5 }, data[1]);
        }

        [Test]
        public void VectorMissingTrailingComponentDefaultsToZero()
        {
            Assert.AreEqual(new Vector3(2, -4, 0), ReadExcel.ParseValue("vec3", "[2,-4]", "Fixture"));
        }

        [Test]
        public void EmptyCellAndEmptyContainerRemainDistinct()
        {
            Assert.IsNull(ReadExcel.ParseValue("int[]", "", "Fixture"));
            CollectionAssert.IsEmpty((int[])ReadExcel.ParseValue("int[]", "[]", "Fixture"));
        }

        [Test]
        public void SetDropsDuplicateValues()
        {
            var set = (HashSet<int>)ReadExcel.ParseValue("hashset<int>", "[2,3,2]", "Fixture");
            CollectionAssert.AreEquivalent(new[] { 2, 3 }, set);
        }
    }
}
