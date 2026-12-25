using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks how overloaded pillars crack (load-bearing failure, slice L2): where, how many, that no stone is lost, and that
    /// everything too heavy falls however little breaks. Pure data, no scene and no physics.
    /// </summary>
    public class PillarBreakTests
    {
        private const float Graze = 0.05f, Smallest = 0.5f;
        private static readonly FractureAmounts Cracks = new FractureAmounts(2.5f, 16, 1);

        private LiveChunks live;
        private Attachments holds;
        private LoadCheck check;
        private NativeList<int> tooHeavy, pillars, broken, falls;
        private NativeList<int2> groups;

        [SetUp]
        public void SetUp()
        {
            check = new LoadCheck();
            tooHeavy = new NativeList<int>(Allocator.Persistent);
            pillars = new NativeList<int>(Allocator.Persistent);
            broken = new NativeList<int>(Allocator.Persistent);
            falls = new NativeList<int>(Allocator.Persistent);
            groups = new NativeList<int2>(Allocator.Persistent);
            Restart(0.05f);
        }

        [TearDown]
        public void TearDown()
        {
            live.Dispose();
            holds.Dispose();
            check.Dispose();
            tooHeavy.Dispose();
            pillars.Dispose();
            broken.Dispose();
            falls.Dispose();
            groups.Dispose();
        }

        private void Restart(float leastArea)
        {
            live?.Dispose();
            holds?.Dispose();
            live = new LiveChunks();
            holds = new Attachments(leastArea);
        }

        private void AddBox(float3 min, float3 max, bool anchored = false, ChunkLevel level = ChunkLevel.Slab)
        {
            NativeArray<float3> corners = PieceChecks.Box(min, max);
            live.AddSlab(new Chunk { Id = live.NextId, ParentId = Chunk.NoParent, Level = level, Anchored = anchored, CornerCount = 8 }, corners);
            corners.Dispose();
        }

        /// <summary>A cubic metre weighs 1 N, unless told otherwise. The sums are in whole newtons.</summary>
        private bool Find(double loadStrength, double density = 1.0)
        {
            holds.Update(live);
            return check.Find(live, holds, density, loadStrength, 1.0, tooHeavy, pillars);
        }

        private static DestructibleMaterial Stone =>
            AssetDatabase.LoadAssetAtPath<DestructibleMaterial>("Assets/_Project/Data/Materials/Stone.asset");

        /// <summary>The baseline tower with only these slabs left in its lowest layer, and what is too heavy then.</summary>
        private void OverloadedTower(params int[] keep)
        {
            Restart(Stone.LeastHoldingArea);
            using var slabs = new NativeList<Chunk>(Allocator.Persistent);
            using var corners = new NativeList<float3>(Allocator.Persistent);
            TowerBuilder.Build(TowerShape.FromData(AssetDatabase.LoadAssetAtPath<TowerData>("Assets/_Project/Data/Towers/BaselineTower.asset")), slabs, corners);
            for (int i = 0; i < slabs.Length; i++) live.AddSlab(slabs[i], corners.AsArray());
            using var gone = new NativeArray<int>(Enumerable.Range(0, 12).Except(keep).ToArray(), Allocator.Persistent);
            live.Remove(gone);
            holds.Update(live);
            Assert.IsTrue(check.Find(live, holds, Stone.Density, Stone.LoadStrength, 9.81, tooHeavy, pillars));
        }

        private PillarBreakResult Break(int most = 6, uint seed = 5u, FractureAmounts? amounts = null) => PillarBreak.Break(live,
            tooHeavy.AsArray(), pillars.AsArray(), check.Spots, amounts ?? Cracks, Graze, Smallest, seed, 0, most, broken);

        private double Volume() => Enumerable.Range(0, live.Count).Sum(i => live.VolumeOf(i));

        private double Volume(IEnumerable<int> ids) => ids.Sum(id => live.VolumeOf(live.IndexOf(id)));

        private string Everything() => string.Join("\n", Enumerable.Range(0, live.Count).Select(i =>
            $"{live[i].Id} {live[i].ParentId} {live[i].Loose} {live[i].Anchored} {live[i].Side} " + string.Join(" ",
                Enumerable.Range(0, live.Shapes.Pieces[i].CornerCount).Select(c => live.Shapes.Corners[live.Shapes.Pieces[i].CornerStart + c])
                    .Select(p => $"{p.x:R} {p.y:R} {p.z:R}"))));

        /// <summary>Looks at what falls after the break. Returns the volume of the biggest group.</summary>
        private double Fall()
        {
            holds.Update(live);
            holds.FindFalling(live, falls, groups);
            var falling = new HashSet<int>(falls.AsArray().ToArray());
            for (int i = 0; i < live.Count; i++)
            {
                if (live[i].Side != 0) Assert.IsTrue(falling.Contains(live[i].Id), $"Chunk {live[i].Id} was let go, so it must fall");
                Assert.IsFalse(live[i].Side != 0 && live[i].Anchored, "What was let go has no hold on the floor");
            }
            return groups.AsArray().ToArray().Max(g => Enumerable.Range(g.x, g.y).Sum(k => live.VolumeOf(live.IndexOf(falls[k]))));
        }

        // ----- Where -----

        [Test]
        public void TheSpotIsTheMiddleOfTheContactInTheSmallerChunk()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(6f, 2f, 6f), anchored: true);
            AddBox(new float3(2f, 2f, 1f), new float3(3f, 4f, 2f));    // neck
            AddBox(new float3(0f, 4f, 0f), new float3(5f, 8f, 5f));
            Assert.IsTrue(Find(50.0));
            OverloadedSpot[] spots = check.Spots.ToArray();
            Assert.AreEqual(1, spots[0].Chunk, "The neck, not the wide base");
            Assert.AreEqual(1.0, spots[0].Area, 1e-6);
            Assert.AreEqual(1, spots.Count(s => !s.Other));
            Assert.Less(math.distance(spots[0].Point, new float3(2.5f, 2f, 1.5f)), 1e-5f);
        }

        [Test]
        public void StandingOnTheFloorTheSpotIsAtTheFloor()
        {
            AddBox(new float3(2f, 0f, 2f), new float3(3f, 2f, 3f), anchored: true);
            AddBox(new float3(0f, 2f, 0f), new float3(5f, 6f, 5f));
            Assert.IsTrue(Find(101.0));
            Assert.AreEqual(1, check.Spots.Length);
            Assert.AreEqual(0, check.Spots[0].Chunk);
            Assert.Less(math.distance(check.Spots[0].Point, new float3(2.5f, 0f, 2.5f)), 1e-5f);
            Assert.IsFalse(Find(102.0));
            Assert.AreEqual(0, check.Spots.Length, "Nothing overloaded, no spots");
        }

        [Test]
        public void TheMostWeightGoesFirst()
        {
            OverloadedTower(0, 3, 6, 9);
            OverloadedSpot[] spots = check.Spots.ToArray();
            Assert.GreaterOrEqual(spots.Length, 4);
            for (int i = 1; i < spots.Length; i++)
                Assert.IsTrue(!spots[i - 1].Other && spots[i].Other || spots[i - 1].Other == spots[i].Other && spots[i - 1].Area >= spots[i].Area);
        }

        // ----- The cracks -----

        [Test]
        public void ThePiecesFillThePillarsExactly([Values(1u, 2u, 3u, 4u)] uint seed)
        {
            OverloadedTower(0, 3, 6, 9);
            double all = Volume();
            var before = Enumerable.Range(0, live.Count).ToDictionary(i => live[i].Id, i => live.VolumeOf(i));
            PillarBreakResult result = Break(seed: seed);
            int[] gone = broken.AsArray().ToArray();
            CollectionAssert.IsSubsetOf(new[] { 0, 3, 6, 9 }, gone);
            Assert.AreEqual(4, result.Spots);
            Assert.AreEqual(0, result.Whole);

            var pieces = new HashSet<int>();
            using var ids = new NativeList<int>(Allocator.Persistent);
            foreach (int id in gone)
            {
                live.PiecesOf(id, ids);
                Assert.Greater(ids.Length, 1, $"Chunk {id} broke into pieces");
                pieces.UnionWith(ids.AsArray().ToArray());
            }
            Assert.AreEqual(result.Pieces, pieces.Count);
            double whole = gone.Sum(id => before[id]);
            Assert.AreEqual(whole, Volume(pieces), whole * 1e-5, "Volume of the pieces");
            Assert.AreEqual(all, Volume(), all * 1e-6);
            int[] places = pieces.Select(id => live.IndexOf(id)).ToArray();
            foreach (int p in places) Assert.IsNull(PieceChecks.Problem(live.Shapes, p), $"Chunk {live[p].Id}");
            for (int a = 0; a < places.Length; a++)
                for (int b = 0; b < a; b++) Assert.IsFalse(PieceChecks.Overlap(live.Shapes, places[a], places[b]));
            TestContext.WriteLine($"Seed {seed}: {gone.Length} chunks became {pieces.Count} pieces, {pieces.Count(id => live[live.IndexOf(id)].Loose)} loose");
        }

        [Test]
        public void ThePiecesAreSmallestWhereTheWeightWasTooMuch()
        {
            OverloadedTower(0, 3, 6, 9);
            float3 spot = check.Spots[0].Point;
            Break(1);
            var near = new List<double>();
            var far = new List<double>();
            for (int i = 0; i < live.Count; i++)
            {
                if (!live[i].Loose || !live.WasBroken(live[i].ParentId) || live[i].Id < 180) continue;
                double distance = math.distance(SpreadFracture.ClosestPoint(live.Shapes, i, spot), (double3)spot);
                if (distance > 2.0) continue;   // pillars that came loose whole
                (distance < 0.4 ? near : far).Add(live.VolumeOf(i));
            }
            Assert.Greater(near.Count, 2);
            Assert.Greater(far.Count, 2);
            Assert.Less(near.Average(), far.Average());
        }

        [Test]
        public void SoundWallBesideThePillarStaysWhole()
        {
            // A neck on a wide base, right against a sound wall that carries itself.
            AddBox(new float3(0f, 0f, 0f), new float3(6f, 2f, 6f), anchored: true);
            AddBox(new float3(2f, 2f, 2f), new float3(3f, 4f, 3f));
            AddBox(new float3(0f, 4f, 0f), new float3(5f, 8f, 5f));
            AddBox(new float3(6f, 0f, 0f), new float3(8f, 4f, 6f), anchored: true);
            Assert.IsTrue(Find(50.0));
            CollectionAssert.DoesNotContain(pillars.AsArray().ToArray(), 0);
            Assert.AreEqual(1, Break().Spots);
            Assert.GreaterOrEqual(live.IndexOf(0), 0, "The base is in reach of the cracks, but sound");
            Assert.GreaterOrEqual(live.IndexOf(3), 0);
            Assert.Less(live.IndexOf(1), 0);
            Fall();
            double falling = Volume(falls.AsArray().ToArray());
            Assert.AreEqual(102.0, falling, 102.0 * 1e-5, "The neck and the top fall, and nothing else");
        }

        /// <summary>The cracks of the first only nick the second. Without a spot of its own most of that would stand on as a leg.</summary>
        [Test]
        public void PillarsSideBySideEachGetTheirOwnSpot([Values(1u, 2u, 3u, 4u)] uint seed)
        {
            OverloadedTower(0, 1, 6, 7);
            double all = Volume();
            PillarBreakResult result = Break(seed: seed);
            Assert.AreEqual(4, result.Spots);
            CollectionAssert.IsSubsetOf(new[] { 0, 1, 6, 7 }, broken.AsArray().ToArray());
            var pieces = new HashSet<int>();
            using var ids = new NativeList<int>(Allocator.Persistent);
            foreach (int id in broken)
            {
                Assert.Less(id, 180, "Only chunks that were there before");
                live.PiecesOf(id, ids);
                pieces.UnionWith(ids.AsArray().ToArray());
            }
            Assert.AreEqual(result.Pieces, pieces.Count, "Pieces that broke again are not counted");
            Assert.AreEqual(all, Volume(), all * 1e-6);
        }

        // ----- The limit -----

        [Test]
        public void NeverMoreSpotsThanTheLimitAndTheTopFallsAnyway([Values(0, 1, 2, 3, 6)] int most)
        {
            // 12 thin legs under one slab, all overloaded, too far apart for the cracks of one to reach the next.
            for (int leg = 0; leg < 12; leg++) AddBox(new float3(4f * leg, 0f, 0f), new float3(4f * leg + 1f, 3f, 1f), anchored: true);
            AddBox(new float3(0f, 3f, 0f), new float3(45f, 7f, 5f));
            double all = Volume();
            Assert.IsTrue(Find(20.0));
            Assert.AreEqual(12, pillars.Length);
            PillarBreakResult result = Break(most);
            Assert.AreEqual(most, result.Spots);
            Assert.AreEqual(12 - most, result.Whole);
            Assert.AreEqual(12, broken.AsArray().ToArray().Count(id => id < 12), "No leg is left as it was");
            Assert.Greater(Fall(), 0.8 * 45.0 * 4.0 * 5.0);
            Assert.AreEqual(all, Volume(), all * 1e-6);
            for (int i = 0; i < live.Count; i++) Assert.IsFalse(live[i].Anchored, "Nothing holds on to the floor");
        }

        [Test]
        public void ThePlaceOfASpotInTheHitDecidesItsSeed()
        {
            OverloadedTower(0, 3, 6, 9);
            Break(1);
            string first = Everything();
            OverloadedTower(0, 3, 6, 9);
            PillarBreak.Break(live, tooHeavy.AsArray(), pillars.AsArray(), check.Spots, Cracks, Graze, Smallest, 5u, 1, 1, broken);
            Assert.AreNotEqual(first, Everything(), "The second spot of a hit does not repeat the first");
        }

        // ----- Too small to break -----

        [Test]
        public void APillarTooSmallToBreakComesLooseWholeAndTheTopFalls()
        {
            AddBox(new float3(2f, 0f, 2f), new float3(2.4f, 0.4f, 2.4f), anchored: true, ChunkLevel.Shard);
            AddBox(new float3(2f, 0.4f, 2f), new float3(2.4f, 0.8f, 2.4f), level: ChunkLevel.Shard);
            // A top of separate blocks, as in a tower: one block of this size would shatter as a whole.
            for (int n = 0; n < 18; n++)
            {
                var at = new float3(2 * (n % 3), 0.8f + 2 * (n / 9), 2 * (n / 3 % 3));
                AddBox(at, at + 2f);
            }
            Assert.IsTrue(Find(100000.0, 1000.0));
            CollectionAssert.AreEqual(new[] { 0 }, pillars.AsArray().ToArray());
            double all = Volume();
            PillarBreakResult result = Break();
            Assert.AreEqual(all, Volume(), all * 1e-6);
            Assert.GreaterOrEqual(result.Whole, 1);
            CollectionAssert.Contains(broken.AsArray().ToArray(), 0);
            Assert.Greater(Fall(), 0.7 * all, "The top falls in one group");
        }

        [Test]
        public void WhenNothingInReachCanBreakNoSpotIsUsedUp()
        {
            Restart(0.005f);
            AddBox(new float3(0f, 0f, 0f), new float3(0.1f, 0.4f, 0.1f), anchored: true, ChunkLevel.Shard);
            AddBox(new float3(0f, 0.4f, 0f), new float3(0.45f, 0.8f, 0.45f), level: ChunkLevel.Shard);
            Assert.IsTrue(Find(5000.0, 1000.0));
            PillarBreakResult result = Break();
            Assert.AreEqual(0, result.Spots);
            Assert.AreEqual(0, result.Pieces);
            Assert.AreEqual(1, result.Whole);
            Assert.Greater(Fall(), 0.08);
        }

        // ----- Repeatable -----

        [Test]
        public void TheSameInputGivesTheSamePieces()
        {
            string first = null;
            for (int run = 0; run < 3; run++)
            {
                OverloadedTower(1, 4, 8);
                Break(seed: 77u);
                first ??= Everything();
                Assert.AreEqual(first, Everything());
            }
            OverloadedTower(1, 4, 8);
            Break(seed: 78u);
            Assert.AreNotEqual(first, Everything(), "Another seed, other cracks");
        }

        [Test]
        public void EverythingTooHeavyFallsWhateverIsLeftOfTheBase()
        {
            int most = 0;
            for (int gaps = 0; gaps < 40; gaps++)
            {
                var random = new HitRandom((uint)gaps + 1u);
                int[] keep = Enumerable.Range(0, 12).OrderBy(_ => random.NextDouble()).Take(1 + gaps % 4).ToArray();
                OverloadedTower(keep);
                double all = Volume();
                PillarBreakResult result = Break(seed: (uint)gaps + 9u);
                Assert.LessOrEqual(result.Spots, 6);
                Assert.Greater(result.Spots, 0);
                Assert.AreEqual(0, result.Whole);
                Assert.AreEqual(all, Volume(), all * 1e-6);
                Assert.Greater(Fall(), 0.85 * all, $"Slabs {string.Join(" ", keep)} left");
                most = math.max(most, result.Pieces);
            }
            TestContext.WriteLine($"Most pieces: {most}");
        }
    }
}
