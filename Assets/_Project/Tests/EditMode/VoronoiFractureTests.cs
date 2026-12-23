using System;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks breaking the baseline tower's real slabs into pieces (Step 3 slice 3a). Pure geometry,
    /// no scene and no rendering.
    /// </summary>
    public class VoronoiFractureTests
    {
        private NativeList<Chunk> chunks;
        private NativeList<float3> corners;
        private ConvexShape slab;
        private ConvexPieces pieces;
        private ConvexPieces again;

        [SetUp]
        public void SetUp()
        {
            chunks = new NativeList<Chunk>(Allocator.Persistent);
            corners = new NativeList<float3>(Allocator.Persistent);
            slab = new ConvexShape(Allocator.Persistent);
            pieces = new ConvexPieces(Allocator.Persistent);
            again = new ConvexPieces(Allocator.Persistent);
            TowerBuilder.Build(new TowerShape
            {
                Height = 20f,
                OuterWidth = 6f,
                Sides = 12,
                WallThickness = 1f,
                Layers = 10,
                SlabsPerSideEvenLayers = 1,
                SlabsPerSideOddLayers = 2,
            }, chunks, corners);
        }

        [TearDown]
        public void TearDown()
        {
            chunks.Dispose();
            corners.Dispose();
            slab.Dispose();
            pieces.Dispose();
            again.Dispose();
        }

        private void Break(int slabId, int count, uint seed)
        {
            slab.SetFromSlab(corners.AsArray(), chunks[slabId].CornerStart);
            VoronoiFracture.Fracture(slab, count, seed, ref pieces);
        }

        private double SlabVolume(int slabId) => SlabGeometry.Volume(corners.AsArray(), chunks[slabId].CornerStart);

        // ---- The whole tower ----

        [TestCase(1, 1u)]
        [TestCase(2, 2u)]
        [TestCase(8, 0u)]
        [TestCase(8, 1667532479u)]
        [TestCase(8, uint.MaxValue)]
        [TestCase(30, 645339372u)]
        public void EverySlabBreaksIntoClosedConvexPiecesOfTheSameTotalVolume(int count, uint seed)
        {
            for (int s = 0; s < chunks.Length; s++)
            {
                Break(s, count, seed);
                Assert.AreEqual(count, pieces.Count, $"Slab {s}");
                for (int i = 0; i < pieces.Count; i++)
                {
                    Assert.IsNull(PieceChecks.Problem(pieces, i), $"Slab {s} piece {i}");
                    Assert.Greater(PieceChecks.Volume(pieces, i), 0.0, $"Slab {s} piece {i}");
                }
                double expected = SlabVolume(s);
                Assert.AreEqual(expected, PieceChecks.TotalVolume(pieces), expected * 1e-4, $"Slab {s}");
            }
        }

        [TestCase(8, 1u)]
        [TestCase(8, 1667532479u)]
        public void NoTwoPiecesOverlapInAnySlab(int count, uint seed)
        {
            for (int s = 0; s < chunks.Length; s++)
            {
                Break(s, count, seed);
                AssertNoOverlaps($"Slab {s}");
            }
        }

        [Test]
        public void ThirtyPiecesDoNotOverlapForManySeeds()
        {
            for (uint seed = 0; seed < 10; seed++)
            {
                Break(0, 30, seed);
                AssertNoOverlaps($"Seed {seed}");
            }
        }

        private void AssertNoOverlaps(string where)
        {
            for (int a = 0; a < pieces.Count; a++)
                for (int b = a + 1; b < pieces.Count; b++)
                    Assert.IsFalse(PieceChecks.Overlap(pieces, a, b), $"{where}: pieces {a} and {b} overlap");
        }

        [Test]
        public void PiecesStayInsideTheSlab()
        {
            for (uint seed = 0; seed < 50; seed++)
            {
                Break(40, 30, seed);
                foreach (ConvexFace face in slab.Faces.AsArray())
                {
                    double3 onFace = slab.Corners[slab.Loops[face.LoopStart]];
                    foreach (float3 c in pieces.Corners.AsArray())
                        Assert.LessOrEqual(math.dot((double3)face.Normal, c - onFace), PieceChecks.DistanceTolerance);
                }
            }
        }

        [Test]
        public void OutsideSurfaceIsKeptAndEveryCutHasTwoSides()
        {
            Break(0, 1, 5u);
            double outside = PieceChecks.Area(pieces, interior: false);
            Assert.AreEqual(0.0, PieceChecks.Area(pieces, interior: true));

            Break(0, 8, 5u);
            Assert.AreEqual(outside, PieceChecks.Area(pieces, interior: false), outside * 1e-4);
            Assert.Greater(PieceChecks.Area(pieces, interior: true), 1.0, "Cuts make interior faces");

            // Both sides of each cut face each other, so interior faces cancel out in every direction.
            double3 sum = double3.zero;
            foreach (ConvexPiece p in pieces.Pieces.AsArray())
            {
                for (int f = 0; f < p.FaceCount; f++)
                {
                    ConvexFace face = pieces.Faces[p.FaceStart + f];
                    if (!face.Interior) continue;
                    double3 a = pieces.Corners[p.CornerStart + pieces.Loops[face.LoopStart]];
                    for (int k = 1; k + 1 < face.LoopCount; k++)
                    {
                        double3 b = pieces.Corners[p.CornerStart + pieces.Loops[face.LoopStart + k]];
                        double3 c = pieces.Corners[p.CornerStart + pieces.Loops[face.LoopStart + k + 1]];
                        sum += math.cross(b - a, c - a) * 0.5;
                    }
                }
            }
            Assert.Less(math.length(sum), 1e-4);
        }

        // ---- Points ----

        [Test]
        public void EachPieceIsThePartClosestToItsPoint()
        {
            slab.SetFromSlab(corners.AsArray(), 0);
            var points = new NativeList<double3>(Allocator.Persistent);
            try
            {
                VoronoiFracture.ScatterEvenly(slab, 12, 99u, points);
                VoronoiFracture.Fracture(slab, points.AsArray(), ref pieces);
                Assert.AreEqual(12, pieces.Count);
                for (int i = 0; i < pieces.Count; i++)
                {
                    ConvexPiece p = pieces.Pieces[i];
                    for (int c = 0; c < p.CornerCount; c++)
                    {
                        double3 corner = pieces.Corners[p.CornerStart + c];
                        double own = math.distance(corner, points[i]);
                        for (int j = 0; j < points.Length; j++)
                            Assert.LessOrEqual(own, math.distance(corner, points[j]) + PieceChecks.DistanceTolerance,
                                $"Piece {i} corner {c} is closer to point {j}");
                    }
                }
            }
            finally
            {
                points.Dispose();
            }
        }

        [Test]
        public void ScatteredPointsAreInsideTheSlabAndSpreadOut()
        {
            var points = new NativeList<double3>(Allocator.Persistent);
            try
            {
                for (int s = 0; s < chunks.Length; s++)
                {
                    slab.SetFromSlab(corners.AsArray(), chunks[s].CornerStart);
                    VoronoiFracture.ScatterEvenly(slab, 30, (uint)s, points);
                    Assert.AreEqual(30, points.Length);
                    for (int i = 0; i < points.Length; i++)
                    {
                        foreach (ConvexFace face in slab.Faces.AsArray())
                            Assert.Less(math.dot((double3)face.Normal, points[i] - slab.Corners[slab.Loops[face.LoopStart]]),
                                1e-5, $"Slab {s} point {i} is outside");
                        for (int j = 0; j < i; j++)
                            Assert.Greater(math.distance(points[i], points[j]), 0.05, $"Slab {s} points {j} and {i}");
                    }
                }
            }
            finally
            {
                points.Dispose();
            }
        }

        // ---- Repeatable ----

        [Test]
        public void SameSeedGivesBitIdenticalPieces()
        {
            Break(17, 30, 1667532479u);
            VoronoiFracture.Fracture(slab, 30, 1667532479u, ref again);
            AssertSame(true);
        }

        [Test]
        public void DifferentSeedsGiveDifferentPieces()
        {
            Break(17, 8, 1u);
            VoronoiFracture.Fracture(slab, 8, 2u, ref again);
            AssertSame(false);
        }

        private void AssertSame(bool expected)
        {
            bool same = pieces.Count == again.Count && pieces.Corners.Length == again.Corners.Length &&
                        pieces.Loops.Length == again.Loops.Length && pieces.Faces.Length == again.Faces.Length;
            for (int i = 0; same && i < pieces.Corners.Length; i++)
                same = math.all(math.asuint(pieces.Corners[i]) == math.asuint(again.Corners[i]));
            for (int i = 0; same && i < pieces.Loops.Length; i++) same = pieces.Loops[i] == again.Loops[i];
            for (int i = 0; same && i < pieces.Faces.Length; i++)
            {
                ConvexFace a = pieces.Faces[i], b = again.Faces[i];
                same = a.LoopStart == b.LoopStart && a.LoopCount == b.LoopCount && a.Interior == b.Interior &&
                       math.all(math.asuint(a.Normal) == math.asuint(b.Normal));
            }
            Assert.AreEqual(expected, same);
        }

        // ---- Bad input ----

        [Test]
        public void BadInputThrows()
        {
            slab.SetFromSlab(corners.AsArray(), 0);
            Assert.Throws<ArgumentOutOfRangeException>(() => VoronoiFracture.Fracture(slab, 0, 1u, ref pieces));
            Assert.Throws<ArgumentException>(() => BreakAround(new double3(3, 1, 0), new double3(3, 1, 0)));
            Assert.Throws<ArgumentException>(() => BreakAround(new double3(double.NaN, 1, 0)));
            Assert.Throws<ArgumentException>(() => BreakAround());
        }

        private void BreakAround(params double3[] around)
        {
            using var points = new NativeArray<double3>(around, Allocator.Persistent);
            VoronoiFracture.Fracture(slab, points, ref pieces);
        }

        // ---- Checks of the checks ----

        [Test]
        public void ChecksCatchOverlapsHolesAndDents()
        {
            pieces.Clear();
            AddBox(0f, 1f);
            AddBox(new float3(1f, 0f, 0f), new float3(2f, 1f, 1f));
            AddBox(new float3(0.9f, 0f, 0f), new float3(1.9f, 1f, 1f));
            Assert.IsFalse(PieceChecks.Overlap(pieces, 0, 1), "Touching boxes do not overlap");
            Assert.IsTrue(PieceChecks.Overlap(pieces, 0, 2), "Overlapping boxes are caught");

            pieces.Corners[6] = new float3(0.3f, 0.3f, 0.3f);
            Assert.IsNotNull(PieceChecks.Problem(pieces, 0), "A pushed-in corner is caught");

            pieces.Clear();
            AddBox(0f, 1f);
            Assert.IsNull(PieceChecks.Problem(pieces, 0));
            ConvexPiece missingFace = pieces.Pieces[0];
            missingFace.FaceCount--;
            pieces.Pieces[0] = missingFace;
            Assert.IsNotNull(PieceChecks.Problem(pieces, 0), "A missing face is caught");
        }

        private void AddBox(float3 min, float3 max)
        {
            NativeArray<float3> box = PieceChecks.Box(min, max);
            slab.SetFromSlab(box, 0);
            box.Dispose();
            pieces.Add(slab);
        }
    }
}
