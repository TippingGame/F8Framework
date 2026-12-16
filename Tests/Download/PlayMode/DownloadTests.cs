using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class DownloadTests
    {
        private class Sizes : IDownloadRequester, IDownloadUrlHelper
        {
            public string[] ParseUrlToRelativeUris(string url) => new[] { url + "/a", url + "/b" };
            public string[] ParseUrlToAbsoluteUris(string url) => throw new NotSupportedException();
            public void GetUriFileSizeAsync(string uri, Action<long> done) => done(uri.Length);
            public void GetUriFilesSizeAsync(string[] uris, Action<long> done) => done(uris[0].Length + uris[1].Length);
        }

        private DownloadManager manager;
        private Downloader downloader;
        private GameObject host;
        private string source, output;

        [SetUp]
        public void SetUp()
        {
            manager = new DownloadManager();
            manager.OnInit(null);
            downloader = manager.CreateDownloader("test", new Downloader());
            string prefix = Path.Combine(Application.temporaryCachePath, "F8Download-" + Guid.NewGuid().ToString("N"));
            source = prefix + ".txt";
            output = prefix + ".copy";
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            manager?.OnTermination();
            if (host != null) UnityEngine.Object.Destroy(host);
            yield return null;
            File.Delete(source);
            File.Delete(output);
        }

        [Test]
        public void UriAndBatchQueriesDelegateToInjectedHelpers()
        {
            var helper = new Sizes();
            manager.SetRequesterHelper(helper);
            manager.SetUrlHelper(helper);
            var results = new List<long>();
            manager.GetUriFileSizeAsync("single", results.Add);
            manager.GetUrlFilesSizeAsync("batch", results.Add);
            CollectionAssert.AreEqual(new long[] { 6, 14 }, results);
            Assert.Throws<ArgumentNullException>(() => manager.GetUriFileSizeAsync("single", null));
        }

        [Test]
        public void RemovingQueuedTasksAndCancellingKeepListAndIndexInSync()
        {
            long first = downloader.AddDownload("file:///one", output);
            long second = downloader.AddDownload("file:///two", output, 4, true);
            Assert.AreNotEqual(first, second);
            Assert.AreEqual(2, downloader.DownloadingCount);
            Assert.IsTrue(downloader.RemoveDownload(first));
            Assert.IsFalse(downloader.RemoveDownload(first));
            Assert.AreEqual(1, downloader.DownloadingCount);
            downloader.CancelDownload();
            Assert.IsFalse(downloader.RemoveDownload(second));
            Assert.AreEqual(0, downloader.DownloadingCount);
            downloader.LaunchDownload();
            Assert.IsFalse(downloader.Downloading);
        }

        [Test]
        public void DuplicateDownloaderDoesNotReplaceOriginal()
        {
            LogAssert.Expect(LogType.Error, "已存在同名的下载器！");
            Assert.IsNull(manager.CreateDownloader("test", new Downloader()));
            downloader.AddDownload("file:///one", output);
            manager.OnTermination();
            manager = null;
            Assert.AreEqual(0, downloader.DownloadingCount);
        }

        private void CreateHost()
        {
            host = new GameObject("download coroutine host");
            ModuleCenter.Initialize(host.AddComponent<DownloadHost>());
        }

        private IEnumerator RunBatch()
        {
            downloader.LaunchDownload();
            float timeout = Time.realtimeSinceStartup + 10;
            while (downloader.Downloading && Time.realtimeSinceStartup < timeout) yield return null;
            Assert.IsFalse(downloader.Downloading, "Local file download timed out");
        }

        [UnityTest]
        public IEnumerator MissingFileIsReportedAndCompletionCanQueueAnotherBatch()
        {
            CreateHost();
            long failedId = -1;
            string error = null;
            var batches = new List<string>();
            downloader.OnDownloadFailure += args =>
            {
                failedId = args.DownloadInfo.DownloadId;
                error = args.ErrorMessage;
            };
            downloader.OnAllDownloadTaskCompleted += args =>
            {
                batches.Add($"{args.DownloadTaskCount}/{args.FailedInfos.Length}/{args.SuccessedInfos.Length}");
                if (batches.Count == 1) downloader.AddDownload(new Uri(source).AbsoluteUri, output);
            };
            long id = downloader.AddDownload(new Uri(source).AbsoluteUri, output);
            yield return RunBatch();
            Assert.AreEqual(id, failedId);
            Assert.IsNotEmpty(error);
            CollectionAssert.AreEqual(new[] { "1/1/0" }, batches);
            Assert.AreEqual(1, downloader.DownloadingCount);
            File.WriteAllText(source, "retry");
            yield return RunBatch();
            CollectionAssert.AreEqual(new[] { "1/1/0", "1/0/1" }, batches);
            Assert.AreEqual("retry", File.ReadAllText(output));
        }

        [UnityTest]
        public IEnumerator LocalFileIsWrittenAndReportedExactlyOnce()
        {
            CreateHost();
            byte[] bytes = { 0, 7, 128, 255 };
            File.WriteAllBytes(source, bytes);
            var events = new List<string>();
            int succeeded = 0, failed = 0;
            long total = 0;
            downloader.OnDownloadStart += args => events.Add("start");
            downloader.OnDownloadSuccess += args => events.Add("success");
            downloader.OnDownloadOverallProgress += args => total = args.TotalDownloadedLength;
            downloader.OnAllDownloadTaskCompleted += args =>
            {
                succeeded = args.SuccessedInfos.Length;
                failed = args.FailedInfos.Length;
                events.Add("complete");
            };
            downloader.AddDownload(new Uri(source).AbsoluteUri, output);
            yield return RunBatch();
            CollectionAssert.AreEqual(new[] { "start", "success", "complete" }, events);
            Assert.AreEqual(1, succeeded);
            Assert.AreEqual(0, failed);
            Assert.AreEqual(bytes.Length, total);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(output));
        }
    }
}
