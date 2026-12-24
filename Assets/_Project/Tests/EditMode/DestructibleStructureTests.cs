using System.Collections.Generic;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks what a hit does to the real tower's scene objects (Step 3 slices 3b to 3e), without Play
    /// mode: the slabs in reach are swapped for pieces with matching numbers and colliders, other slabs are
    /// left alone, pieces break again, the result is the same at any frame rate, and floor hits and hits too weak
    /// for the material break nothing.
    /// How it looks is checked by eye in Play mode.
    /// </summary>
    public class DestructibleStructureTests
    {
        private const string TowerPath = "Assets/_Project/Data/Towers/BaselineTower.asset";
        private const string FracturePath = "Assets/_Project/Data/Fracture/BaselineFracture.asset";
        private const string BudgetsPath = "Assets/_Project/Data/Budgets/BaselineBudgets.asset";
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
            so.FindProperty("budgets").objectReferenceValue = AssetDatabase.LoadAssetAtPath<DestructionBudgets>(BudgetsPath);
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

        private bool Apply(RaycastHit hit, int tier, out HitRecord record, out BreakResult result)
        {
            bool recorded = DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, tier,
                hit.point, Vector3.left, out record, out result);
            tower.FinishBuilding();
            return recorded;
        }

        /// <summary>What the break rules give for a hit on an untouched tower, worked out without the scene.</summary>
        private static float3[] ExpectedCorners(HitRecord hit, int depth, out int pieces, out int slabCount)
        {
            var data = AssetDatabase.LoadAssetAtPath<FractureData>(FracturePath);
            var slabs = new NativeList<Chunk>(Allocator.Temp);
            var corners = new NativeList<float3>(Allocator.Temp);
            var broken = new NativeList<int>(Allocator.Temp);
            using var live = new LiveChunks();
            TowerBuilder.Build(TowerShape.FromData(AssetDatabase.LoadAssetAtPath<TowerData>(TowerPath)), slabs, corners);
            for (int i = 0; i < slabs.Length; i++) live.AddSlab(slabs[i], corners.AsArray());
            pieces = live.BreakAround(hit.SlabId, hit.LocalPosition, data.AmountsFor(depth), data.GrazeDepth, float.PositiveInfinity, hit.Seed, broken);
            slabCount = broken.Length;
            return Corners(live);
        }

        private static float3[] Corners(LiveChunks live) => live.Shapes.Corners.AsArray().ToArray();

        // Side 0's outer face is the plane x = 3.
        private static readonly Vector3 Front = new Vector3(10f, 5f, 0.25f);

        [Test]
        public void WarmUpLeavesAFreshTowerAndRealHitsGiveTheSamePieces()
        {
            Transform t = host.transform;
            Apply(Shoot(Front, Vector3.left), 4, out HitRecord without, out _);
            float3[] expected = Corners(tower.Live);

            spawner.Spawn();
            int freshMeshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            spawner.WarmUp();
            TestContext.WriteLine($"Warm-up took {watch.Elapsed.TotalMilliseconds:0.0} ms");
            tower = spawner.Structure;

            Assert.AreEqual(180, tower.Live.Count);
            Assert.AreEqual(180, tower.Live.NextId, "No chunk numbers used up");
            Assert.AreEqual(180, spawner.TowerRoot.childCount);
            Assert.AreEqual(2, t.childCount, "One tower and one floor");
            Assert.AreEqual(0, tower.WaitingCount);
            Assert.AreEqual(0, tower.LastBreak.PieceCount);
            Assert.AreEqual(freshMeshes, Resources.FindObjectsOfTypeAll<Mesh>().Length, "No practice meshes left behind");

            log = new HitLog(12345u);
            Apply(Shoot(Front, Vector3.left), 4, out HitRecord with, out _);
            Assert.AreEqual(without.Seed, with.Seed);
            Assert.AreEqual(without.SlabId, with.SlabId);
            CollectionAssert.AreEqual(expected, Corners(tower.Live));
        }

        [Test]
        public void HitSwapsTheSlabsInReachForPiecesAndLeavesTheOthersAlone([Values(1, 2, 3, 4)] int tier)
        {
            var before = new Dictionary<int, (GameObject go, Mesh mesh, Vector3 at)>();
            for (int i = 0; i < 180; i++)
            {
                GameObject go = tower.ObjectFor(i);
                before.Add(i, (go, go.GetComponent<MeshFilter>().sharedMesh, go.transform.position));
            }

            Assert.IsTrue(Apply(Shoot(Front, Vector3.left), tier, out HitRecord record, out BreakResult result));

            CollectionAssert.AreEqual(ExpectedCorners(record, tier, out int pieces, out int slabCount), Corners(tower.Live));
            Assert.AreEqual(pieces, result.PieceCount);
            Assert.AreEqual(slabCount, result.BrokenCount);
            Assert.AreEqual(180 - slabCount + pieces, result.ChunksNow);
            Assert.Greater(result.Milliseconds, 0.0);
            Assert.AreEqual(result.ChunksNow, spawner.TowerRoot.childCount);
            Assert.Less(tower.Live.IndexOf(record.SlabId), 0, "The slab that was hit broke");

            foreach (KeyValuePair<int, (GameObject go, Mesh mesh, Vector3 at)> b in before)
            {
                GameObject go = tower.ObjectFor(b.Key);
                if (tower.Live.IndexOf(b.Key) < 0)
                {
                    Assert.IsNull(go, $"Slab {b.Key} is out of the list");
                    Assert.IsTrue(b.Value.go == null, $"Slab {b.Key}'s object is gone");
                    Assert.IsTrue(b.Value.mesh == null, $"Slab {b.Key}'s mesh is freed");
                    continue;
                }
                Assert.AreSame(b.Value.go, go, $"Slab {b.Key}");
                Assert.IsTrue(go.activeSelf, $"Slab {b.Key}");
                Assert.AreSame(b.Value.mesh, go.GetComponent<MeshFilter>().sharedMesh, $"Slab {b.Key}");
                Assert.AreEqual(b.Value.at, go.transform.position, $"Slab {b.Key}");
            }
        }

        [Test]
        public void EveryPieceHasItsNumberMaterialsAndExactCollider([Values(1, 2, 3, 4)] int tier)
        {
            // Hits slab after slab at one of its corners, until the whole tower is broken.
            LiveChunks live = tower.Live;
            int breaks = 0, slowestPieces = 0;
            double milliseconds = 0.0, slowest = 0.0, perPiece = 0.0;
            for (int s = 0; s < 180; s++)
            {
                int index = live.IndexOf(s);
                if (index < 0) continue;   // broken by a hit beside it
                float3 hit = live.Shapes.Corners[live.Shapes.Pieces[index].CornerStart];
                Assert.IsTrue(tower.TryBreak(s, hit, tier, HitSeed.For(12345u, s), out _));
                tower.FinishBuilding();
                BreakResult broke = tower.LastBreak;
                breaks++;
                milliseconds += broke.Milliseconds;
                perPiece += broke.PieceCount;
                if (broke.Milliseconds > slowest) { slowest = broke.Milliseconds; slowestPieces = broke.PieceCount; }
            }
            TestContext.WriteLine($"Tier {tier}: {breaks} breaks, {milliseconds / breaks:0.00} ms each, " +
                                  $"{milliseconds / perPiece:0.000} ms per piece, slowest {slowest:0.00} ms for {slowestPieces} pieces");
            float worstCorner = 0f, worstFace = 0f, worstGap = 0f;
            int trimmed = 0, fullSize = 0, slivers = 0;
            Assert.Greater(live.Count, 180 * 3);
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
                float pieceWorst = 0f;
                // Rays slide past pieces thinner than 2 mm, so for those the real distance is measured instead.
                bool sliver = PieceChecks.Thickness(live.Shapes, i) < 2e-3;
                if (sliver) slivers++;
                for (int f = 0; f < info.FaceCount; f++)
                {
                    ConvexFace face = live.Shapes.Faces[info.FaceStart + f];
                    anyOutside |= !face.Interior;
                    Vector3 middle = Vector3.zero;
                    for (int k = 0; k < face.LoopCount; k++, faceCorner++)
                    {
                        Vector3 corner = live.Shapes.Corners[info.CornerStart + live.Shapes.Loops[face.LoopStart + k]];
                        middle += corner / face.LoopCount;
                        float gap, atCorner = 0f;
                        if (sliver) gap = NearestSurface(collider, corner, go.transform.localPosition);
                        else atCorner = RayError(collider, corner, (corner - go.transform.localPosition).normalized, out gap);
                        // Unity trims corners a little (measured: 1.6 mm at most). Along a very sharp tip that looks like
                        // more: measured up to 4.4 cm, for a real gap of 0.7 mm.
                        worstGap = math.max(worstGap, gap);
                        if (gap > 2e-3f) Assert.Fail($"{go.name}: collider surface is {gap} m from a corner");
                        if (atCorner > 5e-2f) Assert.Fail($"{go.name}: collider is {atCorner} m off at a corner");
                        pieceWorst = math.max(pieceWorst, atCorner);
                        worstCorner = math.max(worstCorner, atCorner);
                        // Small pieces are drawn 2% smaller around the object's position, leftovers at full size.
                        Vector3 centre = go.transform.localPosition;
                        float wrong = Vector3.Distance((corner - centre) * (live[i].PartOfWall ? 1f : Scale), vertices[faceCorner]);
                        if (wrong > 1e-5f) Assert.Fail($"{go.name}: drawn corner is off by {wrong} m");
                    }
                    // A facet under half a millimetre wide is too small to aim at (measured: every missed ray was at
                    // one under 0.25 mm). Its corners were checked above.
                    if (Width(live.Shapes, info, face) < 5e-4f) continue;
                    // Gap to the surface, not along the ray: on a 1 mm sliver of a face the ray grazes past.
                    bool met = collider.Raycast(new Ray((float3)middle + face.Normal, -face.Normal), out RaycastHit hit, 5f);
                    float atFace = met ? math.abs(Vector3.Dot(hit.normal, middle - hit.point)) : float.MaxValue;
                    worstFace = math.max(worstFace, atFace);
                    if (atFace > 1e-3f) Assert.Fail($"{go.name}: collider is {atFace} m off on a face");
                }
                if (pieceWorst > 1e-2f) trimmed++;
                if (live[i].PartOfWall) fullSize++;
                Assert.AreEqual(vertices.Length, faceCorner, go.name);

                Material[] materials = go.GetComponent<MeshRenderer>().sharedMaterials;
                Assert.AreEqual(drawn.subMeshCount, materials.Length, go.name);
                Assert.AreSame(interior, materials[materials.Length - 1], go.name);
                Assert.AreEqual(anyOutside ? 2 : 1, materials.Length, go.name);
                if (anyOutside) Assert.AreSame(outside, materials[0], go.name);
            }
            TestContext.WriteLine($"{live.Count} pieces, worst corner {worstCorner * 1000f:0.0} mm (real gap {worstGap * 1000f:0.00} mm), " +
                                  $"{slivers} slivers under 2 mm, {trimmed} pieces over 10 mm, worst face {worstFace * 1000f:0.000} mm");
            Assert.That(fullSize, Is.InRange(1, live.Count - 1), "Both sizes were checked");
            Assert.LessOrEqual(trimmed, 4, "Pieces with a corner trimmed by more than 1 cm");
        }

        /// <summary>About how wide a face is at its narrow side: twice its area divided by its outline.</summary>
        private static float Width(in ConvexPieces p, ConvexPiece info, ConvexFace face)
        {
            float3 Corner(in ConvexPieces q, int k) => q.Corners[info.CornerStart + q.Loops[face.LoopStart + k % face.LoopCount]];
            float outline = 0f;
            float3 area = 0f, first = Corner(p, 0);
            for (int k = 0; k < face.LoopCount; k++)
            {
                float3 a = Corner(p, k), b = Corner(p, k + 1);
                outline += math.distance(a, b);
                area += math.cross(a - first, b - first) * 0.5f;
            }
            return 2f * math.length(area) / outline;
        }

        /// <summary>
        /// How far from a point the collider is met by a ray coming from 1 m further out, and the gap between the
        /// point and the surface that was met.
        /// </summary>
        private static float RayError(Collider collider, Vector3 point, Vector3 outward, out float gap)
        {
            bool met = collider.Raycast(new Ray(point + outward, -outward), out RaycastHit hit, 5f);
            gap = met ? math.abs(Vector3.Dot(hit.normal, point - hit.point)) : float.MaxValue;
            return met ? math.abs(hit.distance - 1f) : float.MaxValue;
        }

        /// <summary>Distance from a corner to the nearest spot found on the collider, with rays from all sides.</summary>
        private static float NearestSurface(Collider collider, Vector3 corner, Vector3 centre)
        {
            float nearest = float.MaxValue;
            for (int r = 0; r < 4000; r++)
            {
                Vector3 target = Vector3.Lerp(corner, centre, r / 4000f * 0.2f);
                Vector3 side = Quaternion.Euler(r * 137.5f, r * 73.1f, 0f) * Vector3.forward;
                if (collider.Raycast(new Ray(target + side, -side), out RaycastHit hit, 5f))
                    nearest = math.min(nearest, Vector3.Distance(hit.point, corner));
            }
            return nearest;
        }

        [Test]
        public void HittingAPieceBreaksItAgain()
        {
            Apply(Shoot(Front, Vector3.left), 1, out HitRecord first, out BreakResult broke);
            GameObject old = Shoot(Front, Vector3.left).collider.gameObject;
            Mesh drawn = old.GetComponent<MeshFilter>().sharedMesh, exact = old.GetComponent<MeshCollider>().sharedMesh;
            Assert.IsTrue(Apply(Shoot(Front, Vector3.left), 4, out HitRecord second, out BreakResult result));

            Assert.AreEqual(1, second.Number);
            Assert.That(second.SlabId, Is.InRange(180, 179 + broke.PieceCount), "A piece, not the old slab");
            Assert.AreNotEqual(first.SlabId, second.SlabId);
            Assert.Greater(result.PieceCount, 1);
            Assert.Less(tower.Live.IndexOf(second.SlabId), 0, "The piece broke");
            Assert.AreEqual(broke.ChunksNow - result.BrokenCount + result.PieceCount, tower.Live.Count);
            Assert.IsTrue(old == null && drawn == null && exact == null, "Its object and both meshes are freed");
            AssertObjectsMatchTheList();
            Assert.AreEqual(2 * PiecesNow(), PieceMeshCount());
        }

        [Test]
        public void ManyHitsOnOneSpotEndInPiecesTooSmallToBreak()
        {
            int hits = 0;
            BreakResult result;
            do
            {
                Apply(Shoot(Front, Vector3.left), 1, out _, out result);
                AssertObjectsMatchTheList();
                Assert.Less(++hits, 200);
            }
            while (result.PieceCount > 0);
            TestContext.WriteLine($"Nothing within 0.4 m breaks any more after {hits - 1} tier 1 hits, {tower.Live.Count} chunks");
            BreakResult last = tower.LastBreak;
            Assert.Greater(last.PieceCount, 0, "A hit that breaks nothing does not wipe the readout");
            int recorded = log.Hits.Count;
            Assert.IsTrue(Apply(Shoot(Front, Vector3.left), 1, out _, out result), "Still recorded");
            Assert.AreEqual(recorded + 1, log.Hits.Count);
            Assert.AreEqual(2 * PiecesNow(), PieceMeshCount(), "No meshes left behind");
        }

        [Test]
        public void PiecesThatBreakBeforeTheyHaveObjectsAreStillShownRight()
        {
            // Four strong hits with no time in between to make objects. Shots must always find the wall.
            for (int n = 0; n < 4; n++)
            {
                RaycastHit hit = Shoot(Front + new Vector3(0f, 0.7f * n, 0.1f * n), Vector3.left);
                Assert.AreEqual(7f, hit.distance, 1e-3f, $"Hit {n}");
                Assert.IsTrue(DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, 4, hit.point,
                    Vector3.left, out HitRecord record, out BreakResult result));
                Assert.Greater(result.PieceCount, 0, $"Hit {n}");
                for (float y = 3.1f; y < 9f; y += 0.4f)
                    Assert.AreEqual(7f, Shoot(new Vector3(10f, y, 0.25f), Vector3.left).distance, 1e-3f, $"No gap at height {y}");
            }
            Assert.Greater(tower.WaitingCount, 0);
            float3[] corners = Corners(tower.Live);
            tower.FinishBuilding();
            CollectionAssert.AreEqual(corners, Corners(tower.Live));
            AssertObjectsMatchTheList();
            Assert.AreEqual(2 * PiecesNow(), PieceMeshCount());
            TestContext.WriteLine(BaselineCaster.DescribeLastBreak(tower.LastBreak));
        }

        private int PiecesNow()
        {
            int count = 0;
            for (int i = 0; i < tower.Live.Count; i++) if (tower.Live[i].Level != ChunkLevel.Slab) count++;
            return count;
        }

        [TestCase(3, false, 2, 0)]   // too weak
        [TestCase(3, false, 3, 1)]   // just enough
        [TestCase(3, false, 4, 2)]
        [TestCase(1, true, 4, 0)]    // indestructible
        public void MaterialDecidesWhetherAndHowMuchBreaks(int hardness, bool indestructible, int tier, int depth)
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

                Assert.IsTrue(Apply(Shoot(Front, Vector3.left), tier, out HitRecord record, out BreakResult result), "Still recorded");
                if (depth == 0)
                {
                    Assert.AreEqual(0, result.PieceCount);
                    Assert.AreEqual(180, tower.Live.Count);
                }
                else CollectionAssert.AreEqual(ExpectedCorners(record, depth, out _, out _), Corners(tower.Live));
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
                out HitRecord second, out _));
            tower.FinishBuilding();
            float3[] corners = Corners(tower.Live);

            // The same shots, but the second a frame later, must hit the same piece and break the same way.
            spawner.Spawn();
            tower = spawner.Structure;
            log = new HitLog(12345u);
            Apply(Shoot(Front, Vector3.left), 1, out _, out _);
            Apply(Shoot(Front + Vector3.up * 0.3f, Vector3.left), 1, out HitRecord later, out _);
            Assert.AreEqual(later.SlabId, second.SlabId);
            // Within 1 mm: the two shots meet colliders with different meshes, so they land a rounding error apart.
            float3[] expected = Corners(tower.Live);
            Assert.AreEqual(expected.Length, corners.Length);
            for (int i = 0; i < corners.Length; i++) Assert.Less(math.distance(expected[i], corners[i]), 1e-3f, $"Corner {i}");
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

        // ---- Spread over frames ----

        [Test]
        public void SlabsWaitingForTheirPiecesStaySolidAndAllGetTheirTurn()
        {
            RaycastHit hit = Shoot(Front, Vector3.left);
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, 4, hit.point,
                Vector3.left, out HitRecord record, out BreakResult result));
            int waiting = tower.WaitingCount;
            Assert.AreEqual(result.BrokenCount - 1, waiting, "Only the slab that was hit is swapped at once");
            Assert.IsNull(tower.ObjectFor(record.SlabId));
            float3[] corners = Corners(tower.Live);

            // One new frame at a time. Every frame must swap at least one slab.
            int frame = Time.frameCount;
            while (tower.WaitingCount > 0)
            {
                for (float y = 3.1f; y < 7f; y += 0.4f)
                    Assert.AreEqual(7f, Shoot(new Vector3(10f, y, 0.25f), Vector3.left).distance, 1e-3f, $"No gap at height {y}");
                int before = tower.WaitingCount;
                tower.ContinueBuilding(++frame);
                Assert.Less(tower.WaitingCount, before);
                Assert.LessOrEqual(frame - Time.frameCount, waiting);
            }
            CollectionAssert.AreEqual(corners, Corners(tower.Live), "Making objects does not change the shapes");
            AssertObjectsMatchTheList();
            Assert.AreEqual(1 + frame - Time.frameCount, tower.LastBreak.Frames);
            TestContext.WriteLine(BaselineCaster.DescribeLastBreak(tower.LastBreak));

            tower.ContinueBuilding(++frame);   // nothing left to do
            AssertObjectsMatchTheList();
        }

        private void AssertObjectsMatchTheList()
        {
            Assert.AreEqual(tower.Live.Count, spawner.TowerRoot.childCount);
            for (int i = 0; i < tower.Live.Count; i++)
                Assert.IsNotNull(tower.ObjectFor(tower.Live[i].Id), $"Chunk {tower.Live[i].Id}");
        }

        [Test]
        public void SameBreaksAtAnyFrameRate()
        {
            // Icicles fired together from different distances. At 2 frames per second they all land in the
            // same frame, before any object of the first break is made. Some reach the same slabs.
            float3[] reference = BreakAtFrameRate(_ => 1f / 144f, out List<(int, int, bool)> chunks, out int[] hitChunks);
            Assert.AreEqual(6, hitChunks.Length);
            Assert.GreaterOrEqual(hitChunks[1], 180, "Meets a piece of the slab the first shot hit");
            Assert.GreaterOrEqual(hitChunks[2], 180, "Meets a piece of a neighbour");
            var others = new System.Func<int, float>[]
                { _ => 1f / 60f, _ => 1f / 30f, _ => 1f / 2f, i => i % 2 == 0 ? 1f / 20f : 1f / 200f };
            for (int run = 0; run < others.Length; run++)
            {
                float3[] corners = BreakAtFrameRate(others[run], out List<(int, int, bool)> c, out int[] h);
                CollectionAssert.AreEqual(hitChunks, h, $"Chunks hit, run {run}");
                CollectionAssert.AreEqual(chunks, c, $"Numbers, parents and anchors, run {run}");
                Assert.AreEqual(reference.Length, corners.Length);
                float worst = 0f;
                for (int i = 0; i < corners.Length; i++) worst = math.max(worst, math.distance(reference[i], corners[i]));
                TestContext.WriteLine($"Run {run}: {chunks.Count} chunks, worst corner {worst * 1000f:0.0000} mm");
                Assert.Less(worst, 1e-3f, $"Run {run}");
            }
        }

        private float3[] BreakAtFrameRate(System.Func<int, float> frameSeconds, out List<(int, int, bool)> chunks, out int[] hitChunks)
        {
            const string icicle = "Assets/_Project/Data/Spells/Icicle.asset";
            spawner.Spawn();
            tower = spawner.Structure;
            log = new HitLog(12345u);
            var icicles = new IcicleProjectiles(AssetDatabase.LoadAssetAtPath<IcicleSpellData>(icicle), outside, host.transform);
            try
            {
                // Height, sideways, distance and tier. The second lands on pieces of the slab the first one hit, the
                // third on a neighbour that broke with it and, at low frame rates, still waits for its pieces.
                (float y, float z, float x, int tier)[] shots =
                    { (5f, 0.25f, 8f, 4), (5.3f, 0.2f, 9f, 3), (6.4f, 0.3f, 9.5f, 4),
                      (9f, 0.1f, 10f, 3), (12.1f, -0.3f, 11f, 2), (13.9f, 0.4f, 12f, 4) };
                foreach ((float y, float z, float x, int tier) s in shots)
                    icicles.Fire(new Ray(new Vector3(s.x, s.y, s.z), Vector3.left), 0.2f, s.tier);

                int frame = Time.frameCount;
                for (int i = 0; icicles.FlyingCount > 0 && i < 1000; i++)
                {
                    icicles.Tick(frameSeconds(i));
                    foreach (IcicleImpact hit in icicles.Impacts)
                        DestructibleStructure.ApplyHit(log, hit.Target, hit.Power, (int)hit.Power, hit.Point, hit.Direction, out _, out _);
                    tower.ContinueBuilding(++frame);
                }
            }
            finally
            {
                icicles.Dispose();
            }
            tower.FinishBuilding();
            AssertObjectsMatchTheList();

            chunks = new List<(int, int, bool)>();
            for (int i = 0; i < tower.Live.Count; i++)
                chunks.Add((tower.Live[i].Id, tower.Live[i].ParentId, tower.Live[i].Anchored));
            hitChunks = new int[log.Hits.Count];
            for (int i = 0; i < hitChunks.Length; i++) hitChunks[i] = log.Hits[i].SlabId;
            return Corners(tower.Live);
        }

        [Test]
        public void SpawningAgainWhileSlabsAreWaitingStartsClean()
        {
            RaycastHit hit = Shoot(Front, Vector3.left);
            DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, 4, hit.point, Vector3.left, out _, out _);
            Assert.Greater(tower.WaitingCount, 0);
            spawner.Spawn();
            tower = spawner.Structure;
            Assert.AreEqual(0, tower.WaitingCount);
            Assert.AreEqual(180, tower.Live.Count);
            Assert.AreEqual(0, PieceMeshCount());
            AssertObjectsMatchTheList();
        }

        [Test]
        public void ReadoutShowsPiecesSlabsAndBreakTime()
        {
            Assert.AreEqual("Last break: none yet\n", BaselineCaster.DescribeLastBreak(default));
            var b = new BreakResult
                { PieceCount = 133, BrokenCount = 17, ChunksNow = 296, Milliseconds = 24.12, Frames = 4, LongestFrame = 8.34 };
            Assert.AreEqual("Last break: 133 pieces from 17 chunks   (296 in tower)\n   24.1 ms over 4 frames, longest 8.3 ms",
                BaselineCaster.DescribeLastBreak(b));
            b.BrokenCount = b.Frames = 1;
            StringAssert.Contains("from 1 chunk ", BaselineCaster.DescribeLastBreak(b));
            StringAssert.Contains("over 1 frame,", BaselineCaster.DescribeLastBreak(b));
        }
    }
}
