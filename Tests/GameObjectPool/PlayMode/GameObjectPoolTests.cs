using System.Collections;
using System.Collections.Generic;
using F8Framework.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace F8Framework.Tests
{
    public class GameObjectPoolTests
    {
        private GameObjectPool manager;
        private GameObject prefab;
        private Transform parent;

        [SetUp]
        public void SetUp()
        {
            manager = ModuleCenter.CreateModule<GameObjectPool>();
            prefab = new GameObject("F8PoolTestPrefab", typeof(BoxCollider));
            parent = new GameObject("F8PoolTestParent").transform;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ModuleCenter.DestroyModule<GameObjectPool>();
            Object.Destroy(prefab);
            Object.Destroy(parent.gameObject);
            yield return null;
        }

        [Test]
        public void DespawnAndRespawnUseTheSameCloneAndUpdateCounters()
        {
            var clone = manager.Spawn(prefab);
            Assert.AreNotSame(prefab, clone);
            Assert.IsTrue(manager.TryGetPoolByPrefab(prefab, out var pool));
            Assert.AreSame(pool, manager.GetPoolByClone(clone));
            Assert.AreEqual(PoolableStatus.Spawned, manager.GetCloneStatus(clone));
            manager.Despawn(clone);
            manager.Despawn(clone);
            Assert.IsFalse(clone.activeSelf);
            Assert.AreEqual(1, pool.DespawnedClonesCount);
            Assert.AreEqual(0, pool.SpawnedClonesCount);
            Assert.AreSame(clone, manager.Spawn(prefab));
            Assert.IsTrue(clone.activeSelf);
            Assert.AreEqual(1, pool.SpawnedClonesCount);
            Assert.AreEqual(1, pool.AllClonesCount);
            Assert.AreEqual(1, pool.InstantiatesCount);
        }

        [Test]
        public void ComponentSpawnResolvesCloneAtRequestedPoseAndParent()
        {
            var rotation = Quaternion.Euler(0, 45, 0);
            var position = new Vector3(1, 2, 3);
            var clone = manager.Spawn(prefab.GetComponent<BoxCollider>(), position, rotation, parent);
            Assert.AreSame(parent, clone.transform.parent);
            Assert.AreEqual(position, clone.transform.position);
            Assert.Less(Quaternion.Angle(rotation, clone.transform.rotation), 0.1f);
            Assert.IsTrue(manager.IsClone(clone));
            manager.Despawn(clone);
            Assert.AreEqual(PoolableStatus.Despawned, manager.GetCloneStatus(clone));
        }

        [Test]
        public void NameLookupResolvesKnownPoolAndDoesNotReuseAnActiveClone()
        {
            var a = manager.Spawn(prefab);
            var b = manager.Spawn(prefab.name);
            Assert.IsNotNull(b);
            Assert.AreNotSame(a, b);
            var pool = manager.GetPoolByPrefabName(prefab.name);
            Assert.AreEqual(2, pool.SpawnedClonesCount);
            pool.DespawnAllClones();
            Assert.AreEqual(0, pool.SpawnedClonesCount);
            Assert.AreEqual(2, pool.DespawnedClonesCount);
        }

        [Test]
        public void DestroyCloneRemovesOnlyItsOwnRegistration()
        {
            var a = manager.Spawn(prefab);
            var b = manager.Spawn(prefab);
            manager.DestroyCloneImmediate(a);
            var clones = new List<GameObject>();
            manager.ForEachClone(clones.Add);
            CollectionAssert.AreEqual(new[] { b }, clones);
            Assert.IsTrue(a == null);
            Assert.AreEqual(1, manager.GetPoolByPrefab(prefab).AllClonesCount);
        }

        [UnityTest]
        public IEnumerator DelayedDespawnReturnsCloneAfterPolling()
        {
            var clone = manager.Spawn(prefab);
            manager.Despawn(clone, 0.001f);
            Assert.IsTrue(clone.activeSelf);
            float deadline = Time.realtimeSinceStartup + 3;
            while (clone.activeSelf && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                manager.OnUpdate();
                manager.OnLateUpdate();
                manager.OnFixedUpdate();
            }
            Assert.AreEqual(PoolableStatus.Despawned, manager.GetCloneStatus(clone));
            Assert.AreSame(clone, manager.Spawn(prefab));
        }
    }
}
