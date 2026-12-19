using System.Collections;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class SingletonTests
    {
        public class Service : Singleton<Service> { }

        [Test]
        public void PlainInstanceIsLazyAndShared()
        {
            Assert.IsNotNull(Service.Instance);
            Assert.AreSame(Service.Instance, Service.Instance);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var probe in Object.FindObjectsOfType<SingletonProbe>())
                Object.Destroy(probe.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RejectingDuplicateDoesNotQuitOrReplaceOriginal()
        {
            var first = SingletonProbe.Instance;
            Assert.AreEqual(1, first.Starts);
            var duplicate = new GameObject("duplicate").AddComponent<SingletonProbe>();
            yield return null;
            Assert.IsTrue(duplicate == null);
            Assert.AreSame(first, SingletonProbe.Instance);
            Assert.AreEqual(0, duplicate.Stops);
            Assert.AreEqual(0, first.Stops);
        }

        [UnityTest]
        public IEnumerator DestroyedInstanceQuitsOnceAndCanBeRecreated()
        {
            var first = new GameObject("existing").AddComponent<SingletonProbe>();
            Assert.AreSame(first, SingletonProbe.Instance);
            Object.Destroy(first.gameObject);
            yield return null;
            Assert.AreEqual(1, first.Stops);
            Assert.AreNotSame(first, SingletonProbe.Instance);
            Assert.AreEqual(1, SingletonProbe.Instance.Starts);
        }

        [UnityTest]
        public IEnumerator InactiveExistingComponentIsNotMistakenForAnAwakeSingleton()
        {
            var inactiveObject = new GameObject("inactive singleton");
            inactiveObject.SetActive(false);
            var inactiveProbe = inactiveObject.AddComponent<SingletonProbe>();

            var activeInstance = SingletonProbe.Instance;
            Assert.IsNotNull(activeInstance);
            Assert.AreNotSame(inactiveProbe, activeInstance);
            Assert.AreEqual(1, activeInstance.Starts);

            inactiveObject.SetActive(true);
            yield return null;

            Assert.IsTrue(inactiveProbe == null, "The inactive duplicate should destroy itself when its Awake runs.");
            Assert.AreSame(activeInstance, SingletonProbe.Instance);
            Assert.AreEqual(0, activeInstance.Stops);
        }
    }
}
