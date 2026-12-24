using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks hitting what is already broken (Step 3 slice 3e) on the baseline tower: pieces break again by
    /// the same rules, small ones stop breaking, no stone is lost, and the same hits give the same pieces.
    /// No scene and no rendering.
    /// </summary>
    public class RepeatBreakTests
    {
        private const float Graze = 0.05f;
        private const float Smallest = 0.5f;   // owner decision: twice the 0.25 m minimum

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
        private LiveChunks live;

        [SetUp]
        public void SetUp()
        {
            slabs = new NativeList<Chunk>(Allocator.Persistent);
            corners = new NativeList<float3>(Allocator.Persistent);
            broken = new NativeList<int>(Allocator.Persistent);
            TowerBuilder.Build(new TowerShape
            {
                Height = 20f, OuterWidth = 6f, Sides = 12, WallThickness = 1f, Layers = 10,
                SlabsPerSideEvenLayers = 1, SlabsPerSideOddLayers = 2,
            }, slabs, corners);
            Restore();
        }

        [TearDown]
        public void TearDown()
        {
            slabs.Dispose();
            corners.Dispose();
            broken.Dispose();
            live.Dispose();
        }

        private void Restore()
        {
            live?.Dispose();
            live = new LiveChunks();
            for (int i = 0; i < slabs.Length; i++) live.AddSlab(slabs[i], corners.AsArray());
        }

        /// <summary>Hits whatever is now at a spot on the outer face of one of the original slabs.</summary>
        private int Hit(int slab, float along, float up, int depth, uint seed, out int chunk, out float3 spot)
        {
            int c = slabs[slab].CornerStart;
            spot = math.lerp(math.lerp(corners[c], corners[c + 1], along), math.lerp(corners[c + 4], corners[c + 5], along), up);
            chunk = live.IndexOf(slab) >= 0 ? slab : live.PieceAt(slab, spot);
            return live.BreakAround(chunk, spot, Amounts[depth - 1], Graze, Smallest, seed, broken);
        }

        /// <summary>
        /// Hit number n of a series on one side of the tower, about 6 m high and 3 slabs wide, so most hits
        /// land on pieces.
        /// </summary>
        private int SeriesHit(int n, int depth, uint save, out int chunk, out float3 spot)
        {
            int[] targets = { 37, 38, 50, 51, 52, 53, 73, 74, 75 };
            return Hit(targets[n * 4 % targets.Length], 0.05f + n * 0.31f % 0.9f, 0.05f + n * 0.17f % 0.9f, depth,
                HitSeed.For(save, n), out chunk, out spot);
        }

        [Test]
        public void VolumeHoldsAndEveryPieceIsAGoodSolidAfterFiftyHits([Values(0, 1, 2, 3, 4)] int depth)
        {
            // Depth 0: a mix of all four.
            double before = PieceChecks.TotalVolume(live.Shapes), milliseconds = 0.0, slowest = 0.0;
            int rebroken = 0, worstMade = 0, thin = 0;
            for (int n = 0; n < 50; n++)
            {
                long start = Stopwatch.GetTimestamp();
                int made = SeriesHit(n, depth == 0 ? 1 + n % 4 : depth, 12345u, out _, out _);
                double took = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                milliseconds += took;
                slowest = math.max(slowest, took);
                worstMade = math.max(worstMade, made);
                foreach (int id in broken.AsArray()) if (id >= 180) rebroken++;
                if (n == 0 || n == 4 || n == 9 || n == 49)
                    TestContext.WriteLine($"  after hit {n + 1}: {live.Count} chunks, last took {took:0.0} ms for {made} pieces");
            }
            double worst = 0.0;
            for (int i = 0; i < live.Count; i++)
            {
                string problem = PieceChecks.Problem(live.Shapes, i);
                Assert.IsNull(problem, $"Chunk {live[i].Id} ({live.SizeOf(i)} m)");
                if (live[i].Level != ChunkLevel.Slab && PieceChecks.Thickness(live.Shapes, i) < 0.02) thin++;
            }
            worst = math.abs(PieceChecks.TotalVolume(live.Shapes) - before) / before;
            TestContext.WriteLine($"Series depth {depth}: {live.Count} chunks, {rebroken} pieces broken again, most made by one hit " +
                                  $"{worstMade}, average {milliseconds / 50:0.0} ms, slowest {slowest:0.0} ms, {thin} under 2 cm thick, " +
                                  $"volume off by {worst * 1e6:0.00} millionths");
            Assert.Less(worst, 1e-4);
            Assert.Greater(rebroken, 10);
            // Small pieces are counted per hit (6, 8, 16, 30). Without that, one tier 4 hit made 1475 pieces.
            Assert.Less(worstMade, 200);
        }

        [Test]
        public void TheSameFiftyHitsGiveTheSameChunksToTheLastBit()
        {
            (float3[] corners, string chunks) Run(uint save)
            {
                Restore();
                for (int n = 0; n < 50; n++) SeriesHit(n, 1 + n % 4, save, out _, out _);
                var text = new System.Text.StringBuilder();
                for (int i = 0; i < live.Count; i++)
                    text.Append($"{live[i].Id} {live[i].ParentId} {live[i].Level} {live[i].Anchored} {live[i].PartOfWall};");
                return (live.Shapes.Corners.AsArray().ToArray(), text.ToString());
            }
            var first = Run(12345u);
            var second = Run(12345u);
            Assert.AreEqual(first.chunks, second.chunks);
            CollectionAssert.AreEqual(first.corners, second.corners);
            Assert.AreNotEqual(first.chunks, Run(54321u).chunks, "Another save seed breaks differently");
        }

        [Test]
        public void SmallPiecesStayWholeAndBiggerOnesThatAreHitBreak()
        {
            int hitSmall = 0, hitBig = 0;
            for (int n = 0; n < 80; n++)
            {
                var small = new HashSet<int>();
                for (int i = 0; i < live.Count; i++) if (live.SizeOf(i) < Smallest) small.Add(live[i].Id);
                SeriesHit(n, 1 + n % 4, 7u, out int chunk, out _);
                foreach (int id in small) Assert.GreaterOrEqual(live.IndexOf(id), 0, $"Hit {n}: small piece {id} is gone");
                foreach (int id in broken.AsArray()) Assert.Less(live.IndexOf(id), 0, $"Hit {n}: {id} broke, so it is gone");
                if (small.Contains(chunk)) hitSmall++;
                else
                {
                    hitBig++;
                    Assert.Less(live.IndexOf(chunk), 0, $"Hit {n}: {chunk} is big enough to break");
                }
            }
            TestContext.WriteLine($"{hitSmall} hits on small pieces, {hitBig} on bigger chunks");
            Assert.Greater(hitSmall, 0);
            Assert.Greater(hitBig, 0);
        }

        [Test]
        public void HitsBreakOnlyWhatIsInReachAndNothingOverlaps()
        {
            var before = new Dictionary<int, (float3 lo, float3 hi)>();
            for (int n = 0; n < 6; n++)
            {
                before.Clear();
                for (int i = 0; i < live.Count; i++) before.Add(live[i].Id, Box(i));
                int depth = 1 + n % 3;
                int made = SeriesHit(n * 9, depth, 3u, out int chunk, out float3 spot);   // always the same slab
                foreach (int id in broken.AsArray())
                {
                    float distance = math.distance(spot, math.clamp(spot, before[id].lo, before[id].hi));
                    if (id != chunk) Assert.Less(distance, Amounts[depth - 1].reach, $"Hit {n}: {id} is too far away");
                }
                for (int a = live.Count - made; a < live.Count; a++)
                    for (int b = 0; b < a; b++)
                        if (PieceChecks.Overlap(live.Shapes, a, b)) Assert.Fail($"Hit {n}: {live[a].Id} and {live[b].Id} overlap");
            }
        }

        private (float3, float3) Box(int index)
        {
            ConvexPiece info = live.Shapes.Pieces[index];
            float3 lo = float.MaxValue, hi = float.MinValue;
            for (int c = 0; c < info.CornerCount; c++)
            {
                lo = math.min(lo, live.Shapes.Corners[info.CornerStart + c]);
                hi = math.max(hi, live.Shapes.Corners[info.CornerStart + c]);
            }
            return (lo, hi);
        }

        [Test]
        public void PiecesOfAndPieceAtFollowPiecesThatBrokeAgain()
        {
            for (int n = 0; n < 20; n++) SeriesHit(n, 1 + n % 4, 5u, out _, out _);
            var ids = new NativeList<int>(Allocator.Persistent);
            try
            {
                var all = new HashSet<int>();
                for (int s = 0; s < 180; s++)
                {
                    live.PiecesOf(s, ids);
                    if (live.IndexOf(s) >= 0)
                    {
                        Assert.AreEqual(0, ids.Length, $"Slab {s} is whole");
                        continue;
                    }
                    foreach (int id in ids.AsArray())
                    {
                        Assert.GreaterOrEqual(live.IndexOf(id), 0, $"Slab {s}: {id} exists now");
                        all.Add(id);
                    }
                    Assert.AreEqual(ids.Length, new HashSet<int>(ids.AsArray().ToArray()).Count, "Each piece once");
                    int c = slabs[s].CornerStart;
                    float3 spot = math.lerp(math.lerp(corners[c], corners[c + 1], 0.37f), math.lerp(corners[c + 4], corners[c + 5], 0.37f), 0.61f);
                    Assert.Less(SpreadFracture.Outside(live.Shapes, live.IndexOf(live.PieceAt(s, spot)), spot), 2e-5, $"Slab {s}");
                }
                int pieces = 0;
                for (int i = 0; i < live.Count; i++) if (live[i].Level != ChunkLevel.Slab) pieces++;
                Assert.AreEqual(pieces, all.Count, "Every piece comes from a slab");
            }
            finally
            {
                ids.Dispose();
            }
        }

        [Test]
        public void OnlyLeftoversOfTheWallStayPartOfTheWallAndFloorPiecesStayAnchored()
        {
            var wasWall = new Dictionary<int, bool>();
            int wallFromPieces = 0;
            for (int n = 0; n < 40; n++)
            {
                wasWall.Clear();
                for (int i = 0; i < live.Count; i++) wasWall.Add(live[i].Id, live[i].Level == ChunkLevel.Slab || live[i].PartOfWall);
                int made = Hit(n * 5 % 12, 0.05f + n * 0.31f % 0.9f, 0.02f + n * 0.17f % 0.9f, 1 + n % 3, (uint)n, out _, out _);
                for (int i = live.Count - made; i < live.Count; i++)
                {
                    if (!live[i].PartOfWall) continue;
                    Assert.IsTrue(wasWall[live[i].ParentId], $"Hit {n}: {live[i].Id} comes from a loose piece");
                    if (live[i].ParentId >= 180) wallFromPieces++;
                }
            }
            Assert.Greater(wallFromPieces, 0, "Some leftovers of leftovers");
            int anchored = 0;
            for (int i = 0; i < live.Count; i++)
            {
                // Standing on the floor needs a flat side on it: three corners. One corner touching is not enough.
                ConvexPiece info = live.Shapes.Pieces[i];
                int onFloor = 0;
                for (int c = 0; c < info.CornerCount; c++) if (live.Shapes.Corners[info.CornerStart + c].y < 1e-6f) onFloor++;
                Assert.AreEqual(onFloor >= 3, live[i].Anchored, $"Chunk {live[i].Id} has {onFloor} corners on the floor");
                if (live[i].Anchored && live[i].Level != ChunkLevel.Slab) anchored++;
            }
            Assert.Greater(anchored, 0);
        }
    }
}
