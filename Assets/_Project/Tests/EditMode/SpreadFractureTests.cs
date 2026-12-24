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
    /// Checks breaking that spreads to neighbouring slabs (Step 3 slice 3d1) on the baseline tower: which
    /// slabs break, that cracks meet at the seams, and that the pieces still fill the stone exactly. The
    /// checks look at the finished pieces. No scene and no rendering.
    /// </summary>
    public class SpreadFractureTests
    {
        private const float Graze = 0.05f;

        /// <summary>Too big for any piece, so only whole slabs break. Pieces: RepeatBreakTests.</summary>
        private const float PiecesStay = float.PositiveInfinity;

        // Owner decisions 2026-12-23: reach and small pieces per hit. Large ones: "1 or 2" per slab.
        private static readonly FractureAmounts[] Amounts =
        {
            new FractureAmounts(0.4f, 6, 2),
            new FractureAmounts(0.8f, 8, 2),
            new FractureAmounts(1.5f, 16, 1),
            new FractureAmounts(2.5f, 30, 1),
        };

        private NativeList<Chunk> slabs;
        private NativeList<float3> corners;
        private NativeList<int> broken;
        private ConvexPieces whole;
        private LiveChunks live;

        [SetUp]
        public void SetUp()
        {
            slabs = new NativeList<Chunk>(Allocator.Persistent);
            corners = new NativeList<float3>(Allocator.Persistent);
            broken = new NativeList<int>(Allocator.Persistent);
            whole = new ConvexPieces(Allocator.Persistent);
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
            var shape = new ConvexShape(Allocator.Temp);
            for (int i = 0; i < slabs.Length; i++)
            {
                shape.SetFromSlab(corners.AsArray(), slabs[i].CornerStart);
                whole.Add(shape);
            }
            shape.Dispose();
            Restore();
        }

        [TearDown]
        public void TearDown()
        {
            slabs.Dispose();
            corners.Dispose();
            broken.Dispose();
            whole.Dispose();
            live.Dispose();
        }

        private void Restore()
        {
            live?.Dispose();
            live = new LiveChunks();
            for (int i = 0; i < slabs.Length; i++) live.AddSlab(slabs[i], corners.AsArray());
        }

        /// <summary>A spot on a slab's outer face. (0.5, 0.5) is the middle, (0, 0) a corner.</summary>
        private float3 OuterFace(int slab, float along, float up)
        {
            int c = slabs[slab].CornerStart;
            return math.lerp(math.lerp(corners[c], corners[c + 1], along), math.lerp(corners[c + 4], corners[c + 5], along), up);
        }

        /// <summary>Hits a fresh tower: a different slab, spot and seed for each number.</summary>
        private int HitNumber(int n, int depth, out int slab, out float3 hit)
        {
            Restore();
            slab = n * 37 % 180;
            hit = OuterFace(slab, 0.05f + n * 0.31f % 0.9f, 0.05f + n * 0.17f % 0.9f);
            return live.BreakAround(slab, hit, Amounts[depth - 1], Graze, PiecesStay, HitSeed.For(12345u, n), broken);
        }

        private double DistanceToBox(int slab, float3 point)
        {
            float3 lo = float.MaxValue, hi = float.MinValue;
            for (int c = 0; c < 8; c++)
            {
                lo = math.min(lo, corners[slabs[slab].CornerStart + c]);
                hi = math.max(hi, corners[slabs[slab].CornerStart + c]);
            }
            return math.distance(point, math.clamp(point, lo, hi));
        }

        /// <summary>Distance to a slab, found by moving step by step over its surface, not with the real code.</summary>
        private double DistanceTo(int slab, double3 point)
        {
            double best = double.MaxValue;
            int start = slabs[slab].CornerStart;
            for (int f = 0; f < SlabGeometry.FaceCount; f++)
            {
                int4 q = SlabGeometry.Face(f);
                double3 a = corners[start + q.x], b = corners[start + q.y], c = corners[start + q.z], d = corners[start + q.w];
                double u = 0.5, v = 0.5;
                for (double step = 0.25; step > 1e-5;)
                {
                    double bu = u, bv = v, at = At(u, v);
                    for (int m = 0; m < 8; m++)
                    {
                        double angle = m * math.PI_DBL / 4.0;
                        double nu = math.saturate(u + step * math.cos(angle)), nv = math.saturate(v + step * math.sin(angle));
                        double there = At(nu, nv);
                        if (there < at) { at = there; bu = nu; bv = nv; }
                    }
                    if (bu == u && bv == v) step *= 0.5;
                    u = bu;
                    v = bv;
                }
                best = math.min(best, At(u, v));

                double At(double s, double t) => math.distance(math.lerp(math.lerp(a, b, s), math.lerp(d, c, s), t), point);
            }
            return best;
        }

        // ---- Which slabs break ----

        [Test]
        public void ClosestPointMatchesASearchOverTheSurface()
        {
            var random = new HitRandom(1u);
            for (int n = 0; n < 200; n++)
            {
                int slab = n * 37 % 180;
                double3 p = (double3)OuterFace(slab, 0.5f, 0.5f) +
                            (new double3(random.NextDouble(), random.NextDouble(), random.NextDouble()) - 0.5) * 6.0;
                double3 closest = SpreadFracture.ClosestPoint(whole, slab, p);
                Assert.Less(SpreadFracture.Outside(whole, slab, closest), 1e-5, "The spot is in the slab");
                if (SpreadFracture.Outside(whole, slab, p) <= 0.0) Assert.AreEqual(p, closest, "Already inside");
                else Assert.AreEqual(DistanceTo(slab, p), math.distance(p, closest), 1e-3, $"Slab {slab} from {p}");
            }
        }

        [Test]
        public void OnlySlabsWithinReachBreakAndTheRestDoNotChange([Values(1, 2, 3, 4)] int depth)
        {
            double reach = Amounts[depth - 1].reach;
            int inReach = 0, keptWhole = 0;
            for (int n = 0; n < 60; n++)
            {
                int made = HitNumber(n, depth, out int hitSlab, out float3 hit);
                var brokenSlabs = new HashSet<int>(broken.AsArray().ToArray());
                Assert.IsTrue(brokenSlabs.Contains(hitSlab), $"Hit {n}: the slab that was hit always breaks");
                Assert.AreEqual(180 - broken.Length + made, live.Count);
                for (int s = 0; s < 180; s++)
                {
                    // Far slabs: the distance to their bounding box is never more than the real distance.
                    double distance = DistanceToBox(s, hit);
                    if (distance <= reach) distance = DistanceTo(s, hit);
                    bool isBroken = brokenSlabs.Contains(s);
                    int index = live.IndexOf(s);
                    if (isBroken != index < 0) Assert.Fail($"Hit {n} slab {s}");
                    if (isBroken && distance > reach - Graze + 1e-3) Assert.Fail($"Hit {n}: slab {s} broke {distance} m away");
                    if (distance < reach - Graze - 1e-3)
                    {
                        inReach++;
                        if (!isBroken) keptWhole++;
                    }
                    if (isBroken) continue;
                    ConvexPiece now = live.Shapes.Pieces[index];
                    bool same = now.CornerCount == 8;
                    for (int c = 0; c < 8 && same; c++)
                        same = whole.Corners[s * 8 + c].Equals(live.Shapes.Corners[now.CornerStart + c]);
                    if (!same) Assert.Fail($"Hit {n}: slab {s} did not break but its shape changed");
                }
            }
            TestContext.WriteLine($"Depth {depth}: {inReach / 60.0:0.0} slabs in reach per hit, " +
                                  $"{keptWhole / 60.0:0.00} of them kept whole because no crack crossed them");
            Assert.Less(keptWhole, inReach * 0.1);
        }

        [Test]
        public void HitBesideASeamChipsBothSlabs([Values(1, 2, 3, 4)] int depth, [Values(0.02f, 0.1f, 0.2f)] float gap)
        {
            // Layer 1 has two slabs per side: 12 and 13 share an upright seam. Layer 2 lies on top of them.
            float width = math.distance(OuterFace(12, 0f, 0.5f), OuterFace(12, 1f, 0.5f));
            Assert.Less(math.distance(OuterFace(12, 1f, 0.5f), OuterFace(13, 0f, 0.5f)), 1e-4f, "12 and 13 are neighbours");
            for (uint seed = 0; seed < 50; seed++)
            {
                Restore();
                live.BreakAround(12, OuterFace(12, 1f - gap / width, 0.5f), Amounts[depth - 1], Graze, PiecesStay, seed, broken);
                Assert.IsTrue(broken.AsArray().Contains(12) && broken.AsArray().Contains(13), $"Seed {seed}, upright seam");
                Restore();
                live.BreakAround(12, OuterFace(12, 0.5f, 1f - gap / 2f), Amounts[depth - 1], Graze, PiecesStay, seed, broken);
                Assert.IsTrue(broken.AsArray().Contains(12) && broken.AsArray().Contains(36), $"Seed {seed}, level seam");
            }
        }

        [TestCase(0.03f, false)]
        [TestCase(0.049f, false)]
        [TestCase(0.15f, true)]
        public void SlabGrazedByAFewCentimetresStaysWhole(float into, bool breaks)
        {
            int count = 0;
            for (uint seed = 0; seed < 50; seed++)
            {
                Restore();
                float below = 0.4f - into;   // slabs are 2 m tall
                live.BreakAround(12, OuterFace(12, 0.5f, 1f - below / 2f), Amounts[0], Graze, PiecesStay, seed, broken);
                if (broken.AsArray().Contains(36)) count++;
            }
            TestContext.WriteLine($"{into} m into the slab: broke {count} of 50");
            if (breaks) Assert.Greater(count, 40);
            else Assert.AreEqual(0, count);
        }

        // ---- Pieces ----

        [Test]
        public void PiecesAreGoodSolidsAndKeepTheVolumeOfTheBrokenSlabs([Values(1, 2, 3, 4)] int depth)
        {
            int pieces = 0, brokenSlabs = 0, most = 0, thin = 0;
            double thinnest = double.MaxValue, milliseconds = 0.0;
            for (int n = 0; n < 60; n++)
            {
                long start = Stopwatch.GetTimestamp();
                int made = HitNumber(n, depth, out _, out _);
                milliseconds += (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                pieces += made;
                brokenSlabs += broken.Length;
                most = math.max(most, made);

                double volume = 0.0, expected = 0.0;
                for (int at = live.Count - made; at < live.Count; at++)
                {
                    Assert.IsNull(PieceChecks.Problem(live.Shapes, at), $"Hit {n} piece {live[at].Id}");
                    volume += PieceChecks.Volume(live.Shapes, at);
                    double thickness = PieceChecks.Thickness(live.Shapes, at);
                    thinnest = math.min(thinnest, thickness);
                    if (thickness < 0.05) thin++;
                }
                foreach (int slab in broken.AsArray()) expected += PieceChecks.Volume(whole, slab);
                Assert.AreEqual(expected, volume, expected * 1e-4, $"Hit {n}");
            }
            TestContext.WriteLine($"Depth {depth}: {pieces / 60.0:0.0} pieces (most {most}) from {brokenSlabs / 60.0:0.0} slabs, " +
                                  $"{milliseconds / 60:0.00} ms with a new list; {thin / 60.0:0.0} pieces per hit under 5 cm thick, " +
                                  $"thinnest {thinnest * 1000:0.000} mm");
        }

        [Test]
        public void NoTwoPiecesOverlap([Values(1, 2, 3, 4)] int depth)
        {
            for (int n = 0; n < 6; n++)
            {
                int made = HitNumber(n, depth, out _, out _);
                for (int a = live.Count - made; a < live.Count; a++)
                    for (int b = 0; b < a; b++)   // the pieces and every whole slab
                        Assert.IsFalse(PieceChecks.Overlap(live.Shapes, a, b), $"Hit {n}: {live[a].Id} and {live[b].Id}");
            }
        }

        [Test]
        public void CracksMeetAtTheSeams([Values(1, 2, 3, 4)] int depth)
        {
            int compared = 0;
            for (int n = 0; n < 30; n++)
            {
                HitNumber(n, depth, out int hitSlab, out float3 hit);
                List<(int slab, double3 from, double3 to)> cracks = CracksBeforeJoining(hitSlab, hit, depth, HitSeed.For(12345u, n));

                foreach ((int slab, double3 from, double3 to) crack in cracks)
                {
                    double3 middle = (crack.from + crack.to) * 0.5;
                    foreach (int other in broken.AsArray())
                    {
                        if (other == crack.slab || SpreadFracture.Outside(whole, other, middle) > 1e-5) continue;
                        double nearest = double.MaxValue;
                        foreach ((int slab, double3 from, double3 to) c in cracks)
                            if (c.slab == other) nearest = math.min(nearest, DistanceToLine(middle, c.from, c.to));
                        Assert.Less(nearest, 1e-4, $"Hit {n}: crack of slab {crack.slab} at {middle} stops at slab {other}");
                        compared++;
                    }
                }
            }
            TestContext.WriteLine($"Depth {depth}: {compared} cracks followed across a seam");
            Assert.Greater(compared, 100);
        }

        /// <summary>Cuts the slabs that broke again, one by one, and returns the cracks on their surfaces.</summary>
        private List<(int, double3, double3)> CracksBeforeJoining(int hitSlab, float3 hit, int depth, uint seed)
        {
            var cracks = new List<(int, double3, double3)>();
            var shapes = new ConvexPieces(Allocator.Persistent);
            var parts = new ConvexPieces(Allocator.Persistent);
            var points = new NativeList<double3>(Allocator.Persistent);
            var counts = new NativeList<int>(Allocator.Persistent);
            var partPoints = new NativeList<int>(Allocator.Persistent);
            var shape = new ConvexShape(Allocator.Persistent);
            try
            {
                foreach (int s in broken.AsArray())
                {
                    whole.CopyTo(s, ref shape);
                    shapes.Add(shape);
                }
                SpreadFracture.Scatter(shapes, broken.AsArray().IndexOf(hitSlab), hit, Amounts[depth - 1], seed, points);
                SpreadFracture.Cut(shapes, points.AsArray(), ref parts, counts, partPoints);
                int at = 0;
                for (int s = 0; s < counts.Length; s++)
                    for (int i = 0; i < counts[s]; i++) AddSurfaceCracks(parts, at++, broken[s], cracks);
            }
            finally
            {
                shapes.Dispose();
                parts.Dispose();
                points.Dispose();
                counts.Dispose();
                partPoints.Dispose();
                shape.Dispose();
            }
            return cracks;
        }

        /// <summary>Lines where a crack comes out at the slab's original surface.</summary>
        private static void AddSurfaceCracks(in ConvexPieces p, int index, int slab, List<(int, double3, double3)> cracks)
        {
            ConvexPiece info = p.Pieces[index];
            var ofCracks = new HashSet<int2>();
            for (int pass = 0; pass < 2; pass++)
            {
                for (int f = 0; f < info.FaceCount; f++)
                {
                    ConvexFace face = p.Faces[info.FaceStart + f];
                    if (face.Interior != (pass == 0)) continue;
                    for (int k = 0; k < face.LoopCount; k++)
                    {
                        int a = p.Loops[face.LoopStart + k], b = p.Loops[face.LoopStart + (k + 1) % face.LoopCount];
                        if (pass == 0) ofCracks.Add(new int2(b, a));
                        else if (ofCracks.Contains(new int2(a, b)))
                            cracks.Add((slab, p.Corners[info.CornerStart + a], p.Corners[info.CornerStart + b]));
                    }
                }
            }
        }

        private static double DistanceToLine(double3 p, double3 a, double3 b)
        {
            double3 along = b - a;
            double squared = math.lengthsq(along);
            double t = squared > 0.0 ? math.saturate(math.dot(p - a, along) / squared) : 0.0;
            return math.distance(p, a + along * t);
        }

        [Test]
        public void SmallPointsAreCountedPerHitAndLargeOnesPerSlab([Values(1, 2, 3, 4)] int depth)
        {
            FractureAmounts a = Amounts[depth - 1];
            var shapes = new ConvexPieces(Allocator.Persistent);
            var points = new NativeList<double3>(Allocator.Persistent);
            var shape = new ConvexShape(Allocator.Persistent);
            try
            {
                // Slab 12 is hit; its neighbour 13 and slab 36 above are also cut.
                foreach (int s in new[] { 12, 13, 36 })
                {
                    whole.CopyTo(s, ref shape);
                    shapes.Add(shape);
                }
                double3 hit = OuterFace(12, 0.9f, 0.95f);
                for (uint seed = 0; seed < 100; seed++)
                {
                    SpreadFracture.Scatter(shapes, 0, hit, a, seed, points);
                    Assert.That(points.Length, Is.InRange(a.nearPieces, a.nearPieces + a.largePieces + 2));
                    var large = new int[3];
                    for (int i = 0; i < points.Length; i++)
                    {
                        double distance = math.distance(points[i], hit);
                        if (i < a.nearPieces) Assert.LessOrEqual(distance, a.reach + 1e-5, $"Seed {seed} point {i}");
                        else Assert.That(distance, Is.InRange(a.reach - 1e-5, 2.0 * a.reach + 1e-5), $"Seed {seed} point {i}");
                        int home = 0;
                        while (home < 3 && SpreadFracture.Outside(shapes, home, points[i]) > 1e-5) home++;
                        Assert.Less(home, 3, $"Seed {seed} point {i} is not in the stone");
                        if (i >= a.nearPieces) large[home]++;
                    }
                    Assert.LessOrEqual(large[0], a.largePieces);
                    Assert.LessOrEqual(large[1], 1);
                    Assert.LessOrEqual(large[2], 1);
                }
            }
            finally
            {
                shapes.Dispose();
                points.Dispose();
                shape.Dispose();
            }
        }

        // ---- Leftovers that still look like part of the wall (slice 3d3) ----

        [Test]
        public void OnlyLargeLeftoversArePartOfTheWall([Values(1, 2, 3, 4)] int depth)
        {
            var points = new NativeList<double3>(Allocator.Persistent);
            var shape = new ConvexShape(Allocator.Persistent);
            int marked = 0, small = 0;
            try
            {
                for (int n = 0; n < 60; n++)
                {
                    int made = HitNumber(n, depth, out _, out _);
                    points.Clear();
                    points.AddRange(live.LastPoints);

                    for (int i = 0; i < live.Count; i++)
                    {
                        if (i < live.Count - made)
                        {
                            Assert.IsFalse(live[i].PartOfWall, "A whole slab is not a leftover");
                            continue;
                        }
                        // A piece is everything closest to one point, so the point nearest its middle made it.
                        live.Shapes.CopyTo(i, ref shape);
                        double3 middle = shape.Centre();
                        int nearest = 0;
                        for (int p = 1; p < points.Length; p++)
                            if (math.distance(points[p], middle) < math.distance(points[nearest], middle)) nearest = p;
                        Assert.AreEqual(nearest >= Amounts[depth - 1].nearPieces, live[i].PartOfWall, $"Hit {n} piece {live[i].Id}");
                        if (live[i].PartOfWall) marked++;
                        else small++;
                    }
                }
            }
            finally
            {
                points.Dispose();
                shape.Dispose();
            }
            TestContext.WriteLine($"Depth {depth}: {small / 60.0:0.0} small pieces and {marked / 60.0:0.0} leftovers per hit");
            Assert.Greater(marked, 0);
            Assert.Greater(small, 0);
        }

        [Test]
        public void MeasureHowMuchOfTheOutlineIsStraight([Values(1, 2, 3, 4)] int depth)
        {
            // Walks around the small pieces on the tower's outer surface. Just outside an edge is another small
            // piece (inside the break), a leftover (irregular outline) or a whole slab (straight slab edge).
            // "Before" counts the slab edges around leftovers too, which is what showed until slice 3d3.
            const int hits = 30, samples = 5;
            double irregular = 0.0, straight = 0.0, straightBefore = 0.0;
            int mostlyStraight = 0;
            for (int n = 0; n < hits; n++)
            {
                int made = HitNumber(n, depth, out _, out _);
                double hitIrregular = 0.0, hitStraight = 0.0;
                ConvexPieces p = live.Shapes;
                for (int i = live.Count - made; i < live.Count; i++)
                {
                    ConvexPiece info = p.Pieces[i];
                    for (int f = 0; f < info.FaceCount; f++)
                    {
                        ConvexFace face = p.Faces[info.FaceStart + f];
                        if (face.Interior || math.abs(face.Normal.y) > 0.01f) continue;
                        double3 normal = face.Normal;
                        double3 onFace = p.Corners[info.CornerStart + p.Loops[face.LoopStart]];
                        if (math.abs(math.dot(normal, onFace) - 3.0) > 1e-3) continue;   // outer faces are 3 m from the axis
                        for (int k = 0; k < face.LoopCount; k++)
                        {
                            double3 a = p.Corners[info.CornerStart + p.Loops[face.LoopStart + k]];
                            double3 b = p.Corners[info.CornerStart + p.Loops[face.LoopStart + (k + 1) % face.LoopCount]];
                            double length = math.distance(a, b);
                            if (length < 1e-3) continue;
                            // Going around the loop, the face is to the left of each edge, seen from outside.
                            double3 outward = math.cross((b - a) / length, normal);
                            for (int t = 0; t < samples; t++)
                            {
                                double3 spot = math.lerp(a, b, (t + 0.5) / samples) + outward * 0.002 - normal * 0.003;
                                int there = ChunkHolding(spot, live.Count - made);
                                if (there < 0 || there == i) continue;   // top or bottom of the tower, or around a corner
                                bool slab = there < live.Count - made;
                                if (slab) straightBefore += length / samples;
                                if (live[i].PartOfWall) continue;
                                if (slab) hitStraight += length / samples;
                                else if (live[there].PartOfWall) hitIrregular += length / samples;
                            }
                        }
                    }
                }
                irregular += hitIrregular;
                straight += hitStraight;
                if (hitStraight > hitIrregular) mostlyStraight++;
            }
            TestContext.WriteLine($"Outline depth {depth}: per hit {irregular / hits:0.00} m irregular, {straight / hits:0.00} m straight " +
                                  $"({100.0 * straight / (irregular + straight):0}% straight; {mostlyStraight} of {hits} hits more than half); " +
                                  $"straight before 3d3: {straightBefore / hits:0.00} m");
            Assert.Greater(irregular + straight, 0.0);
            // Slice 3e2 turns cracks back before undamaged slabs. Without it: 43%, 31%, 21% and 9%.
            Assert.Less(straight / (irregular + straight), depth < 4 ? 0.1 : 0.045);
        }

        /// <summary>Place in the list of the chunk that holds a spot, new pieces first, or -1.</summary>
        private int ChunkHolding(double3 spot, int firstNew)
        {
            for (int i = firstNew; i < live.Count; i++) if (SpreadFracture.Outside(live.Shapes, i, spot) <= 0.0) return i;
            for (int i = 0; i < firstNew; i++) if (SpreadFracture.Outside(live.Shapes, i, spot) <= 0.0) return i;
            return -1;
        }

        [Test]
        public void SameHitIsBitIdenticalAndSeedAndSpotBothMatter()
        {
            float3[] Break(float along, uint seed)
            {
                Restore();
                live.BreakAround(12, OuterFace(12, along, 0.5f), Amounts[3], Graze, PiecesStay, seed, broken);
                return live.Shapes.Corners.AsArray().ToArray();
            }
            float3[] first = Break(0.5f, 7u);
            CollectionAssert.AreEqual(first, Break(0.5f, 7u));
            CollectionAssert.AreNotEqual(first, Break(0.5f, 8u));
            CollectionAssert.AreNotEqual(first, Break(0.4f, 7u));
        }

        [Test]
        public void SkippingCutsGivesTheSamePiecesAsCuttingEverySlabAlone()
        {
            // The spread code skips points that own nothing of a slab. The plain fracture does not.
            var points = new NativeList<double3>(Allocator.Persistent);
            var all = new ConvexPieces(Allocator.Persistent);
            var alone = new ConvexPieces(Allocator.Persistent);
            var counts = new NativeList<int>(Allocator.Persistent);
            var piecePoints = new NativeList<int>(Allocator.Persistent);
            var shape = new ConvexShape(Allocator.Persistent);
            try
            {
                SpreadFracture.Scatter(whole, 12, OuterFace(12, 0.7f, 0.7f), Amounts[3], 5u, points);
                SpreadFracture.Cut(whole, points.AsArray(), ref all, counts, piecePoints);
                int corner = 0;
                for (int s = 0; s < 180; s++)
                {
                    whole.CopyTo(s, ref shape);
                    VoronoiFracture.Fracture(shape, points.AsArray(), ref alone);
                    Assert.AreEqual(alone.Count, counts[s], $"Slab {s}");
                    for (int c = 0; c < alone.Corners.Length; c++)
                        Assert.AreEqual(alone.Corners[c], all.Corners[corner++], $"Slab {s}");
                }
                Assert.AreEqual(all.Corners.Length, corner);
            }
            finally
            {
                points.Dispose();
                all.Dispose();
                alone.Dispose();
                counts.Dispose();
                piecePoints.Dispose();
                shape.Dispose();
            }
        }

        [Test]
        public void ExtraPointsLieJustInsideUndamagedSlabs([Values(1, 2, 3, 4)] int depth)
        {
            int extra = 0;
            for (int n = 0; n < 60; n++)
            {
                HitNumber(n, depth, out _, out _);
                double3[] points = live.LastPoints.ToArray();
                for (int p = Amounts[depth - 1].nearPieces; p < points.Length; p++)
                {
                    // The other points lie in slabs that broke. Only the extra ones lie in a slab that is still whole.
                    bool inWhole = false;
                    for (int s = 0; s < 180 && !inWhole; s++)
                        inWhole = live.IndexOf(s) >= 0 && SpreadFracture.Outside(whole, s, points[p]) < -1e-3;
                    if (!inWhole) continue;
                    extra++;
                    double behind = double.MaxValue;
                    foreach (int s in broken.AsArray())
                        behind = math.min(behind, math.distance(SpreadFracture.ClosestPoint(whole, s, points[p]), points[p]));
                    Assert.Less(behind, 0.3 + 1e-3, $"Hit {n}: point {p} is too far behind the seam");
                }
            }
            TestContext.WriteLine($"Extra points depth {depth}: {extra / 60.0:0.0} per hit");
            Assert.Greater(extra, 0);
        }

        [Test]
        public void CuttingOnlyWhatNewPointsChangeEqualsCuttingEverything([Values(1, 2, 3, 4)] int depth)
        {
            // Slice 3e2 adds points after the first cut and re-cuts only the parts they change.
            var points = new NativeList<double3>(Allocator.Persistent);
            ConvexPieces first = new ConvexPieces(Allocator.Persistent), quick = new ConvexPieces(Allocator.Persistent), full = new ConvexPieces(Allocator.Persistent);
            NativeList<int> firstCounts = new NativeList<int>(Allocator.Persistent), firstPoints = new NativeList<int>(Allocator.Persistent);
            NativeList<int> counts = new NativeList<int>(Allocator.Persistent), piecePoints = new NativeList<int>(Allocator.Persistent);
            NativeList<int> fullCounts = new NativeList<int>(Allocator.Persistent), fullPoints = new NativeList<int>(Allocator.Persistent);
            var loose = new NativeArray<bool>(whole.Count, Allocator.Persistent);
            int turned = 0;
            try
            {
                for (int n = 0; n < 5; n++)
                {
                    HitNumber(n, depth, out int slab, out float3 hit);
                    points.Clear();
                    points.AddRange(live.LastPoints);
                    int old = points.Length - 1;
                    double3 last = points[old];
                    points.Length = old;
                    SpreadFracture.Cut(whole, points.AsArray(), ref first, firstCounts, firstPoints, loose);
                    points.Add(last);
                    SpreadFracture.CutWithNewPoints(whole, points.AsArray(), old, first, firstCounts, firstPoints, ref quick, counts, piecePoints, loose);
                    SpreadFracture.Cut(whole, points.AsArray(), ref full, fullCounts, fullPoints, loose);
                    CollectionAssert.AreEqual(fullCounts.AsArray().ToArray(), counts.AsArray().ToArray(), $"Hit {n}");
                    CollectionAssert.AreEqual(fullPoints.AsArray().ToArray(), piecePoints.AsArray().ToArray(), $"Hit {n}");
                    CollectionAssert.AreEqual(full.Corners.AsArray().ToArray(), quick.Corners.AsArray().ToArray(), $"Hit {n}");
                    if (quick.Count != first.Count) turned++;
                }
                Assert.Greater(turned, 0, "The last point changed something");
            }
            finally
            {
                points.Dispose();
                first.Dispose();
                quick.Dispose();
                full.Dispose();
                firstCounts.Dispose();
                firstPoints.Dispose();
                counts.Dispose();
                piecePoints.Dispose();
                fullCounts.Dispose();
                fullPoints.Dispose();
                loose.Dispose();
            }
        }

        [Test]
        public void ASecondHitLeavesPiecesAloneAndBadInputChangesNothing()
        {
            float3 hit = OuterFace(12, 0.9f, 0.5f);
            live.BreakAround(12, hit, Amounts[1], Graze, PiecesStay, 1u, broken);
            int firstPieces = live.Count, next = live.NextId;
            int unbroken = 0;
            for (int i = 0; i < live.Count; i++) if (live[i].Level == ChunkLevel.Slab) unbroken++;

            Assert.Throws<ArgumentException>(() => live.BreakAround(12, hit, Amounts[1], Graze, PiecesStay, 1u, broken), "Already broken");
            Assert.Throws<ArgumentException>(() => live.BreakAround(100, hit, new FractureAmounts(0f, 6, 2), Graze, PiecesStay, 1u, broken));
            Assert.Throws<ArgumentException>(() => live.BreakAround(100, float.NaN, Amounts[1], Graze, PiecesStay, 1u, broken));
            Assert.AreEqual(firstPieces, live.Count);
            Assert.AreEqual(next, live.NextId);

            // Slab 14 is next to 13. Its hit reaches old pieces, which do not break again until slice 3e.
            int made = live.BreakAround(14, OuterFace(14, 0.1f, 0.5f), Amounts[3], Graze, PiecesStay, 2u, broken);
            Assert.AreEqual(firstPieces - broken.Length + made, live.Count);
            for (int id = 180; id < next; id++) Assert.GreaterOrEqual(live.IndexOf(id), 0, $"Piece {id} is still there");
            for (int i = live.Count - made; i < live.Count; i++) Assert.Less(live[i].ParentId, 180);
            Assert.Less(broken.Length, unbroken);
        }
    }
}
