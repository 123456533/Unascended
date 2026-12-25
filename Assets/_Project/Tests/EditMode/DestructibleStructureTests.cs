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
        private const string StonePath = "Assets/_Project/Art/Materials/Stone.mat";
        private const string FloorPath = "Assets/_Project/Art/Materials/FloorPlaceholder.mat";
        private const float Scale = 0.98f;

        private GameObject host;
        private TowerSpawner spawner;
        private DestructibleStructure tower;
        private Material stone;
        private HitLog log;

        [SetUp]
        public void SetUp()
        {
            stone = AssetDatabase.LoadAssetAtPath<Material>(StonePath);
            Assert.IsNotNull(stone, StonePath);
            host = new GameObject("DestructibleStructureTests tower");
            spawner = host.AddComponent<TowerSpawner>();
            var so = new SerializedObject(spawner);
            so.FindProperty("tower").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TowerData>(TowerPath);
            so.FindProperty("slabMaterial").objectReferenceValue = stone;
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

        /// <summary>What stands after a hit on an untouched tower by the break and fall rules, worked out without the scene.</summary>
        private static float3[] ExpectedCorners(HitRecord hit, int depth, out int pieces, out int slabCount, out int fell)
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
            using var holds = new Attachments(0.05f);
            using var ids = new NativeList<int>(Allocator.Persistent);
            using var groups = new NativeList<int2>(Allocator.Persistent);
            holds.Update(live);
            holds.FindFalling(live, ids, groups);
            live.Remove(ids.AsArray());
            fell = ids.Length;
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
        public void WarmUpAlsoPractisesRemovingDebris()
        {
            spawner.Practise();
            Assert.AreEqual(0, tower.Bodies.Count, "All debris was removed, so removing was practised");
            Assert.Greater(tower.Dissolved.Chunks, 50, "Not only the few that are too small");
            Assert.IsFalse(tower.IsBuilding);
            Assert.AreEqual(0, tower.DebrisSplitting, "Splitting went through all its rounds");
            Assert.AreEqual(0, tower.DebrisParticles);
        }

        [Test]
        public void WarmUpAlsoPractisesTheLoadAndTheBalanceCheck()
        {
            spawner.PractiseChecks(out int tipped, out int gaveWay);
            Assert.AreEqual(1, tipped, "The upper part lost its balance");
            Assert.AreEqual(2, gaveWay, "Both pillars were overloaded");
            Assert.Greater(tower.Fallen.Count, 100, "The parts came down");
            Assert.IsFalse(tower.IsBuilding);
        }

        [Test]
        public void PractisingToDissolveALargeChunkSplitsItAndLeavesNothing()
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            int meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            foreach (int rounds in new[] { 0, 1, 3 })
            {
                var effect = new DissolveEffect("Practice", new DissolveLook(material, 10, 0.4f, 0.5f, new DissolveSplit(2f, 4, rounds, 0.15f, 200)), host.transform);
                effect.WarmUp();
                Assert.AreEqual(0, effect.SplittingCount);
                Assert.AreEqual(0, effect.Count);
                effect.Dispose();
                Assert.AreEqual(meshes, Resources.FindObjectsOfTypeAll<Mesh>().Length, "No meshes left behind");
            }
            Object.DestroyImmediate(material);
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

            CollectionAssert.AreEqual(ExpectedCorners(record, tier, out int pieces, out int slabCount, out int fell), Corners(tower.Live));
            Assert.AreEqual(pieces, result.PieceCount);
            Assert.AreEqual(slabCount, result.BrokenCount);
            Assert.Greater(fell, 0);
            Assert.AreEqual(fell, result.FallenCount + result.TooSmallCount);
            Assert.AreEqual(180 - slabCount + pieces - fell, result.ChunksNow);
            AssertObjectsMatchTheList();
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
            tower.MostBodies = 10000;   // it compares or adds up all debris, more than the cap of 300
            // Hits slab after slab at one of its corners, from the top down so the rest stays up. The shapes of what falls
            // are still in the lists where they were. Nothing moves: physics does not run in Edit mode.
            LiveChunks live = tower.Live;
            using var all = new ConvexPieces(Allocator.Persistent);
            var shape = new ConvexShape(Allocator.Persistent);
            var chunks = new List<LiveChunk>();
            int breaks = 0, slowestPieces = 0;
            double milliseconds = 0.0, slowest = 0.0, perPiece = 0.0;
            for (int s = 179; s >= 0; s--)
            {
                int index = live.IndexOf(s);
                if (index < 0) continue;   // broken by a hit beside it, or fallen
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
            int fell = tower.Fallen.Count;
            for (int i = 0; i < fell; i++)
            {
                tower.Fallen.Shapes.CopyTo(i, ref shape);
                all.Add(shape);
                chunks.Add(tower.Fallen[i]);
            }
            for (int i = 0; i < live.Count; i++)
            {
                live.Shapes.CopyTo(i, ref shape);
                all.Add(shape);
                chunks.Add(live[i]);
            }
            shape.Dispose();
            Assert.Greater(chunks.Count, 180 * 3);
            AssertObjectsMatchTheList();
            var objects = new Dictionary<int, GameObject>();
            foreach (ImpactTarget t in host.GetComponentsInChildren<ImpactTarget>()) if (!t.IsFloor) objects.Add(t.SlabId, t.gameObject);
            Assert.AreEqual(chunks.Count, objects.Count);

            for (int i = 0; i < chunks.Count; i++)
            {
                GameObject go = objects[chunks[i].Id];
                Vector3 centre = go.transform.position;   // the tower stands at the origin
                var label = go.GetComponent<ImpactTarget>();
                Assert.AreSame(spawner.TowerRoot, label.Structure);

                var collider = go.GetComponent<MeshCollider>();
                Assert.IsTrue(collider.convex, go.name);

                // Rays, as icicles use, not Collider.ClosestPoint: that was up to 18 cm wrong on some pieces
                // whose colliders are right. A ray at every corner must meet the collider there, and a ray
                // at the middle of every face must meet it on the face, so it is neither smaller nor bigger.
                ConvexPiece info = all.Pieces[i];
                int faceCorner = 0;
                Mesh drawn = go.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] vertices = drawn.vertices;
                Vector2[] colours = drawn.uv;
                Assert.AreEqual(vertices.Length, colours.Length, go.name);
                int triangles = 0;
                float offAlone = 0f;
                // Rays slide past pieces thinner than 2 mm, so for those the real distance is measured instead.
                bool sliver = PieceChecks.Thickness(all, i) < 2e-3;
                if (sliver) slivers++;
                for (int f = 0; f < info.FaceCount; f++)
                {
                    ConvexFace face = all.Faces[info.FaceStart + f];
                    triangles += face.LoopCount - 2;
                    float2 colour = face.Interior ? StoneColours.Interior : StoneColours.Outside;
                    Vector3 middle = Vector3.zero;
                    for (int k = 0; k < face.LoopCount; k++, faceCorner++)
                    {
                        Vector3 corner = all.Corners[info.CornerStart + all.Loops[face.LoopStart + k]];
                        middle += corner / face.LoopCount;
                        float gap, atCorner = 0f;
                        if (sliver) gap = NearestSurface(collider, corner, centre);
                        else atCorner = RayError(collider, corner, (corner - centre).normalized, out gap);
                        if (atCorner > 1e-2f) offAlone = math.max(offAlone, ErrorAlone(collider, corner, centre));
                        // Unity trims corners a little (measured: 2.2 mm at most). Along a very sharp tip that looks like
                        // more: measured up to 4.4 cm, for a real gap of 0.7 mm.
                        worstGap = math.max(worstGap, gap);
                        if (gap > 3e-3f) Assert.Fail($"{go.name}: collider surface is {gap} m from a corner");
                        if (atCorner > 5e-2f) Assert.Fail($"{go.name}: collider is {atCorner} m off at a corner");
                        worstCorner = math.max(worstCorner, atCorner);
                        // Small pieces are drawn 2% smaller around the object's position, leftovers at full size.
                        float wrong = Vector3.Distance((corner - centre) * (chunks[i].PartOfWall ? 1f : Scale), vertices[faceCorner]);
                        if (wrong > 1e-5f) Assert.Fail($"{go.name}: drawn corner is off by {wrong} m");
                        if (!colour.Equals((float2)colours[faceCorner])) Assert.Fail($"{go.name}: a face has the wrong colour");
                    }
                    // A facet under half a millimetre wide is too small to aim at (measured: every missed ray was at
                    // one under 0.25 mm). Its corners were checked above.
                    if (Width(all, info, face) < 5e-4f) continue;
                    // Gap to the surface, not along the ray: on a 1 mm sliver of a face the ray grazes past.
                    bool met = collider.Raycast(new Ray((float3)middle + face.Normal, -face.Normal), out RaycastHit hit, 5f);
                    float atFace = met ? math.abs(Vector3.Dot(hit.normal, middle - hit.point)) : float.MaxValue;
                    worstFace = math.max(worstFace, atFace);
                    if (atFace > 1e-3f) Assert.Fail($"{go.name}: collider is {atFace} m off on a face");
                }
                if (offAlone > 1e-2f) trimmed++;
                if (chunks[i].PartOfWall) fullSize++;
                Assert.AreEqual(vertices.Length, faceCorner, go.name);

                Material[] materials = go.GetComponent<MeshRenderer>().sharedMaterials;
                Assert.AreEqual(1, materials.Length, go.name);
                Assert.AreSame(stone, materials[0], go.name);
                Assert.AreEqual(1, drawn.subMeshCount, go.name);
                Assert.AreEqual(3 * triangles, drawn.triangles.Length, $"{go.name}: every face is drawn, old and new");
            }
            TestContext.WriteLine($"{chunks.Count} pieces ({fell} fell), worst corner {worstCorner * 1000f:0.0} mm (real gap {worstGap * 1000f:0.00} mm), " +
                                  $"{slivers} slivers under 2 mm, {trimmed} pieces over 10 mm, worst face {worstFace * 1000f:0.000} mm");
            Assert.That(fullSize, Is.InRange(1, chunks.Count - 1), "Both sizes were checked");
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

        /// <summary>
        /// The same for this collider's shape without the body it is on. Unity places a body of many chunks a fraction of a
        /// millimetre off, and a ray that grazes a sharp edge makes over 1 cm of that. It is not a trimmed corner.
        /// </summary>
        private static float ErrorAlone(MeshCollider collider, Vector3 corner, Vector3 centre)
        {
            var copy = new GameObject("Alone");
            copy.transform.position = centre;
            var alone = copy.AddComponent<MeshCollider>();
            alone.convex = true;
            alone.sharedMesh = collider.sharedMesh;
            Physics.SyncTransforms();
            float error = RayError(alone, corner, (corner - centre).normalized, out _);
            Object.DestroyImmediate(copy);
            return error;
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
        public void HittingAStandingPieceBreaksItAgain()
        {
            Apply(Shoot(Front, Vector3.left), 1, out HitRecord first, out BreakResult broke);
            RaycastHit piece = ShootAPiece();
            GameObject old = piece.collider.gameObject;
            Mesh drawn = old.GetComponent<MeshFilter>().sharedMesh, exact = old.GetComponent<MeshCollider>().sharedMesh;
            Assert.IsTrue(Apply(piece, 4, out HitRecord second, out BreakResult result));

            Assert.AreEqual(1, second.Number);
            Assert.That(second.SlabId, Is.InRange(180, 179 + broke.PieceCount), "A piece, not the old slab");
            Assert.AreNotEqual(first.SlabId, second.SlabId);
            Assert.Greater(result.PieceCount, 1);
            Assert.Less(tower.Live.IndexOf(second.SlabId), 0, "The piece broke");
            Assert.AreEqual(broke.ChunksNow - result.BrokenCount + result.PieceCount - result.FallenCount - result.TooSmallCount, tower.Live.Count);
            Assert.IsTrue(old == null && drawn == null && exact == null, "Its object and both meshes are freed");
            AssertObjectsMatchTheList();
            Assert.AreEqual(2 * PiecesNow(), PieceMeshCount());
        }

        /// <summary>A shot at the first broken but standing piece found around the spot the other shots hit.</summary>
        private RaycastHit ShootAPiece()
        {
            for (float y = 4.1f; y < 6f; y += 0.1f)
                for (float z = -0.7f; z <= 0.7f; z += 0.1f)
                    if (tower.RaycastStanding(new Vector3(10f, y, z), Vector3.left, 8f, out RaycastHit hit) &&
                        hit.collider.GetComponent<ImpactTarget>().SlabId >= 180) return hit;
            Assert.Fail("No standing piece found");
            return default;
        }

        [Test]
        public void ManyHitsOnOneSpotMakeAHoleThroughTheWall()
        {
            // Loose pieces fall away, so each shot past them meets stone further in, until it reaches the hollow inside.
            int hits = 0;
            while (tower.RaycastStanding(Front, Vector3.left, 8.5f, out RaycastHit hit))
            {
                Assert.IsTrue(Apply(hit, 1, out _, out _));
                AssertObjectsMatchTheList();
                Assert.Less(++hits, 200);
            }
            TestContext.WriteLine($"{hits} tier 1 hits go through the wall, {tower.Live.Count} chunks stand");
            Assert.Greater(tower.LastBreak.PieceCount, 0);
            Assert.AreEqual(2 * PiecesNow(), PieceMeshCount(), "No meshes left behind");
        }

        [Test]
        public void PiecesThatBreakBeforeTheyHaveObjectsAreStillShownRight()
        {
            // Four strong hits with no time in between to make objects. Shots must always find the wall.
            for (int n = 0; n < 4; n++)
            {
                // A slab, a leftover of it or its neighbours, another slab further up, and a leftover again.
                RaycastHit hit = n % 2 == 0 ? Shoot(Front + Vector3.up * 3f * n, Vector3.left) : ShootAWaitingLeftover();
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

        /// <summary>A shot at a standing piece that has no object yet, so it meets the old object it comes from.</summary>
        private RaycastHit ShootAWaitingLeftover()
        {
            for (int i = 0; i < 1600; i++)
            {
                RaycastHit hit = Shoot(new Vector3(10f, 2f + i / 16 * 0.12f, -0.75f + i % 16 * 0.1f), Vector3.left);
                int slab = hit.collider.GetComponent<ImpactTarget>().SlabId;
                if (!tower.Live.WasBroken(slab)) continue;
                int piece = tower.Live.IndexOf(tower.Live.PieceAt(slab, hit.point, tower.Fallen));
                if (piece >= 0 && tower.ObjectFor(tower.Live[piece].Id) == null && tower.Live.SizeOf(piece) > 0.6f) return hit;
            }
            Assert.Fail("No waiting leftover found");
            return default;
        }

        /// <summary>Number of piece objects, standing and fallen.</summary>
        private int PiecesNow()
        {
            int count = 0;
            foreach (ImpactTarget t in host.GetComponentsInChildren<ImpactTarget>()) if (t.SlabId >= 180) count++;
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
                else CollectionAssert.AreEqual(ExpectedCorners(record, depth, out _, out _, out _), Corners(tower.Live));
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
        public void SecondHitInTheSameFrameGoesToThePieceAtThatSpot([Values(0.3f, 0.8f)] float above)
        {
            // Both shots are found before either is applied, as when two icicles land in one frame.
            RaycastHit a = Shoot(Front, Vector3.left), b = Shoot(Front + Vector3.up * above, Vector3.left);
            ImpactTarget slab = a.collider.GetComponent<ImpactTarget>();
            Assert.AreSame(slab, b.collider.GetComponent<ImpactTarget>(), "Both on one slab");

            // Both are applied before any piece that fell is let go, as in the game.
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, slab, 1f, 1, a.point, Vector3.left, out _, out _));
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, slab, 1f, 1, b.point, Vector3.left,
                out HitRecord second, out _));
            tower.FinishBuilding();
            float3[] corners = Corners(tower.Live);

            // The same shots, but the second a frame later, must hit the same piece and break the same way.
            spawner.Spawn();
            tower = spawner.Structure;
            log = new HitLog(12345u);
            Apply(Shoot(Front, Vector3.left), 1, out _, out _);
            Apply(Shoot(Front + Vector3.up * above, Vector3.left), 1, out HitRecord later, out _);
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
            while (tower.IsBuilding)
            {
                Assert.AreEqual(0, tower.Bodies.Count, "Nothing moves before every piece has its object");
                for (float y = 3.1f; y < 7f; y += 0.4f)
                    Assert.AreEqual(7f, Shoot(new Vector3(10f, y, 0.25f), Vector3.left).distance, 1e-3f, $"No gap at height {y}");
                int before = tower.WaitingCount;
                tower.ContinueBuilding(++frame);
                if (before > 0) Assert.Less(tower.WaitingCount, before);
                Assert.LessOrEqual(frame - Time.frameCount, waiting + 1);
            }
            Assert.Greater(tower.Bodies.Count, 0);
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
            foreach (Rigidbody body in tower.Bodies)
                foreach (ImpactTarget t in body.GetComponentsInChildren<ImpactTarget>())
                    Assert.Less(tower.Live.IndexOf(t.SlabId), 0, $"Chunk {t.SlabId} fell, so it is out of the list");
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
            var icicles = new IcicleProjectiles(AssetDatabase.LoadAssetAtPath<IcicleSpellData>(icicle), stone, host.transform);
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
                { PieceCount = 133, BrokenCount = 17, ChunksNow = 296, FallenCount = 34, Milliseconds = 24.12, Frames = 4, LongestFrame = 8.34 };
            Assert.AreEqual("Last break: 133 pieces from 17 chunks   (296 in tower)\n   24.1 ms over 4 frames, longest 8.3 ms   34 fell",
                BaselineCaster.DescribeLastBreak(b));
            b.BrokenCount = b.Frames = 1;
            StringAssert.Contains("from 1 chunk ", BaselineCaster.DescribeLastBreak(b));
            StringAssert.Contains("over 1 frame,", BaselineCaster.DescribeLastBreak(b));
        }
    }
}
