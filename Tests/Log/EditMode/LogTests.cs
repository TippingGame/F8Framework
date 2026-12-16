using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class LogTests
    {
        private bool enabled;
        private LogType level;

        [SetUp]
        public void SetUp()
        {
            enabled = Debug.unityLogger.logEnabled;
            level = Debug.unityLogger.filterLogType;
            LogF8.EnabledLog();
        }

        [TearDown]
        public void TearDown()
        {
            Debug.unityLogger.logEnabled = enabled;
            Debug.unityLogger.filterLogType = level;
        }

        [Test]
        public void SeverityAndFormattingArePreserved()
        {
            LogAssert.Expect(LogType.Log, "F8 normal 8");
            LogAssert.Expect(LogType.Warning, "F8 warning 9");
            LogAssert.Expect(LogType.Error, "F8 expected error 10");
            LogF8.Log("F8 normal {0}", 8);
            LogF8.LogWarning("F8 warning {0}", 9);
            LogF8.LogError("F8 expected error {0}", 10);
        }

        [Test]
        public void DisablingAndReenablingFiltersMessages()
        {
            var received = new List<string>();
            void Capture(string condition, string stack, LogType type)
            {
                if (condition.StartsWith("F8 probe")) received.Add(condition);
            }
            Application.logMessageReceived += Capture;
            try
            {
                LogF8.DisableLog();
                LogF8.Log("F8 probe hidden");
                LogF8.EnabledLog();
                LogF8.Log("F8 probe shown");
            }
            finally { Application.logMessageReceived -= Capture; }
            CollectionAssert.AreEqual(new[] { "F8 probe shown" }, received);
        }

        [Test]
        public void NoArgumentsLeaveBracesIntactAndDoNotReusePreviousText()
        {
            LogAssert.Expect(LogType.Log, "first 1");
            LogAssert.Expect(LogType.Log, "{literal}");
            LogF8.Log("first {0}", 1);
            LogF8.Log("{literal}", new object[0]);
        }
    }
}
