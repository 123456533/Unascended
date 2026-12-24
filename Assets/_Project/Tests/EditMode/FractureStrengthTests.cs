using System;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks that stronger hits break more (Step 3 slice 3c): the depth rule, the real data file, and
    /// pieces that get smaller near the impact, on the real tower's slabs one at a time (SpreadFractureTests
    /// covers several at once). No scene and no rendering.
    /// </summary>
    public class FractureStrengthTests
    {
        private const string DataPath = "Assets/_Project/Data/Fracture/BaselineFracture.asset";

        private FractureData data;
        private NativeList<Chunk> slabs;
        private NativeList<float3> corners;
        private NativeList<double3> points;
        private ConvexShape slab;
        private ConvexPieces pieces;
        private ConvexPieces alone;   // the one slab, as the list of shapes to cut
        private NativeList<int> counts, piecePoints;

        [SetUp]
        public void SetUp()
        {
            data = AssetDatabase.LoadAssetAtPath<FractureData>(DataPath);
            Assert.IsNotNull(data, DataPath);
            slabs = new NativeList<Chunk>(Allocator.Persistent);
            corners = new NativeList<float3>(Allocator.Persistent);
            points = new NativeList<double3>(Allocator.Persistent);
            slab = new ConvexShape(Allocator.Persistent);
            pieces = new ConvexPieces(Allocator.Persistent);
            alone = new ConvexPieces(Allocator.Persistent);
            counts = new NativeList<int>(Allocator.Persistent);
            piecePoints = new NativeList<int>(Allocator.Persistent);
            TowerBuilder.Build(new TowerShape
            {
                Height = 20f,
                OuterWidth = 6f,
                Sides = 12,
                WallThickness = 1f,
                Layers = 10,
                SlabsPerSideEvenLayers = 1,
                SlabsPerSideOddLayers = 2,
            }, slabs, corners);
        }

        [TearDown]
        public void TearDown()
        {
            slabs.Dispose();
            corners.Dispose();
            points.Dispose();
            slab.Dispose();
            pieces.Dispose();
            alone.Dispose();
            counts.Dispose();
            piecePoints.Dispose();
        }

        private void Fracture(double3 hit, in FractureAmounts amounts, uint seed)
        {
            SpreadFracture.Scatter(alone, 0, hit, amounts, seed, points);
            SpreadFracture.Cut(alone, points.AsArray(), ref pieces, counts, piecePoints);
        }

        /// <summary>Loads a slab and returns a spot on its outer face. (0.5, 0.5) is the middle, (0, 0) a corner.</summary>
        private double3 OuterFace(int slabId, double along, double up)
        {
            int c = slabs[slabId].CornerStart;
            slab.SetFromSlab(corners.AsArray(), c);
            alone.Clear();
            alone.Add(slab);
            return math.lerp(math.lerp((double3)corners[c], corners[c + 1], along),
                math.lerp((double3)corners[c + 4], corners[c + 5], along), up);
        }

        // ---- The rule and the data ----

        [TestCase(1, 1, 1)]
        [TestCase(4, 1, 4)]
        [TestCase(2, 2, 1)]
        [TestCase(4, 3, 2)]
        [TestCase(1, 2, 0)]
        [TestCase(1, 4, 0)]
        public void DepthIsTierMinusHardnessPlusOneAndNeverNegative(int tier, int hardness, int expected)
        {
            Assert.AreEqual(expected, FractureData.DepthFor(tier, hardness, false));
            Assert.AreEqual(0, FractureData.DepthFor(tier, hardness, true), "Indestructible never breaks");
        }

        [TestCase(1, 0.4f, 6, 2)]
        [TestCase(2, 0.8f, 8, 2)]
        [TestCase(3, 1.5f, 16, 1)]
        [TestCase(4, 2.5f, 30, 1)]
        [TestCase(5, 2.5f, 30, 1)]   // deeper than the list: the last entry
        public void DataFileHasTheAgreedAmounts(int depth, float reach, int near, int large)
        {
            // Owner decisions 2026-12-23 (docs/decisions.md), placeholders to tune.
            FractureAmounts a = data.AmountsFor(depth);
            Assert.AreEqual(reach, a.reach);
            Assert.AreEqual(near, a.nearPieces);
            Assert.AreEqual(large, a.largePieces);
            Assert.AreEqual(0.98f, data.PieceDrawnScale);
            Assert.AreEqual(0.05f, data.GrazeDepth);
            Assert.AreEqual(8f, data.BuildMillisecondsPerFrame);
            Assert.AreEqual(20, data.MostBodiesInBusyFrame);
        }

        // ---- Points ----

        [Test]
        public void NearPointsAreWithinReachLargeOnesOutsideAndAllInTheSlab([Values(1, 2, 3, 4)] int depth)
        {
            FractureAmounts a = data.AmountsFor(depth);
            for (int s = 0; s < 180; s++)
            {
                double3 hit = OuterFace(s, s % 3 * 0.5, s % 5 * 0.25);   // corners, edges and middles
                SpreadFracture.Scatter(alone, 0, hit, a, (uint)s, points);
                Assert.That(points.Length, Is.InRange(a.nearPieces, a.nearPieces + a.largePieces));
                for (int i = 0; i < points.Length; i++)
                {
                    double d = math.distance(points[i], hit);
                    if (i < a.nearPieces) Assert.LessOrEqual(d, a.reach + 1e-5, $"Slab {s} point {i}");
                    else Assert.Greater(d, a.reach - 1e-5, $"Slab {s} point {i}");
                    foreach (ConvexFace face in slab.Faces.AsArray())
                        Assert.Less(math.dot((double3)face.Normal, points[i] - slab.Corners[slab.Loops[face.LoopStart]]),
                            1e-5, $"Slab {s} point {i} is outside");
                }
            }
        }

        // ---- Pieces ----

        [Test]
        public void EverySlabBreaksIntoGoodPiecesOfTheSameVolume([Values(1, 2, 3, 4)] int depth)
        {
            FractureAmounts a = data.AmountsFor(depth);
            for (int s = 0; s < 180; s++)
            {
                double3 hit = OuterFace(s, s % 3 * 0.5, s % 5 * 0.25);
                Fracture(hit, a, HitSeed.For(12345u, s));
                Assert.That(pieces.Count, Is.InRange(a.nearPieces, a.nearPieces + a.largePieces), $"Slab {s}");
                for (int i = 0; i < pieces.Count; i++) Assert.IsNull(PieceChecks.Problem(pieces, i), $"Slab {s} piece {i}");
                double expected = SlabGeometry.Volume(corners.AsArray(), slabs[s].CornerStart);
                Assert.AreEqual(expected, PieceChecks.TotalVolume(pieces), expected * 1e-4, $"Slab {s}");
            }
        }

        [Test]
        public void PiecesGetSmallerNearTheHit([Values(1, 2, 3, 4)] int depth)
        {
            // Over 100 hits: the nearer half of the pieces must be clearly smaller than the further half.
            double nearSum = 0.0, farSum = 0.0, sizeSum = 0.0, shardVolume = 0.0, shardReach = 0.0;
            int near = data.AmountsFor(depth).nearPieces;
            int tiny = 0, total = 0;
            for (uint seed = 0; seed < 100; seed++)
            {
                double3 hit = OuterFace(24, 0.5, 0.5);
                Fracture(hit, data.AmountsFor(depth), seed);
                int n = pieces.Count;
                var distance = new double[n];
                var volume = new double[n];
                for (int i = 0; i < n; i++)
                {
                    ConvexPiece p = pieces.Pieces[i];
                    float3 lo = float.MaxValue, hi = float.MinValue, sum = 0f;
                    double furthest = 0.0;
                    for (int c = 0; c < p.CornerCount; c++)
                    {
                        float3 corner = pieces.Corners[p.CornerStart + c];
                        lo = math.min(lo, corner);
                        hi = math.max(hi, corner);
                        sum += corner;
                        furthest = math.max(furthest, math.distance(corner, hit));
                    }
                    distance[i] = math.distance(sum / p.CornerCount, hit);
                    volume[i] = PieceChecks.Volume(pieces, i);
                    if (i < near)   // pieces come out in the order of the points, near ones first
                    {
                        shardVolume += volume[i] / near / 100;
                        shardReach += furthest / near / 100;
                    }
                    float size = math.cmax(hi - lo);
                    sizeSum += size;
                    if (size < 0.25f) tiny++;
                    total++;
                }
                Array.Sort(distance, volume);
                for (int i = 0; i < n / 2; i++) nearSum += volume[i] / (n / 2);
                for (int i = n / 2; i < n; i++) farSum += volume[i] / (n - n / 2);
            }
            TestContext.WriteLine($"Depth {depth}: near {nearSum / 100:0.0000} m3, far {farSum / 100:0.0000} m3, " +
                                  $"average size {sizeSum / total:0.00} m, {tiny} of {total} pieces under 0.25 m, " +
                                  $"near pieces {shardVolume:0.0000} m3 reaching {shardReach:0.00} m");
            Assert.Less(nearSum * 2.0, farSum);
        }

        [Test]
        public void SameSeedIsBitIdenticalAndSeedAndHitBothMatter()
        {
            float3[] first = Corners(0.5, 7u);
            CollectionAssert.AreEqual(first, Corners(0.5, 7u));
            CollectionAssert.AreNotEqual(first, Corners(0.5, 8u));
            CollectionAssert.AreNotEqual(first, Corners(0.2, 7u));
        }

        private float3[] Corners(double along, uint seed)
        {
            double3 hit = OuterFace(24, along, 0.5);
            Fracture(hit, data.AmountsFor(4), seed);
            return pieces.Corners.AsArray().ToArray();
        }

        [Test]
        public void HitSlightlyOutsideTheSlabStillWorks()
        {
            // Colliders can be a few millimetres off.
            double3 hit = OuterFace(24, 0.0, 0.0);
            double3 outside = hit + math.normalize(hit - slab.Centre()) * 0.01;
            Fracture(outside, data.AmountsFor(4), 3u);
            Assert.That(pieces.Count, Is.InRange(30, 31));
        }

        [Test]
        public void BadInputThrows()
        {
            double3 hit = OuterFace(24, 0.5, 0.5);
            Assert.Throws<ArgumentException>(() => Scatter(hit, new FractureAmounts(0f, 6, 3)));
            Assert.Throws<ArgumentException>(() => Scatter(hit, new FractureAmounts(float.NaN, 6, 3)));
            Assert.Throws<ArgumentException>(() => Scatter(hit, new FractureAmounts(1f, 0, 3)));
            Assert.Throws<ArgumentException>(() => Scatter(hit, new FractureAmounts(1f, 6, -1)));
            Assert.Throws<ArgumentException>(() => Scatter(double.NaN, new FractureAmounts(1f, 6, 3)));
            Assert.Throws<ArgumentOutOfRangeException>(() => data.AmountsFor(0));
        }

        private void Scatter(double3 hit, FractureAmounts amounts) =>
            SpreadFracture.Scatter(alone, 0, hit, amounts, 1u, points);
    }
}
