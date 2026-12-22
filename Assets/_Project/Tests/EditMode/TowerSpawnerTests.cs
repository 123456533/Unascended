using NUnit.Framework;
using Unascended.Destruction;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks that TowerSpawner turns the real tower data file into scene objects (Step 1, slice 4):
    /// one object per slab, the right meshes and sizes, and a floor. Slice 4a (Step 2): a collider
    /// that fits each slab and the floor, each labelled with its slab number, and still no physics bodies.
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
        public void NoPhysicsBodiesYet()
        {
            spawner.Spawn();

            // Colliders only (slice 4a). Nothing moves until the attachment graph (Step 4).
            Assert.That(host.GetComponentsInChildren<Rigidbody>().Length, Is.EqualTo(0));
            Assert.That(host.GetComponentsInChildren<Collider>().Length, Is.EqualTo(181), "180 slabs and the floor");
        }

        [Test]
        public void EverySlabHasAConvexColliderOfItsOwnShapeLabelledWithItsNumber()
        {
            spawner.Spawn();

            int index = 0;
            foreach (Transform slab in spawner.TowerRoot)
            {
                var collider = slab.GetComponent<MeshCollider>();
                Assert.That(collider, Is.Not.Null, slab.name + " has no MeshCollider");
                Assert.That(collider.convex, Is.True, slab.name + " collider is not convex");
                Assert.That(collider.isTrigger, Is.False, slab.name);
                Assert.That(collider.sharedMesh, Is.SameAs(slab.GetComponent<MeshFilter>().sharedMesh),
                    slab.name + " collider is not built from its own mesh");

                var target = slab.GetComponent<ImpactTarget>();
                Assert.That(target, Is.Not.Null, slab.name + " has no ImpactTarget");
                Assert.That(target.SlabId, Is.EqualTo(index), slab.name + " has the wrong slab number");
                Assert.That(target.IsFloor, Is.False, slab.name);
                Assert.That(slab.name, Is.EqualTo($"Slab {index:000}"));
                index++;
            }
            Assert.That(index, Is.EqualTo(180));
        }

        [Test]
        public void EverySlabColliderFitsItsSlabExactly()
        {
            spawner.Spawn();

            // A collider fits when every corner of the slab is on its surface (the closest collider
            // point to a corner is the corner), and a point 5 cm straight out from any face, at any
            // of the face's corners, is exactly 5 cm away from it (so the collider is no bigger).
            const float Out = 0.05f;
            foreach (Transform slab in spawner.TowerRoot)
            {
                var collider = slab.GetComponent<MeshCollider>();
                Mesh mesh = slab.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] verts = mesh.vertices;
                Vector3[] normals = mesh.normals;
                for (int v = 0; v < verts.Length; v++)
                {
                    Vector3 corner = slab.TransformPoint(verts[v]);
                    Vector3 closest = collider.ClosestPoint(corner);
                    Assert.That(Vector3.Distance(corner, closest), Is.LessThan(1e-3f),
                        $"{slab.name}: corner {corner} is outside its collider");

                    Vector3 outside = corner + slab.TransformDirection(normals[v]) * Out;
                    float gap = Vector3.Distance(outside, collider.ClosestPoint(outside));
                    Assert.That(gap, Is.EqualTo(Out).Within(1e-3f),
                        $"{slab.name}: a point {Out} m outside face corner {corner} is {gap} m from the collider");
                }

                Bounds rendered = slab.GetComponent<MeshRenderer>().bounds;
                Assert.That(Vector3.Distance(collider.bounds.min, rendered.min), Is.LessThan(1e-3f), slab.name + " bounds min");
                Assert.That(Vector3.Distance(collider.bounds.max, rendered.max), Is.LessThan(1e-3f), slab.name + " bounds max");
            }
        }

        [Test]
        public void FloorHasABoxColliderOfItsSizeLabelledAsFloor()
        {
            spawner.Spawn();

            var box = spawner.Floor.GetComponent<BoxCollider>();
            Assert.That(box, Is.Not.Null, "Floor has no BoxCollider");
            Assert.That(box.isTrigger, Is.False);
            Bounds b = box.bounds;
            Assert.That(b.min.x, Is.EqualTo(-20f).Within(Tolerance));
            Assert.That(b.max.x, Is.EqualTo(20f).Within(Tolerance));
            Assert.That(b.min.z, Is.EqualTo(-20f).Within(Tolerance));
            Assert.That(b.max.z, Is.EqualTo(20f).Within(Tolerance));
            Assert.That(b.min.y, Is.EqualTo(-1f).Within(Tolerance));
            Assert.That(b.max.y, Is.EqualTo(0f).Within(Tolerance), "Top of the floor box is the ground");

            var target = spawner.Floor.GetComponent<ImpactTarget>();
            Assert.That(target, Is.Not.Null, "Floor has no ImpactTarget");
            Assert.That(target.IsFloor, Is.True);
            Assert.That(target.SlabId, Is.EqualTo(ImpactTarget.FloorId));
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
