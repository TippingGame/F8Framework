using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;

namespace F8Framework.Tests
{
    public class UtilityTests
    {
        [TestCase("测试/Unity 😀")]
        [TestCase("line1\r\nline2\0tail", TestName = "Utf8RoundTripWithNewlineAndNull")]
        public void Utf8TextRoundTripsThroughBase64AndCompression(string source)
        {
            Assert.AreEqual(source, Util.Converter.DecodeFromBase64(Util.Converter.EncodeToBase64(source)));
            Assert.AreEqual(source, Util.Compression.DecompressString(Util.Compression.CompressString(source)));
        }

        [Test]
        public void SortingSubrangePreservesBothBoundariesAndRepeatedValues()
        {
            var values = new[] { 99, -1, 5, 2, -1, 42 };
            Util.Algorithm.SortByAscend(values, i => i, 1, 4);
            CollectionAssert.AreEqual(new[] { 99, -1, -1, 2, 5, 42 }, values);
            Util.Algorithm.SortByDescend(values, i => i, 1, 4);
            CollectionAssert.AreEqual(new[] { 99, 5, 2, -1, -1, 42 }, values);
        }

        [TestCase(1900, 28)]
        [TestCase(2000, 29)]
        [TestCase(2024, 29)]
        public void FebruaryLengthHonoursLeapYearRules(int year, int days)
        {
            Assert.AreEqual(days, Util.Time.GetDaysOfMonth(year, 2));
            Assert.AreEqual(days, Util.Time.GetMonthLastDate(year, 2));
            Assert.AreEqual(days == 29, Util.Time.IsLeapYear(year));
        }

        [TestCase(512L, "512b")]
        [TestCase(1024L, "1kb")]
        [TestCase(1048576L, "1mb")]
        [TestCase(1073741824L, "1gb")]
        public void SizeTextUsesCorrectUnitsAtBoundaries(long bytes, string expected)
        {
            Assert.AreEqual(expected, Util.Text.GetSizeText(bytes));
        }

        [Test]
        public void TextFormattingUsesIndependentBuffersOnWorkerAndMainThreads()
        {
            Assert.AreEqual("a1", Util.Text.Append("a", 1));
            var worker = Task.Run(() => Util.Text.Combine("b", "2"));
            Assert.IsTrue(worker.Wait(3000));
            Assert.AreEqual("b2", worker.Result);
            Assert.AreEqual("c3", Util.Text.Combine("c", "3"));
        }

        [Test]
        public void RandomTextUsesTheRequestedNumberOfAlphanumericCharacters()
        {
            Assert.AreEqual(string.Empty, Util.Text.GenerateRandomString(0));
            StringAssert.IsMatch("^[a-zA-Z0-9]{32}$", Util.Text.GenerateRandomString(32));
        }

        [Test]
        public void BinaryCompressionPreservesEveryByteValue()
        {
            var bytes = new byte[8193];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)i;
            CollectionAssert.AreEqual(bytes, Util.Compression.DecompressBytes(Util.Compression.CompressBytes(bytes)));
        }

        [Test]
        public void HexCallsDoNotAccumulateEarlierOutput()
        {
            Assert.AreEqual("41", Util.Converter.ConvertToHexString("A"));
            Assert.AreEqual("000fff", Util.Converter.ConvertToHexString(new byte[] { 0, 15, 255 }));
            Assert.AreEqual("e4b8ad", Util.Converter.ConvertToHexString("中"));
        }

        [Test]
        public void HexConversionWorksOnWorkerThread()
        {
            var worker = Task.Run(() => Util.Converter.ConvertToHexString("B"));
            Assert.IsTrue(worker.Wait(3000));
            Assert.AreEqual("42", worker.Result);
        }

        [Test]
        public void BinarySerializerKeepsPreviousBuffersIndependentAcrossTypes()
        {
            var items = new Dictionary<string, List<int>> { ["items"] = new List<int> { -3, 0, 5 } };
            var bytes = Util.BinarySerializer.Serialize(items);
            var other = Util.BinarySerializer.Serialize("配置");
            Assert.AreEqual("配置", Util.BinarySerializer.Deserialize(other, typeof(string)));
            var decoded = Util.BinarySerializer.Deserialize<Dictionary<string, List<int>>>(bytes);
            CollectionAssert.AreEqual(items["items"], decoded["items"]);
        }

        [Test]
        public void BinaryNullIsDistinctFromEmptyStringAndTruncation()
        {
            Assert.IsNull(Util.BinarySerializer.Deserialize<string>(Util.BinarySerializer.Serialize(null)));
            Assert.AreEqual("", Util.BinarySerializer.Deserialize<string>(Util.BinarySerializer.Serialize("")));
            Assert.Throws<EndOfStreamException>(() => Util.BinarySerializer.Deserialize<int>(new byte[] { 1 }));
        }

        [Test]
        public void UnityVectorsRoundTripAsJsonValues()
        {
            var point = new Vector3(-1, 2.5f, 0);
            Assert.AreEqual(point, Util.LitJson.ToObject<Vector3>(Util.LitJson.ToJson(point)));
        }
    }
}
