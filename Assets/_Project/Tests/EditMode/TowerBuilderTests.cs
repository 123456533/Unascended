using System;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks that TowerBuilder turns the tower shape into the agreed slabs (Step 1, slice 2).
    /// Pure geometry, no scene and no rendering.
    /// </summary>
    public class TowerBuilderTests
    {
        private const string TowerPath = "Assets/_Project/Data/Towers/BaselineTower.asset";

        // Corners may be off by float rounding. Positions are at most about 20 m from the
        // origin, where float rounding is around 0.000002 m, so 0.0001 m is generous.
        private const float DistanceTolerance = 0.0001f;

        // The agreed baseline shape (docs/decisions.md), written out so these geometry tests do
        // not depend on the data file. One test below also builds from the real data file.
        private static TowerShape BaselineShape => new TowerShape
        {
            Height = 20f,
            OuterWidth = 6f,
            Sides = 12,
            WallThickness = 1f,
            Layers = 10,
            SlabsPerSideEvenLayers = 1,
            SlabsPerSideOddLayers = 2,
        };

        private NativeList<Chunk> chunks;
        private NativeList<float3> corners;

        [SetUp]
        public void SetUp()
        {
            chunks = new NativeList<Chunk>(Allocator.Persistent);
            corners = new NativeList<float3>(Allocator.Persistent);
            TowerBuilder.Build(BaselineShape, chunks, corners);
        }

        [TearDown]
        public void TearDown()
        {
            chunks.Dispose();
            corners.Dispose();
        }

        // ---- Count and bookkeeping ----

        [Test]
        public void BuildsOneHundredEightySlabs()
        {
            Assert.AreEqual(180, chunks.Length);
            Assert.AreEqual(180 * SlabGeometry.CornerCount, corners.Length);
        }

        [Test]
        public void RealDataFileBuildsOneHundredEightySlabs()
        {
            var data = AssetDatabase.LoadAssetAtPath<TowerData>(TowerPath);
            Assert.IsNotNull(data, $"Could not load TowerData at {TowerPath}");
            TowerBuilder.Build(TowerShape.FromData(data), chunks, corners);
            Assert.AreEqual(180, chunks.Length);
            Assert.AreEqual(data.TotalSlabCount, chunks.Length, "Builder and TowerData disagree on the count.");
        }

        [Test]
        public void EverySlabIsATopLevelSlabWithItsOwnCorners()
        {
            for (int i = 0; i < chunks.Length; i++)
            {
                Chunk c = chunks[i];
                Assert.AreEqual(i, c.Id, "Ids should follow build order.");
                Assert.AreEqual(Chunk.NoParent, c.ParentId);
                Assert.AreEqual(ChunkLevel.Slab, c.Level);
                Assert.AreEqual(SlabGeometry.CornerCount, c.CornerCount);
                Assert.AreEqual(i * SlabGeometry.CornerCount, c.CornerStart, "Slabs should not share corners.");
            }
        }

        // ---- Shape ----

        [Test]
        public void EverySlabIsConvex()
        {
            var all = corners.AsArray();
            for (int i = 0; i < chunks.Length; i++)
            {
                string problem = ConvexProblem(all, chunks[i].CornerStart);
                Assert.IsNull(problem, $"Slab {i}: {problem}");
            }
        }

        [Test]
        public void SlabVolumesAddUpToWallVolume()
        {
            var all = corners.AsArray();
            double sum = 0;
            for (int i = 0; i < chunks.Length; i++) sum += SlabGeometry.Volume(all, chunks[i].CornerStart);

            // Baseline: 12 x tan(15 deg) x (3^2 - 2^2) x 20 = about 321.54 cubic metres.
            float expected = BaselineShape.WallVolume;
            Assert.AreEqual(321.54, expected, 0.01, "Wall volume formula looks wrong.");
            Assert.AreEqual(expected, sum, expected * 0.0001, "Slabs should fill the wall exactly (within 0.01%).");
        }

        [Test]
        public void NoTwoSlabsOverlap()
        {
            var all = corners.AsArray();
            for (int i = 0; i < chunks.Length; i++)
            {
                for (int j = i + 1; j < chunks.Length; j++)
                {
                    Assert.IsFalse(Overlap(all, chunks[i].CornerStart, chunks[j].CornerStart),
                        $"Slabs {i} and {j} overlap.");
                }
            }
        }

        [Test]
        public void OnlyTheBottomLayerIsAnchored()
        {
            var all = corners.AsArray();
            int anchored = 0;
            for (int i = 0; i < chunks.Length; i++)
            {
                float lowest = float.MaxValue;
                for (int k = 0; k < SlabGeometry.CornerCount; k++)
                    lowest = math.min(lowest, all[chunks[i].CornerStart + k].y);
                bool onFloor = math.abs(lowest) < DistanceTolerance;
                Assert.AreEqual(onFloor, chunks[i].Anchored, $"Slab {i} (lowest point y = {lowest}).");
                if (chunks[i].Anchored) anchored++;
            }
            Assert.AreEqual(12, anchored, "Layer 0 has 12 slabs.");
        }

        [Test]
        public void TowerSpansTheAgreedSize()
        {
            float minY = float.MaxValue, maxY = float.MinValue, maxFlat = 0f;
            for (int i = 0; i < corners.Length; i++)
            {
                minY = math.min(minY, corners[i].y);
                maxY = math.max(maxY, corners[i].y);
                maxFlat = math.max(maxFlat, corners[i].x);   // side 0 faces +X
            }
            Assert.AreEqual(0f, minY, DistanceTolerance);
            Assert.AreEqual(20f, maxY, DistanceTolerance);
            Assert.AreEqual(3f, maxFlat, DistanceTolerance, "Outer flat face should be 3 m from the centre (6 m wide).");
        }

        // ---- Determinism ----

        [Test]
        public void SameShapeGivesTheSameResultTwice()
        {
            using var chunks2 = new NativeList<Chunk>(Allocator.Persistent);
            using var corners2 = new NativeList<float3>(Allocator.Persistent);
            TowerBuilder.Build(BaselineShape, chunks2, corners2);

            Assert.AreEqual(chunks.Length, chunks2.Length);
            Assert.AreEqual(corners.Length, corners2.Length);
            for (int i = 0; i < chunks.Length; i++)
            {
                Chunk a = chunks[i], b = chunks2[i];
                Assert.IsTrue(a.Id == b.Id && a.ParentId == b.ParentId && a.Level == b.Level &&
                              a.Anchored == b.Anchored && a.CornerStart == b.CornerStart &&
                              a.CornerCount == b.CornerCount, $"Chunk {i} differs.");
            }
            // Exact bit-for-bit match, not "close enough".
            for (int i = 0; i < corners.Length; i++)
                Assert.IsTrue(math.all(corners[i] == corners2[i]), $"Corner {i} differs.");
        }

        [Test]
        public void BuildingAgainReplacesTheOldContents()
        {
            TowerBuilder.Build(BaselineShape, chunks, corners);
            Assert.AreEqual(180, chunks.Length);
        }

        [Test]
        public void ImpossibleShapeThrows()
        {
            TowerShape tooThick = BaselineShape;
            tooThick.WallThickness = 3f;   // half of 6 m: no hollow left
            Assert.Throws<ArgumentException>(() => TowerBuilder.Build(tooThick, chunks, corners));
        }

        // ---- Checks of the checks: prove the helpers catch real problems ----

        [Test]
        public void ConvexCheckCatchesADentedSlab()
        {
            var box = Box(0f, 0f, 0f, 2f, 2f, 2f);
            try
            {
                Assert.IsNull(ConvexProblem(box, 0), "A plain box should pass.");
                // Corner 6 sits at (0, 2, 2). Push it partway toward the centre (1, 1, 1).
                box[6] = new float3(0.5f, 1.5f, 1.5f);
                Assert.IsNotNull(ConvexProblem(box, 0), "A dented box should fail.");
            }
            finally
            {
                box.Dispose();
            }
        }

        [Test]
        public void OverlapCheckTellsTouchingFromOverlapping()
        {
            using var a = Box(0f, 0f, 0f, 2f, 2f, 2f);
            using var touching = Box(2f, 0f, 0f, 4f, 2f, 2f);
            using var overlapping = Box(1.5f, 0.5f, 0.5f, 3f, 3f, 3f);
            using var both = Concat(a, touching, overlapping);
            Assert.IsFalse(Overlap(both, 0, 8), "Boxes sharing a face do not overlap.");
            Assert.IsTrue(Overlap(both, 0, 16), "Boxes that cut into each other overlap.");
        }

        // ---- Helpers ----

        /// <summary>
        /// Returns null if the slab at <paramref name="start"/> is convex, else a description of
        /// the problem. Convex means: every face is flat, and every corner lies on or behind
        /// every face (seen from outside).
        /// </summary>
        private static string ConvexProblem(NativeArray<float3> all, int start)
        {
            float3 centre = SlabGeometry.Centre(all, start);
            for (int f = 0; f < SlabGeometry.FaceCount; f++)
            {
                int4 q = SlabGeometry.Face(f);
                float3 a = all[start + q.x], b = all[start + q.y], d = all[start + q.w];
                float3 normal = math.cross(b - a, d - a);
                if (math.length(normal) < 1e-6f) return $"face {f} has no area";
                normal = math.normalize(normal);
                if (math.dot(normal, centre - a) > 0f) normal = -normal;   // point outward

                if (math.dot(normal, centre - a) > -DistanceTolerance) return $"face {f}: slab has no thickness";
                for (int k = 0; k < 4; k++)
                {
                    float off = math.dot(normal, all[start + q[k]] - a);
                    if (math.abs(off) > DistanceTolerance) return $"face {f} is not flat (corner {q[k]} off by {off} m)";
                }
                for (int k = 0; k < SlabGeometry.CornerCount; k++)
                {
                    float off = math.dot(normal, all[start + k] - a);
                    if (off > DistanceTolerance) return $"corner {k} sticks out past face {f} by {off} m";
                }
            }
            return null;
        }

        /// <summary>
        /// True if two convex slabs share some volume. Sharing only a face, edge or point does
        /// not count. Uses the separating-axis test: two convex shapes do not overlap exactly
        /// when some direction exists along which their shadows do not overlap. For flat-faced
        /// shapes it is enough to try each face direction and each cross of two edge directions.
        /// </summary>
        private static bool Overlap(NativeArray<float3> all, int startA, int startB)
        {
            // Quick reject on bounding boxes.
            MinMax(all, startA, out float3 minA, out float3 maxA);
            MinMax(all, startB, out float3 minB, out float3 maxB);
            if (math.any(math.min(maxA, maxB) - math.max(minA, minB) <= DistanceTolerance)) return false;

            for (int f = 0; f < SlabGeometry.FaceCount; f++)
            {
                if (Separates(all, startA, startB, FaceNormal(all, startA, f))) return false;
                if (Separates(all, startA, startB, FaceNormal(all, startB, f))) return false;
            }
            for (int i = 0; i < SlabGeometry.EdgeCount; i++)
            {
                for (int j = 0; j < SlabGeometry.EdgeCount; j++)
                {
                    float3 axis = math.cross(EdgeDir(all, startA, i), EdgeDir(all, startB, j));
                    if (math.length(axis) < 1e-6f) continue;   // parallel edges
                    if (Separates(all, startA, startB, math.normalize(axis))) return false;
                }
            }
            return true;
        }

        private static bool Separates(NativeArray<float3> all, int startA, int startB, float3 axis)
        {
            Project(all, startA, axis, out float loA, out float hiA);
            Project(all, startB, axis, out float loB, out float hiB);
            return math.min(hiA, hiB) - math.max(loA, loB) <= DistanceTolerance;
        }

        private static void Project(NativeArray<float3> all, int start, float3 axis, out float lo, out float hi)
        {
            lo = float.MaxValue;
            hi = float.MinValue;
            for (int k = 0; k < SlabGeometry.CornerCount; k++)
            {
                float p = math.dot(all[start + k], axis);
                lo = math.min(lo, p);
                hi = math.max(hi, p);
            }
        }

        private static float3 FaceNormal(NativeArray<float3> all, int start, int face)
        {
            int4 q = SlabGeometry.Face(face);
            float3 a = all[start + q.x];
            return math.normalize(math.cross(all[start + q.y] - a, all[start + q.w] - a));
        }

        private static float3 EdgeDir(NativeArray<float3> all, int start, int edge)
        {
            int2 e = SlabGeometry.Edge(edge);
            return all[start + e.y] - all[start + e.x];
        }

        private static void MinMax(NativeArray<float3> all, int start, out float3 min, out float3 max)
        {
            min = new float3(float.MaxValue);
            max = new float3(float.MinValue);
            for (int k = 0; k < SlabGeometry.CornerCount; k++)
            {
                min = math.min(min, all[start + k]);
                max = math.max(max, all[start + k]);
            }
        }

        /// <summary>An axis-aligned box in slab corner order.</summary>
        private static NativeArray<float3> Box(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            var c = new NativeArray<float3>(8, Allocator.Persistent);
            for (int level = 0; level < 2; level++)
            {
                float y = level == 0 ? y0 : y1;
                c[level * 4 + 0] = new float3(x1, y, z0);
                c[level * 4 + 1] = new float3(x1, y, z1);
                c[level * 4 + 2] = new float3(x0, y, z1);
                c[level * 4 + 3] = new float3(x0, y, z0);
            }
            return c;
        }

        private static NativeArray<float3> Concat(NativeArray<float3> a, NativeArray<float3> b, NativeArray<float3> c)
        {
            var all = new NativeArray<float3>(a.Length + b.Length + c.Length, Allocator.Persistent);
            NativeArray<float3>.Copy(a, 0, all, 0, a.Length);
            NativeArray<float3>.Copy(b, 0, all, a.Length, b.Length);
            NativeArray<float3>.Copy(c, 0, all, a.Length + b.Length, c.Length);
            return all;
        }
    }
}
