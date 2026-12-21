using NUnit.Framework;
using Unascended.Destruction;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks that TowerSpawner turns the real tower data file into scene objects (Step 1, slice 4):
    /// one object per slab, the right meshes and sizes, a floor, and no colliders or physics yet.
    /// Runs in Edit mode with no rendering. Whether it looks right is checked by eye in the Editor.
    /// </summary>
    public class TowerSpawnerTests
    {
        private const string TowerPath = "Assets/_Project/Data/Towers/BaselineTower.asset";
        private const float Tolerance = 1e-4f;

        private GameObject host;
        private TowerSpawner spawner;
        private TowerData tower;

        [SetUp]
        public void SetUp()
        {
            tower = AssetDatabase.LoadAssetAtPath<TowerData>(TowerPath);
            Assert.That(tower, Is.Not.Null, "Could not load " + TowerPath);

            host = new GameObject("TowerSpawnerTestHost");
            spawner = host.AddComponent<TowerSpawner>();
            SetTower(tower);
        }

        [TearDown]
        public void TearDown()
        {
            spawner.Clear();
            Object.DestroyImmediate(host);
        }

        // Sets the private serialized field the same way the Inspector does.
        private void SetTower(TowerData data)
        {
            var so = new SerializedObject(spawner);
            so.FindProperty("tower").objectReferenceValue = data;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // Materials are left empty in these tests, so the spawner warns. Warnings do not fail tests.

        [Test]
        public void MakesOneObjectPerSlab()
        {
            spawner.Spawn();

            Assert.That(tower.TotalSlabCount, Is.EqualTo(180));
            Assert.That(spawner.SlabCount, Is.EqualTo(180));
            Assert.That(spawner.TowerRoot, Is.Not.Null);
            Assert.That(spawner.TowerRoot.childCount, Is.EqualTo(180));
        }

        [Test]
        public void EachSlabHasA24VertexMeshAndTowerHas2160Triangles()
        {
            spawner.Spawn();

            int totalTriangles = 0;
            foreach (Transform slab in spawner.TowerRoot)
            {
                var filter = slab.GetComponent<MeshFilter>();
                Assert.That(filter, Is.Not.Null, slab.name + " has no MeshFilter");
                Assert.That(slab.GetComponent<MeshRenderer>(), Is.Not.Null, slab.name + " has no MeshRenderer");
                Assert.That(filter.sharedMesh.vertexCount, Is.EqualTo(SlabMesher.VerticesPerSlab), slab.name);
                totalTriangles += filter.sharedMesh.triangles.Length / 3;
            }
            Assert.That(totalTriangles, Is.EqualTo(2160));
        }

        [Test]
        public void NoCollidersOrPhysicsYet()
        {
            spawner.Spawn();

            Assert.That(host.GetComponentsInChildren<Collider>().Length, Is.EqualTo(0));
            Assert.That(host.GetComponentsInChildren<Rigidbody>().Length, Is.EqualTo(0));
        }

        [Test]
        public void TowerStandsInTheRightPlaceAndSize()
        {
            spawner.Spawn();

            // World-space box around every slab vertex. The tower is centred on the origin,
            // spans 0-20 m tall, and side 0's flat outer face is 3 m out along +X.
            Bounds b = WorldBounds(spawner.TowerRoot);
            Assert.That(b.min.y, Is.EqualTo(0f).Within(Tolerance));
            Assert.That(b.max.y, Is.EqualTo(20f).Within(Tolerance));
            Assert.That(b.max.x, Is.EqualTo(3f).Within(Tolerance));
            Assert.That(b.min.x, Is.EqualTo(-3f).Within(Tolerance));
        }

        [Test]
        public void SlabObjectSitsAtItsMeshCentre()
        {
            spawner.Spawn();

            // Meshes are stored relative to the object's position, so the average vertex is near 0.
            foreach (Transform slab in spawner.TowerRoot)
            {
                Vector3[] verts = slab.GetComponent<MeshFilter>().sharedMesh.vertices;
                Vector3 sum = Vector3.zero;
                for (int i = 0; i < verts.Length; i++) sum += verts[i];
                Vector3 mean = sum / verts.Length;
                Assert.That(mean.magnitude, Is.LessThan(0.01f), slab.name + " mesh is not centred on its object");
            }
        }

        [Test]
        public void FloorIs40By40By1WithTopAtGround()
        {
            spawner.Spawn();

            Assert.That(spawner.Floor, Is.Not.Null);
            Mesh mesh = spawner.Floor.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh.triangles.Length / 3, Is.EqualTo(12));

            Bounds b = WorldBounds(spawner.Floor);
            Assert.That(b.min.x, Is.EqualTo(-20f).Within(Tolerance));
            Assert.That(b.max.x, Is.EqualTo(20f).Within(Tolerance));
            Assert.That(b.min.z, Is.EqualTo(-20f).Within(Tolerance));
            Assert.That(b.max.z, Is.EqualTo(20f).Within(Tolerance));
            Assert.That(b.min.y, Is.EqualTo(-1f).Within(Tolerance));
            Assert.That(b.max.y, Is.EqualTo(0f).Within(Tolerance));
        }

        [Test]
        public void SpawningTwiceDoesNotDuplicate()
        {
            spawner.Spawn();
            spawner.Spawn();

            Assert.That(host.transform.childCount, Is.EqualTo(2), "Expected only Tower and Floor");
            Assert.That(spawner.TowerRoot.childCount, Is.EqualTo(180));
        }

        [Test]
        public void MissingTowerDataSpawnsNothingAndSaysWhy()
        {
            SetTower(null);
            LogAssert.Expect(LogType.Error, "TowerSpawner: no tower data set. Drag BaselineTower into the Tower field.");

            spawner.Spawn();

            Assert.That(spawner.SlabCount, Is.EqualTo(0));
            Assert.That(host.transform.childCount, Is.EqualTo(0));
        }

        // Box around every mesh vertex under root, in world space.
        private static Bounds WorldBounds(Transform root)
        {
            bool first = true;
            var bounds = new Bounds();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>())
            {
                Vector3[] verts = filter.sharedMesh.vertices;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 p = filter.transform.TransformPoint(verts[i]);
                    if (first) { bounds = new Bounds(p, Vector3.zero); first = false; }
                    else bounds.Encapsulate(p);
                }
            }
            Assert.That(first, Is.False, "No meshes found under " + root.name);
            return bounds;
        }
    }
}
