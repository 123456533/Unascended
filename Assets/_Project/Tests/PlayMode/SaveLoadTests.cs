using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Unascended.Tests
{
    /// <summary>
    /// Saves the tower to a real file and loads it into a freshly started scene, like stopping Play and starting it again (Step 6
    /// slice 6a). Uses its own file, never the player's save.
    /// </summary>
    public class SaveLoadTests
    {
        private string path;
        private BaselineCaster caster;
        private TowerSpawner spawner;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            path = Path.Combine(Application.temporaryCachePath, "SaveLoadTests", "test.json");
            if (File.Exists(path)) File.Delete(path);
            yield return StartScene();
        }

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(path)) File.Delete(path);
        }

        private IEnumerator StartScene()
        {
            yield return SceneManager.LoadSceneAsync("BaselineTest");
            yield return null;
            caster = Object.FindAnyObjectByType<BaselineCaster>();
            spawner = Object.FindAnyObjectByType<TowerSpawner>();
            Assert.AreEqual(SaveFile.DefaultPath, caster.SavePath);
            caster.SavePath = path;
        }

        private (string name, Vector3 at, int vertices, Vector3 size)[] Objects() =>
            Enumerable.Range(0, spawner.Structure.Live.Count).Select(i =>
            {
                GameObject go = spawner.Structure.ObjectFor(spawner.Structure.Live[i].Id);
                Assert.IsTrue(go.GetComponent<MeshCollider>().convex);
                Assert.AreEqual(spawner.Structure.Live[i].Id, go.GetComponent<ImpactTarget>().SlabId);
                Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(mesh.subMeshCount, go.GetComponent<MeshRenderer>().sharedMaterials.Length, go.name);
                return (go.name, go.transform.position, mesh.vertexCount, go.GetComponent<MeshCollider>().bounds.size);
            }).ToArray();

        private void AssertSameObjects((string name, Vector3 at, int vertices, Vector3 size)[] before)
        {
            var now = Objects();
            Assert.AreEqual(before.Length, now.Length);
            for (int i = 0; i < now.Length; i++)
            {
                Assert.AreEqual(before[i].name, now[i].name);
                Assert.AreEqual(before[i].vertices, now[i].vertices, now[i].name);
                Assert.Less(Vector3.Distance(before[i].at, now[i].at), 1e-4f, now[i].name);
                Assert.Less(Vector3.Distance(before[i].size, now[i].size), 1e-3f, now[i].name);
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TheUntouchedTowerComesBackInAFreshScene()
        {
            var before = Objects();
            float3[] corners = spawner.Structure.Live.Shapes.Corners.AsArray().ToArray();
            caster.SaveTower();
            Assert.IsTrue(File.Exists(path));
            yield return StartScene();
            caster.LoadTower();
            yield return null;   // Unity removes the old objects at the end of the frame

            Assert.AreEqual(180, spawner.Structure.Live.Count);
            Assert.AreEqual(180, spawner.SlabCount);
            CollectionAssert.AreEqual(corners, spawner.Structure.Live.Shapes.Corners.AsArray().ToArray());
            AssertSameObjects(before);
            Assert.AreEqual(180, spawner.TowerRoot.childCount);
            Assert.AreEqual(1, Object.FindObjectsByType<DestructibleStructure>().Length);
            Assert.AreEqual(1, Object.FindObjectsByType<ImpactTarget>().Count(t => t.IsFloor));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator LoadingClearsDebrisAndTheTowerCanBeBrokenAgain()
        {
            Shoot();
            var before = Objects();
            Assert.Greater(spawner.Structure.CountDebris().Bodies, 5);
            caster.SaveTower();
            Shoot();
            caster.LoadTower();
            yield return null;

            Assert.AreEqual(0, spawner.Structure.CountDebris().Bodies);
            Assert.AreEqual(0, spawner.Structure.Fallen.Count);
            Assert.AreEqual(0, Object.FindObjectsByType<Rigidbody>().Length, "No body is left in the scene");
            AssertSameObjects(before);

            Shoot();
            Assert.Greater(spawner.Structure.CountDebris().Bodies, 5, "It breaks like any tower");
            yield return null;
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator WithoutASaveTheTowerStays()
        {
            DestructibleStructure tower = spawner.Structure;
            LogAssert.Expect(LogType.Warning, $"No save to load at {path}");
            caster.LoadTower();
            yield return null;
            Assert.AreSame(tower, spawner.Structure);
            Assert.AreEqual(180, tower.Live.Count);
        }

        private void Shoot()
        {
            DestructibleStructure tower = spawner.Structure;
            Assert.IsTrue(tower.RaycastStanding(new Vector3(10f, 9f, 0.25f), Vector3.left, 100f, out RaycastHit hit));
            Assert.IsTrue(DestructibleStructure.ApplyHit(new HitLog(1u), hit.collider.GetComponent<ImpactTarget>(), 1f, 4, hit.point,
                Vector3.left, out _, out _));
            tower.FinishBuilding();
        }
    }
}
