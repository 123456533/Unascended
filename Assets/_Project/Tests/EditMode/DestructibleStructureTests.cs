using System.Collections.Generic;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks what a hit does to the real tower's scene objects (Step 3 slices 3b and 3c), without Play
    /// mode: the slab is swapped for pieces with matching numbers and colliders, stronger hits make more,
    /// other slabs are left alone, and floor hits, hits on pieces and hits too weak for the material
    /// break nothing.
    /// How it looks is checked by eye in Play mode.
    /// </summary>
    public class DestructibleStructureTests
    {
        private const string TowerPath = "Assets/_Project/Data/Towers/BaselineTower.asset";
        private const string FracturePath = "Assets/_Project/Data/Fracture/BaselineFracture.asset";
        private const string OutsidePath = "Assets/_Project/Art/Materials/StoneExterior.mat";
        private const string InteriorPath = "Assets/_Project/Art/Materials/StoneInterior.mat";
        private const string FloorPath = "Assets/_Project/Art/Materials/FloorPlaceholder.mat";
        private const float Scale = 0.98f;

        private GameObject host;
        private TowerSpawner spawner;
        private DestructibleStructure tower;
        private Material outside, interior;
        private HitLog log;

        [SetUp]
        public void SetUp()
        {
            outside = AssetDatabase.LoadAssetAtPath<Material>(OutsidePath);
            interior = AssetDatabase.LoadAssetAtPath<Material>(InteriorPath);
            host = new GameObject("DestructibleStructureTests tower");
            spawner = host.AddComponent<TowerSpawner>();
            var so = new SerializedObject(spawner);
            so.FindProperty("tower").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TowerData>(TowerPath);
            so.FindProperty("slabMaterial").objectReferenceValue = outside;
            so.FindProperty("interiorMaterial").objectReferenceValue = interior;
            so.FindProperty("floorMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(FloorPath);
            so.FindProperty("fracture").objectReferenceValue = AssetDatabase.LoadAssetAtPath<FractureData>(FracturePath);
            so.ApplyModifiedPropertiesWithoutUndo();
            spawner.Spawn();
            tower = spawner.Structure;
            log = new HitLog(12345u);
        }

        [TearDown]
        public void TearDown()
        {
            spawner.Clear();
            Object.DestroyImmediate(host);
        }

        /// <summary>Raycasts like an icicle does. The ray is given in the tower's own coordinates.</summary>
        private RaycastHit Shoot(Vector3 from, Vector3 direction)
        {
            Transform t = host.transform;
            Assert.IsTrue(Physics.Raycast(t.TransformPoint(from), t.TransformDirection(direction), out RaycastHit hit, 100f),
                $"Shot from {from} hit nothing");
            return hit;
        }

        private bool Apply(RaycastHit hit, int tier, out HitRecord record, out BreakResult result) =>
            DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, tier, hit.point,
                Vector3.left, out record, out result);

        // Side 0's outer face is the plane x = 3.
        private static readonly Vector3 Front = new Vector3(10f, 5f, 0.25f);

        [TestCase(1, 9)]
        [TestCase(2, 11)]
        [TestCase(3, 10)]
        [TestCase(4, 30)]
        public void HitSwapsTheSlabForPiecesByTierAndLeavesTheOthersAlone(int tier, int pieces)
        {
            var before = new Dictionary<int, (GameObject go, Mesh mesh, Vector3 at)>();
            for (int i = 0; i < 180; i++)
            {
                GameObject go = tower.ObjectFor(i);
                before.Add(i, (go, go.GetComponent<MeshFilter>().sharedMesh, go.transform.position));
            }

            Assert.IsTrue(Apply(Shoot(Front, Vector3.left), tier, out HitRecord record, out BreakResult result));

            int slab = record.SlabId;
            Assert.AreEqual(pieces, result.PieceCount);
            Assert.AreEqual(179 + pieces, result.ChunksNow);
            Assert.Greater(result.Milliseconds, 0.0);
            Assert.IsNull(tower.ObjectFor(slab), "The slab is out of the list");
            Assert.IsTrue(before[slab].go == null, "The slab's object is gone");
            Assert.IsTrue(before[slab].mesh == null, "The slab's mesh is freed");
            Assert.AreEqual(179 + pieces, spawner.TowerRoot.childCount);

            foreach (KeyValuePair<int, (GameObject go, Mesh mesh, Vector3 at)> b in before)
            {
                if (b.Key == slab) continue;
                GameObject go = tower.ObjectFor(b.Key);
                Assert.AreSame(b.Value.go, go, $"Slab {b.Key}");
                Assert.IsTrue(go.activeSelf, $"Slab {b.Key}");
                Assert.AreSame(b.Value.mesh, go.GetComponent<MeshFilter>().sharedMesh, $"Slab {b.Key}");
                Assert.AreEqual(b.Value.at, go.transform.position, $"Slab {b.Key}");
            }
        }

        [Test]
        public void EveryPieceOfEverySlabHasItsNumberMaterialsAndExactCollider()
        {
            // Each slab is hit at one of its corners, at tiers 1 to 4 in turn.
            LiveChunks live = tower.Live;
            double[] milliseconds = new double[4], slowest = new double[4];
            for (int s = 0; s < 180; s++)
            {
                float3 hit = live.Shapes.Corners[live.Shapes.Pieces[live.IndexOf(s)].CornerStart];
                Assert.IsTrue(tower.TryBreak(s, hit, 1 + s % 4, HitSeed.For(12345u, s), out BreakResult broke));
                milliseconds[s % 4] += broke.Milliseconds / 45;
                slowest[s % 4] = math.max(slowest[s % 4], broke.Milliseconds);
            }
            for (int t = 0; t < 4; t++)
                TestContext.WriteLine($"Tier {t + 1}: {milliseconds[t]:0.00} ms per break, slowest {slowest[t]:0.00} ms");
            float worstCorner = 0f, worstFace = 0f;
            Assert.Greater(live.Count, 180 * 10);
            Assert.AreEqual(live.Count, spawner.TowerRoot.childCount);

            for (int i = 0; i < live.Count; i++)
            {
                GameObject go = tower.ObjectFor(live[i].Id);
                var label = go.GetComponent<ImpactTarget>();
                Assert.AreEqual(live[i].Id, label.SlabId);
                Assert.AreSame(spawner.TowerRoot, label.Structure);

                var collider = go.GetComponent<MeshCollider>();
                Assert.IsTrue(collider.convex, go.name);

                // Rays, as icicles use, not Collider.ClosestPoint: that was up to 18 cm wrong on some pieces
                // whose colliders are right. A ray at every corner must meet the collider there, and a ray
                // at the middle of every face must meet it on the face, so it is neither smaller nor bigger.
                ConvexPiece info = live.Shapes.Pieces[i];
                int faceCorner = 0;
                Mesh drawn = go.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] vertices = drawn.vertices;
                bool anyOutside = false;
                for (int f = 0; f < info.FaceCount; f++)
                {
                    ConvexFace face = live.Shapes.Faces[info.FaceStart + f];
                    anyOutside |= !face.Interior;
                    Vector3 middle = Vector3.zero;
                    for (int k = 0; k < face.LoopCount; k++, faceCorner++)
                    {
                        Vector3 corner = live.Shapes.Corners[info.CornerStart + live.Shapes.Loops[face.LoopStart + k]];
                        middle += corner / face.LoopCount;
                        float atCorner = RayError(collider, corner, (corner - go.transform.localPosition).normalized);
                        // Measured: 6 mm on the two sharp corners of one flat sliver, all others under 5 mm.
                        if (atCorner > 1e-2f) Assert.Fail($"{go.name}: collider is {atCorner} m off at a corner");
                        worstCorner = math.max(worstCorner, atCorner);
                        // Drawn 2% smaller around the object's position.
                        Vector3 centre = go.transform.localPosition;
                        float wrong = Vector3.Distance((corner - centre) * Scale, vertices[faceCorner]);
                        if (wrong > 1e-5f) Assert.Fail($"{go.name}: drawn corner is off by {wrong} m");
                    }
                    // Gap to the surface, not along the ray: on a 1 mm sliver of a face the ray grazes past.
                    bool met = collider.Raycast(new Ray((float3)middle + face.Normal, -face.Normal), out RaycastHit hit, 5f);
                    float atFace = met ? math.abs(Vector3.Dot(hit.normal, middle - hit.point)) : float.MaxValue;
                    worstFace = math.max(worstFace, atFace);
                    if (atFace > 1e-3f) Assert.Fail($"{go.name}: collider is {atFace} m off on a face");
                }
                Assert.AreEqual(vertices.Length, faceCorner, go.name);

                Material[] materials = go.GetComponent<MeshRenderer>().sharedMaterials;
                Assert.AreEqual(drawn.subMeshCount, materials.Length, go.name);
                Assert.AreSame(interior, materials[materials.Length - 1], go.name);
                Assert.AreEqual(anyOutside ? 2 : 1, materials.Length, go.name);
                if (anyOutside) Assert.AreSame(outside, materials[0], go.name);
            }
            TestContext.WriteLine($"{live.Count} pieces, worst corner " +
                                  $"{worstCorner * 1000f:0.0} mm, worst face {worstFace * 1000f:0.000} mm");
        }

        /// <summary>How far from a point the collider is met by a ray coming from 1 m further out.</summary>
        private static float RayError(Collider collider, Vector3 point, Vector3 outward)
        {
            bool met = collider.Raycast(new Ray(point + outward, -outward), out RaycastHit hit, 5f);
            return met ? math.abs(hit.distance - 1f) : float.MaxValue;
        }

        [Test]
        public void HittingAPieceIsRecordedButBreaksNothing()
        {
            Apply(Shoot(Front, Vector3.left), 1, out HitRecord first, out BreakResult broke);
            Assert.IsTrue(Apply(Shoot(Front, Vector3.left), 4, out HitRecord second, out BreakResult result));

            Assert.AreEqual(1, second.Number);
            Assert.That(second.SlabId, Is.InRange(180, 179 + broke.PieceCount), "A piece, not the old slab");
            Assert.AreNotEqual(first.SlabId, second.SlabId);
            Assert.AreEqual(0, result.PieceCount);
            Assert.AreEqual(broke.ChunksNow, tower.Live.Count);
            Assert.AreEqual(broke.ChunksNow, spawner.TowerRoot.childCount);
        }

        [TestCase(3, false, 2, 0)]   // too weak
        [TestCase(3, false, 3, 9)]   // just enough: depth 1
        [TestCase(3, false, 4, 11)]  // depth 2
        [TestCase(1, true, 4, 0)]    // indestructible
        public void MaterialDecidesWhetherAndHowMuchBreaks(int hardness, bool indestructible, int tier, int pieces)
        {
            var material = ScriptableObject.CreateInstance<DestructibleMaterial>();
            var data = Object.Instantiate(AssetDatabase.LoadAssetAtPath<TowerData>(TowerPath));
            try
            {
                var m = new SerializedObject(material);
                m.FindProperty("hardnessTier").intValue = hardness;
                m.FindProperty("indestructible").boolValue = indestructible;
                m.ApplyModifiedPropertiesWithoutUndo();
                var d = new SerializedObject(data);
                d.FindProperty("material").objectReferenceValue = material;
                d.ApplyModifiedPropertiesWithoutUndo();
                var s = new SerializedObject(spawner);
                s.FindProperty("tower").objectReferenceValue = data;
                s.ApplyModifiedPropertiesWithoutUndo();
                spawner.Spawn();
                tower = spawner.Structure;

                Assert.IsTrue(Apply(Shoot(Front, Vector3.left), tier, out _, out BreakResult result), "Still recorded");
                Assert.AreEqual(pieces, result.PieceCount);
                Assert.AreEqual(pieces == 0 ? 180 : 179 + pieces, tower.Live.Count);
            }
            finally
            {
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void FloorHitBreaksNothingAndIsNotRecorded()
        {
            RaycastHit hit = Shoot(new Vector3(10f, 5f, -10f), Vector3.down);
            Assert.IsFalse(Apply(hit, 4, out _, out BreakResult result));
            Assert.AreEqual(0, result.PieceCount);
            Assert.AreEqual(0, log.Hits.Count);
            Assert.AreEqual(180, tower.Live.Count);
            Assert.AreEqual(180, spawner.TowerRoot.childCount);
        }

        [Test]
        public void SecondHitInTheSameFrameGoesToThePieceAtThatSpot()
        {
            // Both shots are found before either is applied, as when two icicles land in one frame.
            RaycastHit a = Shoot(Front, Vector3.left), b = Shoot(Front + Vector3.up * 0.3f, Vector3.left);
            ImpactTarget slab = a.collider.GetComponent<ImpactTarget>();
            Assert.AreSame(slab, b.collider.GetComponent<ImpactTarget>(), "Both on one slab");

            Apply(a, 1, out _, out _);
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, slab, 1f, 1, b.point, Vector3.left,
                out HitRecord second, out BreakResult result));

            // The same shot a frame later must name the same piece.
            int later = Shoot(Front + Vector3.up * 0.3f, Vector3.left).collider.GetComponent<ImpactTarget>().SlabId;
            Assert.AreEqual(later, second.SlabId);
            Assert.AreEqual(0, result.PieceCount);
        }

        [Test]
        public void ShotsCannotSlipThroughCracksEvenOnAMovedAndTurnedTower()
        {
            host.transform.SetPositionAndRotation(new Vector3(5f, 1f, -3f), Quaternion.Euler(0f, 30f, 0f));
            Physics.SyncTransforms();
            RaycastHit first = Shoot(Front, Vector3.left);
            Apply(first, 1, out HitRecord record, out _);

            int pieceHits = 0;
            for (float y = 4.05f; y < 6f; y += 0.05f)
            {
                for (float z = -0.75f; z <= 0.75f; z += 0.05f)
                {
                    RaycastHit hit = Shoot(new Vector3(10f, y, z), Vector3.left);
                    Assert.AreEqual(7f, hit.distance, 1e-3f, $"Outer face at height {y}, {z}");
                    if (hit.collider.GetComponent<ImpactTarget>().SlabId >= 180) pieceHits++;
                }
            }
            Assert.Greater(pieceHits, 100, "The shots covered the broken slab " + record.SlabId);
        }

        [Test]
        public void AMovedAndTurnedTowerBreaksTheSameWay()
        {
            // Catches a hit position passed on in world coordinates instead of the tower's own.
            Apply(Shoot(Front, Vector3.left), 2, out _, out _);
            float3[] expected = tower.Live.Shapes.Corners.AsArray().ToArray();

            spawner.Spawn();
            tower = spawner.Structure;
            log = new HitLog(12345u);
            host.transform.SetPositionAndRotation(new Vector3(5f, 1f, -3f), Quaternion.Euler(0f, 30f, 0f));
            Physics.SyncTransforms();
            Apply(Shoot(Front, Vector3.left), 2, out _, out _);

            float3[] actual = tower.Live.Shapes.Corners.AsArray().ToArray();
            Assert.AreEqual(expected.Length, actual.Length);
            for (int i = 0; i < actual.Length; i++)
                Assert.Less(math.distance(expected[i], actual[i]), 1e-3f, $"Corner {i}");
        }

        [Test]
        public void SpawningAgainRestoresTheTowerAndFreesPieceMeshes()
        {
            Apply(Shoot(Front, Vector3.left), 1, out _, out BreakResult broke);
            Assert.AreEqual(2 * broke.PieceCount, PieceMeshCount(), "A drawn mesh and a collider mesh for each piece");

            spawner.Spawn();
            Assert.AreEqual(0, PieceMeshCount());
            Assert.AreEqual(180, spawner.TowerRoot.childCount);
            Assert.AreEqual(180, spawner.Structure.Live.Count);
        }

        private static int PieceMeshCount()
        {
            int count = 0;
            foreach (Mesh mesh in Resources.FindObjectsOfTypeAll<Mesh>())
                if (mesh.name.StartsWith("Piece ")) count++;
            return count;
        }

        [Test]
        public void ReadoutShowsPieceCountAndBreakTime()
        {
            Assert.AreEqual("Last break: none yet", BaselineCaster.DescribeLastBreak(default));
            Assert.AreEqual("Last break: 8 pieces in 1.23 ms   (187 in tower)",
                BaselineCaster.DescribeLastBreak(new BreakResult(8, 187, 1.234)));
        }
    }
}
