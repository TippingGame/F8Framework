using System;
using System.Collections.Generic;
using System.IO;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;

namespace F8Framework.Tests
{
    public class FileUtilityTests
    {
        private string root, file;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Application.temporaryCachePath, "F8IO-" + Guid.NewGuid().ToString("N"));
            file = Path.Combine(root, "sub", "sample.BIN");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void WritingShorterDataReplacesTheEntireOldFile()
        {
            Util.IO.WriteFile(new byte[] { 1, 2, 3, 4 }, file);
            Util.IO.WriteFile(new byte[] { 7, 8 }, file);
            CollectionAssert.AreEqual(new byte[] { 7, 8 }, Util.IO.ReadFile(file));
            Assert.AreEqual(2, FileTools.GetFileSize(file));
        }

        [Test]
        public void OffsetWriteTargetsFilePositionAndSupportsAppendingAtEnd()
        {
            Util.IO.WriteFile(new byte[] { 1, 2, 3 }, file);
            Util.IO.WriteFile(new byte[] { 5 }, file, 1);
            Util.IO.WriteFile(new byte[] { 7, 8 }, file, 3);
            CollectionAssert.AreEqual(new byte[] { 1, 5, 3, 7, 8 }, Util.IO.ReadBinaryFile(file));
        }

        [Test]
        public void RecursiveTraversalAndExtensionFilteringAgreeOnTemporaryTree()
        {
            Util.IO.WriteFile(new byte[] { 0, 1, 2 }, file);
            string other = Path.Combine(root, "other.txt");
            File.WriteAllBytes(other, new byte[] { 3, 4 });
            var paths = new List<string>();
            Util.IO.TraverseFolderFilePath(root, paths.Add);
            CollectionAssert.AreEquivalent(new[] { file, other }, paths);
            Assert.AreEqual(2, Util.IO.FolderFileCount(root));
            Assert.AreEqual(5, Util.IO.GetDirectorySize(root));
            CollectionAssert.AreEqual(new[] { file }, FileTools.GetSpecifyFilesInFolder(root, new[] { ".bin" }));
            CollectionAssert.AreEqual(new[] { other }, FileTools.GetSpecifyFilesInFolder(root, new[] { ".bin" }, true));
        }

        [Test]
        public void CommonPathHandlesShorterInputsInEitherOrder()
        {
            const string folder = "Assets/Art/";
            Assert.AreEqual(folder, Util.IO.CommonPath(new[] { folder, folder + "Icon.png" }));
            Assert.AreEqual(folder, Util.IO.CommonPath(new[] { folder + "Icon.png", folder }));
            Assert.AreEqual("", Util.IO.CommonPath(Array.Empty<string>()));
        }
    }
}
