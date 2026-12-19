#if UNITY_6000_3_OR_NEWER
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_6000_7_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif

namespace F8Framework.Tests
{
    public class Unity6000CompatibilityTests
    {
        [Test]
        public void EntityIdRawValueRoundTripsAndResolvesTheOriginalObject()
        {
            var gameObject = new GameObject("EntityId round-trip test");
            try
            {
                EntityId original = gameObject.GetEntityId();
                ulong raw = EntityId.ToULong(original);

                Assert.AreNotEqual(0UL, raw);
                Assert.AreEqual(original, EntityId.FromULong(raw));
                Assert.AreSame(gameObject, EditorUtility.EntityIdToObject(EntityId.FromULong(raw)));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void SceneHandleRawRoundTripPreservesDictionaryIdentity()
        {
            SceneHandle original = SceneManager.GetActiveScene().handle;
            ulong raw = original.GetRawData();
            SceneHandle restored = SceneHandle.FromRawData(raw);
            var lookup = new Dictionary<SceneHandle, string> { [original] = "active scene" };

            Assert.AreEqual(original, restored);
            Assert.AreEqual("active scene", lookup[restored]);
        }

#if UNITY_6000_7_OR_NEWER
        [Test]
        public void SingletonBasesOptIntoStaticCleanupForPlayModeWithoutDomainReload()
        {
            Assert.IsTrue(System.Attribute.IsDefined(typeof(F8Framework.Core.SingletonMono<>), typeof(AutoStaticsCleanupAttribute)));
            Assert.IsTrue(System.Attribute.IsDefined(typeof(F8Framework.Core.Singleton<>), typeof(AutoStaticsCleanupAttribute)));
        }
#endif
    }
}
#endif
