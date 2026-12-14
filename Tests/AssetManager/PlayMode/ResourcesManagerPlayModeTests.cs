using System.Collections;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using System.Threading.Tasks;

namespace F8Framework.AssetManager.PlayModeTests
{
    public class ResourcesManagerPlayModeTests
    {
        private const string ResourcePath = "GameVersion";
        private ResourcesManager resourcesManager;

        [SetUp]
        public void SetUp()
        {
            resourcesManager = new ResourcesManager();
            resourcesManager.OnInit(null);
        }

        [TearDown]
        public void TearDown()
        {
            resourcesManager?.OnTermination();
            resourcesManager = null;
        }

        [Test]
        public void UnloadingByObjectReleasesOnlyTheMatchingResource()
        {
            var target = resourcesManager.Load<TextAsset>(ResourcePath);
            var cached = resourcesManager.Load<TextAsset>("ResourceMap");
            Assert.IsTrue(target != null && cached != null);
            resourcesManager.Unload("ResourceMap");

            resourcesManager.Unload(target, true);

            Assert.IsNull(resourcesManager.GetResourceLoader(ResourcePath));
            Assert.AreSame(cached, resourcesManager.GetResourceLoader("ResourceMap")?.ResouceObject);
            Assert.IsTrue(cached != null, "Unloading one asset must not purge unrelated cached objects.");
        }

        [UnityTest]
        public IEnumerator UnloadDuringAsyncLoadWaitsForCompletionThenClears()
        {
            int callbackCount = 0;
            TextAsset loadedAsset = null;
            ResourcesLoader loader = resourcesManager.LoadAsync<TextAsset>(ResourcePath, asset =>
            {
                callbackCount++;
                loadedAsset = asset;
            });

            Assert.IsTrue(loader.IsLoadInProgress);
            resourcesManager.Unload(ResourcePath, true);

            Assert.AreSame(loader, resourcesManager.GetResourceLoader(ResourcePath),
                "The loader must remain registered while its request is in flight.");
            Assert.AreEqual(0, callbackCount);

            yield return WaitForLoad(loader);

            Assert.AreEqual(1, callbackCount);
            Assert.IsNotNull(loadedAsset, "The load callback must finish before its pending unload.");
            Assert.IsNull(resourcesManager.GetResourceLoader(ResourcePath),
                "A zero-reference resource should be removed after the load and clear complete.");
            Assert.IsNull(loader.ResouceObject);
        }

        [UnityTest]
        public IEnumerator NewRetainCancelsPendingClearAndKeepsSharedLoad()
        {
            int callbackCount = 0;
            ResourcesLoader firstLoader = resourcesManager.LoadAsync<TextAsset>(ResourcePath, asset => callbackCount++);
            resourcesManager.Unload(ResourcePath, true);
            ResourcesLoader secondLoader = resourcesManager.LoadAsync<TextAsset>(ResourcePath, asset => callbackCount++);

            Assert.AreSame(firstLoader, secondLoader);
            yield return WaitForLoad(firstLoader);

            Assert.AreEqual(2, callbackCount);
            Assert.AreEqual(1, firstLoader.RefCount);
            Assert.AreSame(firstLoader, resourcesManager.GetResourceLoader(ResourcePath));
            Assert.IsNotNull(firstLoader.ResouceObject);

            resourcesManager.Unload(ResourcePath, true);
            Assert.IsNull(resourcesManager.GetResourceLoader(ResourcePath));
            Assert.IsNull(firstLoader.ResouceObject);
        }

        [UnityTest]
        public IEnumerator ConcurrentRequestsShareOneOperationAndReferenceCount()
        {
            int callbackCount = 0;
            ResourcesLoader firstLoader = resourcesManager.LoadAsync<TextAsset>(ResourcePath, asset => callbackCount++);
            ResourcesLoader secondLoader = resourcesManager.LoadAsync<TextAsset>(ResourcePath, asset => callbackCount++);

            Assert.AreSame(firstLoader, secondLoader);
            Assert.AreEqual(2, firstLoader.RefCount);
            yield return WaitForLoad(firstLoader);

            Assert.AreEqual(2, callbackCount);
            Assert.IsNotNull(firstLoader.ResouceObject);

            resourcesManager.Unload(ResourcePath, true);
            Assert.AreSame(firstLoader, resourcesManager.GetResourceLoader(ResourcePath),
                "One outstanding reference must keep the shared resource alive.");
            resourcesManager.Unload(ResourcePath, true);
            Assert.IsNull(resourcesManager.GetResourceLoader(ResourcePath));
        }

        [UnityTest]
        public IEnumerator UnloadUnusedWaitsForZeroReferenceLoad()
        {
            ResourcesLoader loader = resourcesManager.LoadAsync<TextAsset>(ResourcePath);
            resourcesManager.Unload(ResourcePath);
            bool unloadCallbackCalled = false;

            resourcesManager.UnloadUnusedAsync(true, () => unloadCallbackCalled = true);

            Assert.IsFalse(unloadCallbackCalled);
            Assert.AreSame(loader, resourcesManager.GetResourceLoader(ResourcePath));
            yield return WaitForLoad(loader);

            Assert.IsTrue(unloadCallbackCalled);
            Assert.IsNull(resourcesManager.GetResourceLoader(ResourcePath));
            Assert.IsNull(loader.ResouceObject);
        }

        [UnityTest]
        public IEnumerator MultipleAwaitersAndCoroutineFinishEvenAfterEarlyRelease()
        {
            var loader = resourcesManager.LoadAsync<TextAsset>(ResourcePath);
            Task<bool> first = ReadWhenReady(loader);
            Task<bool> second = ReadWhenReady(loader);
            resourcesManager.Unload(loader, true);
            yield return WaitForLoad(loader);

            Assert.IsTrue(first.IsCompleted && second.IsCompleted, "An await continuation was lost.");
            Assert.IsTrue(first.Result && second.Result, "The asset must still be accessible while resuming.");
            Assert.IsFalse(((IEnumerator)loader).MoveNext(), "A released loader must not stall a coroutine.");
            Assert.IsTrue(loader.GetAwaiter().IsCompleted);
            Assert.IsNull(loader.ResouceObject);
        }

        private static async Task<bool> ReadWhenReady(BaseLoader loader)
        {
            var completed = await loader;
            return completed.GetAssetObject<TextAsset>() != null;
        }

        [UnityTest]
        public IEnumerator MissingResourceAndRepeatedUnloadCompleteOnce()
        {
            const string missing = "F8Tests/DoesNotExist";
            int callbacks = 0;
            var loader = resourcesManager.LoadAsync<TextAsset>(missing, asset =>
            {
                if (asset == null) callbacks++;
            });
            resourcesManager.Unload(missing, true);
            resourcesManager.Unload(missing, true);
            yield return WaitForLoad(loader);
            Assert.AreEqual(1, callbacks);
            Assert.AreEqual(0, loader.RefCount);
            Assert.IsNull(resourcesManager.GetResourceLoader(missing));
            Assert.IsFalse(((IEnumerator)loader).MoveNext());
        }

        [UnityTest]
        public IEnumerator SyncReadDuringAsyncLoadDoesNotDropPendingCallback()
        {
            int callbacks = 0;
            var loader = resourcesManager.LoadAsync(ResourcePath, typeof(TextAsset), asset =>
            {
                if (asset != null) callbacks++;
            });
            Assert.IsNotNull(resourcesManager.Load<TextAsset>(ResourcePath));
            resourcesManager.Unload(ResourcePath, true);
            resourcesManager.Unload(ResourcePath, true);
            yield return WaitForLoad(loader);
            yield return null;
            Assert.AreEqual(1, callbacks);
            Assert.IsNull(resourcesManager.GetResourceLoader(ResourcePath));
            Assert.IsNull(loader.ResouceObject);
        }

        [UnityTest]
        public IEnumerator ReentrantReleaseKeepsAssetUntilLastCallback()
        {
            int callbacks = 0;
            var loader = resourcesManager.LoadAsync(ResourcePath, asset =>
            {
                callbacks++;
                resourcesManager.Unload(ResourcePath, true);
                resourcesManager.Unload(ResourcePath, true);
            });
            resourcesManager.LoadAsync<TextAsset>(ResourcePath, asset =>
            {
                if (asset != null && loader.ResouceObject == asset) callbacks++;
            });
            yield return WaitForLoad(loader);
            Assert.AreEqual(2, callbacks);
            Assert.IsNull(resourcesManager.GetResourceLoader(ResourcePath));
        }

        [UnityTest]
        public IEnumerator UnusedBatchKeepsActiveAndReacquiredResources()
        {
            var active = resourcesManager.LoadAsync<TextAsset>("ResourceMap");
            var cached = resourcesManager.LoadAsync<TextAsset>(ResourcePath);
            resourcesManager.Unload(ResourcePath);
            int callbacks = 0;
            resourcesManager.UnloadUnusedAsync(false, () => callbacks++);
            Assert.AreEqual(1, callbacks);
            resourcesManager.UnloadUnusedAsync(true, () => callbacks++);
            resourcesManager.Retain(ResourcePath);
            yield return WaitForLoad(cached);
            yield return WaitForLoad(active);
            Assert.AreEqual(2, callbacks);
            Assert.AreSame(cached, resourcesManager.GetResourceLoader(ResourcePath));
            Assert.AreSame(active, resourcesManager.GetResourceLoader("ResourceMap"));
            resourcesManager.Unload(ResourcePath);
            resourcesManager.UnloadUnused();
            Assert.IsNull(resourcesManager.GetResourceLoader(ResourcePath));
            Assert.IsTrue(active.ResouceObject != null);
        }

        [UnityTest]
        public IEnumerator ThrowingCallbackDoesNotBlockOtherListenersOrCleanup()
        {
            int successes = 0;
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("InvalidOperationException: F8 test listener"));
            var loader = resourcesManager.LoadAsync<TextAsset>(ResourcePath, _ =>
                throw new System.InvalidOperationException("F8 test listener"));
            resourcesManager.LoadAsync<TextAsset>(ResourcePath, asset =>
            {
                if (asset != null) successes++;
            });
            resourcesManager.Unload(ResourcePath, true);
            resourcesManager.Unload(ResourcePath, true);
            yield return WaitForLoad(loader);
            Assert.AreEqual(1, successes);
            Assert.IsNull(resourcesManager.GetResourceLoader(ResourcePath));
        }

        [UnityTest]
        public IEnumerator TerminationWhileLoadingCompletesAndClears()
        {
            int callbacks = 0;
            var loader = resourcesManager.LoadAsync<TextAsset>(ResourcePath, asset =>
            {
                if (asset != null) callbacks++;
            });
            resourcesManager.OnTermination();
            resourcesManager = null;
            yield return WaitForLoad(loader);
            Assert.AreEqual(1, callbacks);
            Assert.IsNull(loader.ResouceObject);
            Assert.AreEqual(0, loader.RefCount);
        }

        private static IEnumerator WaitForLoad(ResourcesLoader loader)
        {
            int frameCount = 0;
            while (loader.IsLoadInProgress && frameCount++ < 300)
            {
                yield return null;
            }

            Assert.IsFalse(loader.IsLoadInProgress, "The Resources request did not finish within 300 frames.");
        }
    }
}
