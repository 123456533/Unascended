using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks joining the parts of one piece across seams (Step 3 slice 3d2): on a few boxes where the right
    /// answer is known, and on real hits on the baseline tower. No scene and no rendering.
    /// </summary>
    public class SeamJoinerTests
    {
        private static readonly FractureAmounts[] Amounts =
        {
            new FractureAmounts(0.4f, 6, 2),
            new FractureAmounts(0.8f, 8, 2),
            new FractureAmounts(1.5f, 16, 1),
            new FractureAmounts(2.5f, 30, 1),
        };

        private ConvexPieces shapes, parts, joined;
        private NativeList<double3> points;
        private NativeList<int> counts, partPoints, pieceOfPart;

        [SetUp]
        public void SetUp()
        {
            shapes = new ConvexPieces(Allocator.Persistent);
            parts = new ConvexPieces(Allocator.Persistent);
            joined = new ConvexPieces(Allocator.Persistent);
            points = new NativeList<double3>(Allocator.Persistent);
            counts = new NativeList<int>(Allocator.Persistent);
            partPoints = new NativeList<int>(Allocator.Persistent);
            pieceOfPart = new NativeList<int>(Allocator.Persistent);
        }

        [TearDown]
        public void TearDown()
        {
            shapes.Dispose();
            parts.Dispose();
            joined.Dispose();
            points.Dispose();
            counts.Dispose();
            partPoints.Dispose();
            pieceOfPart.Dispose();
        }

        private void AddBox(float3 min, float3 max)
        {
            NativeArray<float3> corners = PieceChecks.Box(min, max);
            var shape = new ConvexShape(Allocator.Temp);
            shape.SetFromSlab(corners, 0);
            shapes.Add(shape);
            shape.Dispose();
            corners.Dispose();
        }

        private void CutAndJoin()
        {
            SpreadFracture.Cut(shapes, points.AsArray(), ref parts, counts, partPoints);
            SeamJoiner.Join(parts, partPoints.AsArray(), points.AsArray(), ref joined, pieceOfPart);
        }

        /// <summary>Cuts the whole tower like a real hit does: a different slab, spot and seed for each number.</summary>
        private void HitTower(int n, int depth)
        {
            var slabs = new NativeList<Chunk>(Allocator.Temp);
            var corners = new NativeList<float3>(Allocator.Temp);
            var shape = new ConvexShape(Allocator.Temp);
            TowerBuilder.Build(new TowerShape
            {
                Height = 20f, OuterWidth = 6f, Sides = 12, WallThickness = 1f, Layers = 10,
                SlabsPerSideEvenLayers = 1, SlabsPerSideOddLayers = 2,
            }, slabs, corners);

            int hitSlab = n * 37 % 180, c = slabs[hitSlab].CornerStart, hitShape = -1;
            float along = 0.05f + n * 0.31f % 0.9f, up = 0.05f + n * 0.17f % 0.9f;
            float3 hit = math.lerp(math.lerp(corners[c], corners[c + 1], along), math.lerp(corners[c + 4], corners[c + 5], along), up);

            shapes.Clear();
            var one = new ConvexPieces(Allocator.Temp);
            for (int s = 0; s < slabs.Length; s++)
            {
                shape.SetFromSlab(corners.AsArray(), slabs[s].CornerStart);
                one.Clear();
                one.Add(shape);
                if (math.distance(SpreadFracture.ClosestPoint(one, 0, hit), hit) >= Amounts[depth - 1].reach - 0.05f) continue;
                if (s == hitSlab) hitShape = shapes.Count;
                shapes.Add(shape);
            }
            SpreadFracture.Scatter(shapes, hitShape, hit, Amounts[depth - 1], HitSeed.For(12345u, n), points);
            one.Dispose();
            shape.Dispose();
            corners.Dispose();
            slabs.Dispose();
        }

        // ---- Boxes with known answers ----

        [Test]
        public void TwoBlocksWithOnePointBecomeOneBlock()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 1f, 1f));
            AddBox(new float3(1f, 0f, 0f), new float3(3f, 1f, 1f));
            points.Add(new double3(0.5, 0.5, 0.5));
            CutAndJoin();

            Assert.AreEqual(2, parts.Count);
            Assert.AreEqual(1, joined.Count);
            Assert.IsNull(PieceChecks.Problem(joined, 0));
            Assert.AreEqual(8, joined.Corners.Length, "No corners are left at the seam");
            Assert.AreEqual(6, joined.Faces.Length);
            Assert.AreEqual(3.0, PieceChecks.Volume(joined, 0), 1e-6);
            Assert.AreEqual(0.0, PieceChecks.Area(joined, true), "All of it is original surface");
        }

        [Test]
        public void ACrackAcrossTheSeamStaysACrack()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 1f, 1f));
            AddBox(new float3(1f, 0f, 0f), new float3(2f, 1f, 1f));
            points.Add(new double3(1.0, 0.2, 0.5));   // the crack between them is level, at height 0.5
            points.Add(new double3(1.0, 0.8, 0.5));
            CutAndJoin();

            Assert.AreEqual(4, parts.Count);
            Assert.AreEqual(2, joined.Count);
            Assert.AreEqual(4.0, PieceChecks.Area(joined, true), 1e-6, "Both sides of the crack, 2 m2 each");
            for (int i = 0; i < 2; i++) Assert.AreEqual(1.0, PieceChecks.Volume(joined, i), 1e-6);
            CollectionAssert.AreEqual(new[] { 0, 1, 0, 1 }, pieceOfPart.AsArray().ToArray());
        }

        [Test]
        public void HalvesJoinFirstAndThenTheBlockUnderThem()
        {
            // Like the tower's brickwork. No half fits the lower block alone.
            AddBox(new float3(0f, 0f, 0f), new float3(2f, 1f, 1f));
            AddBox(new float3(0f, 1f, 0f), new float3(1f, 2f, 1f));
            AddBox(new float3(1f, 1f, 0f), new float3(2f, 2f, 1f));
            points.Add(new double3(1.0, 1.0, 0.5));
            CutAndJoin();
            Assert.AreEqual(1, joined.Count);
            Assert.AreEqual(8, joined.Corners.Length);
            Assert.AreEqual(4.0, PieceChecks.Volume(joined, 0), 1e-6);
        }

        [Test]
        public void ShapesWithADentAGapOrOnlyAnEdgeInCommonAreNotJoined()
        {
            points.Add(new double3(1.0, 1.0, 0.5));
            // An L: one half is missing.
            AddBox(new float3(0f, 0f, 0f), new float3(2f, 1f, 1f));
            AddBox(new float3(0f, 1f, 0f), new float3(1f, 2f, 1f));
            CutAndJoin();
            Assert.AreEqual(2, joined.Count, "L shape");

            shapes.Clear();   // a tiny dent, 1 mm
            AddBox(new float3(0f, 0f, 0f), new float3(2f, 1f, 1f));
            AddBox(new float3(0f, 1f, 0f), new float3(1.999f, 2f, 1f));
            CutAndJoin();
            Assert.AreEqual(2, joined.Count, "1 mm step");

            shapes.Clear();
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 1f, 1f));
            AddBox(new float3(1.001f, 0f, 0f), new float3(2f, 1f, 1f));
            CutAndJoin();
            Assert.AreEqual(2, joined.Count, "1 mm gap");

            shapes.Clear();
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 1f, 1f));
            AddBox(new float3(1f, 1f, 0f), new float3(2f, 2f, 1f));
            CutAndJoin();
            Assert.AreEqual(2, joined.Count, "Only an edge in common");
        }

        [Test]
        public void OldCracksStayCracksAndSeamsBesideThemStillJoin()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 1f, 1f));
            AddBox(new float3(1f, 0f, 0f), new float3(2f, 1f, 1f));
            points.Add(new double3(1.0, 0.5, 0.5));
            // The top of both blocks was made by an earlier hit: they still join, and the top is still a crack.
            MarkAsCrack(new float3(0f, 1f, 0f));
            CutAndJoin();
            Assert.AreEqual(1, joined.Count);
            Assert.AreEqual(8, joined.Corners.Length);
            Assert.AreEqual(2.0, PieceChecks.Area(joined, true), 1e-6);

            // Now an earlier hit also cracked them apart from each other.
            MarkAsCrack(new float3(1f, 0f, 0f));
            MarkAsCrack(new float3(-1f, 0f, 0f));
            CutAndJoin();
            Assert.AreEqual(2, joined.Count);
        }

        private void MarkAsCrack(float3 direction)
        {
            for (int f = 0; f < shapes.Faces.Length; f++)
            {
                ConvexFace face = shapes.Faces[f];
                if (math.dot(face.Normal, direction) > 0.99f) face.Interior = true;
                shapes.Faces[f] = face;
            }
        }

        [Test]
        public void PartsMarkedMinusOneAreLeftOutAndWrongInputThrows()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 1f, 1f));
            AddBox(new float3(1f, 0f, 0f), new float3(2f, 1f, 1f));
            points.Add(new double3(0.5, 0.5, 0.5));
            CutAndJoin();
            partPoints[0] = -1;
            SeamJoiner.Join(parts, partPoints.AsArray(), points.AsArray(), ref joined, pieceOfPart);
            Assert.AreEqual(1, joined.Count);
            Assert.AreEqual(1.0, PieceChecks.Volume(joined, 0), 1e-6);
            CollectionAssert.AreEqual(new[] { -1, 0 }, pieceOfPart.AsArray().ToArray());

            partPoints.Add(0);
            Assert.Throws<ArgumentException>(() =>
                SeamJoiner.Join(parts, partPoints.AsArray(), points.AsArray(), ref joined, pieceOfPart));
        }

        // ---- The tower ----

        [Test]
        public void JoinedPiecesAreGoodSolidsAndKeepTheVolumeOfTheirParts([Values(1, 2, 3, 4)] int depth)
        {
            int before = 0, after = 0, most = 0, thinBefore = 0, thinAfter = 0;
            double milliseconds = 0.0, worst = 0.0;
            for (int n = 0; n < 60; n++)
            {
                HitTower(n, depth);
                SpreadFracture.Cut(shapes, points.AsArray(), ref parts, counts, partPoints);
                long start = Stopwatch.GetTimestamp();
                SeamJoiner.Join(parts, partPoints.AsArray(), points.AsArray(), ref joined, pieceOfPart);
                milliseconds += (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;

                before += parts.Count;
                after += joined.Count;
                most = math.max(most, joined.Count);
                var volumes = new double[joined.Count];
                for (int i = 0; i < parts.Count; i++)
                {
                    int piece = pieceOfPart[i];
                    volumes[piece] += PieceChecks.Volume(parts, i);
                    if (PieceChecks.Thickness(parts, i) < 0.05) thinBefore++;

                    // The piece holds every corner of its parts.
                    ConvexPiece info = parts.Pieces[i];
                    for (int c = 0; c < info.CornerCount; c++)
                        Assert.Less(SpreadFracture.Outside(joined, piece, parts.Corners[info.CornerStart + c]), 2e-5, $"Hit {n} part {i}");
                }
                for (int i = 0; i < joined.Count; i++)
                {
                    Assert.IsNull(PieceChecks.Problem(joined, i), $"Hit {n} piece {i}");
                    double difference = math.abs(PieceChecks.Volume(joined, i) - volumes[i]);
                    worst = math.max(worst, difference);
                    Assert.Less(difference, 5e-5, $"Hit {n} piece {i}");
                    if (PieceChecks.Thickness(joined, i) < 0.05) thinAfter++;
                }
            }
            TestContext.WriteLine($"Depth {depth}: {before / 60.0:0.0} parts become {after / 60.0:0.0} pieces (most {most}), " +
                                  $"joining took {milliseconds / 60:0.00} ms; under 5 cm thick: {thinBefore / 60.0:0.0} before, " +
                                  $"{thinAfter / 60.0:0.0} after; worst volume difference {worst * 1e6:0.000} cm3");
            Assert.Less(after, before * 0.75);
        }

        [Test]
        public void NothingThatCouldBeJoinedIsLeftApart([Values(2, 4)] int depth)
        {
            // Not worked out with planes like the real code: take many spots in two pieces with the same crack
            // point. If the halfway spot between any two is outside both, together they have a dent (or a gap).
            var random = new HitRandom(3u);
            int apart = 0;
            for (int n = 0; n < 30; n++)
            {
                HitTower(n, depth);
                CutAndJoin();
                var pointOf = new int[joined.Count];
                for (int i = 0; i < parts.Count; i++) pointOf[pieceOfPart[i]] = partPoints[i];
                for (int a = 0; a < joined.Count; a++)
                {
                    for (int b = a + 1; b < joined.Count; b++)
                    {
                        if (pointOf[a] != pointOf[b]) continue;
                        apart++;
                        Assert.IsTrue(HasDent(a, b, ref random), $"Hit {n}: pieces {a} and {b} could be one");
                    }
                }
            }
            TestContext.WriteLine($"Depth {depth}: {apart / 30.0:0.0} pairs per hit stay apart");
        }

        private bool HasDent(int a, int b, ref HitRandom random)
        {
            // Every pair of corners first: a dent shows between corners. Then spots on the line between them.
            ConvexPiece ia = joined.Pieces[a], ib = joined.Pieces[b];
            for (int x = 0; x < ia.CornerCount; x++)
            {
                for (int y = 0; y < ib.CornerCount; y++)
                {
                    double3 from = joined.Corners[ia.CornerStart + x], to = joined.Corners[ib.CornerStart + y];
                    for (int t = 0; t < 40; t++)
                    {
                        double3 p = math.lerp(from, to, random.NextDouble());
                        if (SpreadFracture.Outside(joined, a, p) > 1e-6 && SpreadFracture.Outside(joined, b, p) > 1e-6) return true;
                    }
                }
            }
            return false;
        }

        [Test]
        public void SameInputGivesTheSamePiecesToTheLastBit()
        {
            HitTower(5, 4);
            CutAndJoin();
            float3[] first = joined.Corners.AsArray().ToArray();
            CutAndJoin();
            CollectionAssert.AreEqual(first, joined.Corners.AsArray().ToArray());
        }
    }
}
