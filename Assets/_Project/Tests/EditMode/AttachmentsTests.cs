using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the attachment graph and what falls (Step 4 slice 4a1): first on simple boxes, then on the baseline
    /// tower. No scene, no rendering, no physics.
    /// </summary>
    public class AttachmentsTests
    {
        private const float LeastArea = 0.05f;   // owner decision (tune), as in Stone.asset
        private static readonly FractureAmounts Tier4 = new FractureAmounts(2.5f, 30, 1);

        private LiveChunks live;
        private Attachments holds;
        private NativeList<int> ids, broken;
        private NativeList<int2> groups;

        [SetUp]
        public void SetUp()
        {
            live = new LiveChunks();
            holds = new Attachments(LeastArea);
            ids = new NativeList<int>(Allocator.Persistent);
            broken = new NativeList<int>(Allocator.Persistent);
            groups = new NativeList<int2>(Allocator.Persistent);
        }

        [TearDown]
        public void TearDown()
        {
            live.Dispose();
            holds.Dispose();
            ids.Dispose();
            broken.Dispose();
            groups.Dispose();
        }

        private void AddBox(float3 min, float3 max, bool anchored = false)
        {
            NativeArray<float3> corners = PieceChecks.Box(min, max);
            live.AddSlab(new Chunk { Id = live.NextId, ParentId = Chunk.NoParent, Anchored = anchored, CornerCount = 8 }, corners);
            corners.Dispose();
        }

        /// <summary>What falls now, as text: "2 3 | 5" is two groups.</summary>
        private string Falling()
        {
            holds.Update(live);
            holds.FindFalling(live, ids, groups);
            return string.Join(" | ", groups.AsArray().ToArray()
                .Select(g => string.Join(" ", ids.AsArray().GetSubArray(g.x, g.y).ToArray())));
        }

        [TestCase(0.049f, false)]
        [TestCase(0.051f, true)]
        public void BoxesHoldOnlyWhenTheyTouchEnough(float overlap, bool held)
        {
            AddBox(0f, 1f, anchored: true);
            AddBox(new float3(1f - overlap, 1f, 0f), new float3(2f - overlap, 2f, 1f));   // 1 m deep, so overlap = area
            Assert.AreEqual(held ? "" : "1", Falling());
            Assert.AreEqual(held ? 1 : 0, holds.All.Length);
            if (held) Assert.AreEqual(overlap, holds.All[0].Area, 1e-5f);
        }

        [Test]
        public void BoxesWithAGapOrOnlyAnEdgeInCommonDoNotHold()
        {
            AddBox(0f, 1f, anchored: true);
            AddBox(new float3(0f, 1.001f, 0f), new float3(1f, 2f, 1f));   // 1 mm gap
            AddBox(new float3(1f, 1f, 0f), new float3(2f, 1.0005f, 1f));   // edge only
            Assert.AreEqual("1 | 2", Falling());
        }

        [Test]
        public void ABridgeFallsAsOneGroupOnlyWhenBothPillarsAreGone()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 2f, 1f), anchored: true);
            AddBox(new float3(4f, 0f, 0f), new float3(5f, 2f, 1f), anchored: true);
            for (int i = 0; i < 5; i++) AddBox(new float3(i, 2f, 0f), new float3(i + 1, 3f, 1f));
            Assert.AreEqual("", Falling());
            Remove(0);
            Assert.AreEqual("", Falling(), "The other pillar still holds it");
            Remove(1);
            Assert.AreEqual("2 3 4 5 6", Falling());
            Remove(4);
            Assert.AreEqual("2 3 | 5 6", Falling(), "Two separate groups");
        }

        private void Remove(params int[] gone)
        {
            using var list = new NativeArray<int>(gone, Allocator.Temp);
            live.Remove(list);
        }

        [Test]
        public void RemovingAChunkThatDoesNotExistChangesNothing()
        {
            AddBox(0f, 1f);
            Assert.Throws<ArgumentException>(() => Remove(0, 7));
            Assert.AreEqual(1, live.Count);
        }

        [Test]
        public void FallenChunksKeepTheirShapesUntilForgotten()
        {
            AddBox(0f, 1f, anchored: true);
            AddBox(new float3(0f, 5f, 0f), new float3(2f, 6f, 3f));
            Remove(1);
            Assert.AreEqual(-1, live.IndexOf(1));
            Assert.AreEqual(0, live.FallenIndexOf(1));
            Assert.AreEqual(-1, live.FallenIndexOf(0));
            Assert.AreEqual(6.0, live.FallenVolume(0), 1e-6);
            live.ForgetFallen();
            Assert.AreEqual(-1, live.FallenIndexOf(1));
            Assert.AreEqual(2, live.NextId, "Numbers are never reused");
        }

        [Test]
        public void PiecesThatFellAreFoundOnlyWhenAskedFor()
        {
            BuildTower();
            var hit = new float3(0f, 9f, 3f);
            live.BreakAround(50, hit, Tier4, 0.05f, 0.5f, 77u, broken);
            Assert.IsTrue(live.WasBroken(50));
            using var all = new NativeList<int>(Allocator.Persistent);
            using var some = new NativeList<int>(Allocator.Persistent);
            live.PiecesOf(50, all);
            int atHit = live.PieceAt(50, hit);
            Falling();
            live.Remove(ids.AsArray());

            live.PiecesOf(50, some);
            Assert.Less(some.Length, all.Length);
            foreach (int id in some) Assert.GreaterOrEqual(live.IndexOf(id), 0);
            live.PiecesOf(50, some, withFallen: true);
            CollectionAssert.AreEqual(all.AsArray().ToArray(), some.AsArray().ToArray());
            Assert.AreEqual(atHit, live.PieceAt(50, hit), "Nothing has moved yet");
            Assert.GreaterOrEqual(live.FallenIndexOf(atHit), 0);
            Assert.IsFalse(live.WasBroken(atHit));
        }

        // ----- The baseline tower -----

        private void BuildTower()
        {
            live.Dispose();
            holds.Dispose();
            live = new LiveChunks();
            holds = new Attachments(LeastArea);
            AddTower(live, anchored: true);
        }

        private static void AddTower(LiveChunks to, bool anchored)
        {
            using var slabs = new NativeList<Chunk>(Allocator.Persistent);
            using var corners = new NativeList<float3>(Allocator.Persistent);
            TowerBuilder.Build(new TowerShape
            {
                Height = 20f, OuterWidth = 6f, Sides = 12, WallThickness = 1f, Layers = 10,
                SlabsPerSideEvenLayers = 1, SlabsPerSideOddLayers = 2,
            }, slabs, corners);
            for (int i = 0; i < slabs.Length; i++)
            {
                Chunk slab = slabs[i];
                slab.Anchored &= anchored;
                to.AddSlab(slab, corners.AsArray());
            }
        }

        /// <summary>
        /// Shoots level at the tower's middle from one side: a hit on the first chunk in the way, then what falls is
        /// taken out. Returns the biggest group that fell (its lowest number, size and volume).
        /// </summary>
        private (int first, int size, double volume) Shoot(float degrees, float height, uint seed, List<string> log = null,
            bool nearSideOnly = false)
        {
            math.sincos(math.radians(degrees), out float sin, out float cos);
            double3 from = new float3(10f * sin, height, 10f * cos), along = new float3(-sin, 0f, -cos);
            int target = -1;
            double nearest = double.MaxValue;
            for (int i = 0; i < live.Count; i++)
            {
                if (!RayMeets(i, from, along, out double at) || at >= nearest) continue;
                nearest = at;
                target = live[i].Id;
            }
            if (target < 0 || nearSideOnly && nearest > 10.0) return default;   // went through a hole to the far side
            live.BreakAround(target, (float3)(from + along * nearest), Tier4, 0.05f, 0.5f, seed, broken);

            double before = PieceChecks.TotalVolume(live.Shapes), fell = 0.0;
            string falling = Falling();
            log?.Add(falling);
            (int first, int size, double volume) biggest = default;
            foreach (int2 g in groups.AsArray())
            {
                double volume = 0.0;
                for (int k = 0; k < g.y; k++) volume += PieceChecks.Volume(live.Shapes, live.IndexOf(ids[g.x + k]));
                fell += volume;
                if (volume > biggest.volume) biggest = (ids[g.x], g.y, volume);
            }
            live.Remove(ids.AsArray());
            Assert.AreEqual(before, PieceChecks.TotalVolume(live.Shapes) + fell, before * 1e-6, "Standing + fallen = all");
            Assert.AreEqual("", Falling(), "What still stands is held up");
            return biggest;
        }

        private bool RayMeets(int chunk, double3 from, double3 along, out double enter)
        {
            enter = 0.0;
            double leave = double.MaxValue;
            ConvexPieces p = live.Shapes;
            ConvexPiece info = p.Pieces[chunk];
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = p.Faces[info.FaceStart + f];
                double3 onFace = p.Corners[info.CornerStart + p.Loops[face.LoopStart]];
                double speed = math.dot((double3)face.Normal, along), gap = math.dot((double3)face.Normal, onFace - from);
                if (math.abs(speed) < 1e-12)
                {
                    if (gap < 0.0) return false;
                }
                else if (speed < 0.0) enter = math.max(enter, gap / speed);
                else leave = math.min(leave, gap / speed);
            }
            return enter < leave;
        }

        [Test]
        public void TheUntouchedTowerIsOneGroupAndNothingFalls()
        {
            BuildTower();
            Assert.AreEqual("", Falling());

            // Without its anchors it is one group of 180.
            using var free = new LiveChunks();
            using var graph = new Attachments(LeastArea);
            AddTower(free, anchored: false);
            graph.Update(free);
            graph.FindFalling(free, ids, groups);
            Assert.AreEqual(1, groups.Length);
            Assert.AreEqual(180, ids.Length);
            Assert.AreEqual(holds.All.Length, graph.All.Length);
        }

        /// <summary>Goes round the base until the top comes off. Returns the shots used, or 0 if it never did.</summary>
        private int CutTheBase(uint save, float keepDegrees, out (int first, int size, double volume) top, List<string> log = null)
        {
            top = default;
            const float step = 30f;
            int shots = 0;
            for (int round = 0; round < 3; round++)
            {
                for (float degrees = 0f; degrees < 360f - keepDegrees; degrees += step)
                {
                    var fell = Shoot(degrees + round * 10f, 1.5f, HitSeed.For(save, shots++), log, keepDegrees > 0f);
                    if (fell.volume > top.volume) top = fell;
                    if (top.volume > 100.0) return shots;
                }
            }
            return 0;
        }

        [Test]
        public void CuttingTheBaseDropsTheTopAsOneGroup([Values(1u, 2u, 3u, 4u, 5u)] uint save)
        {
            BuildTower();
            int shots = CutTheBase(save, 0f, out var top);
            TestContext.WriteLine($"Save {save}: {shots} shots, top is {top.size} chunks, {top.volume:0} m3 of 322, " +
                                  $"{live.Count} chunks still stand");
            Assert.Greater(shots, 0, "The top never came off");
            Assert.Greater(top.volume, 200.0, "The whole top falls together");
        }

        [Test]
        public void OnePillarLeftKeepsTheTopUp([Values(1u, 2u, 3u)] uint save)
        {
            BuildTower();
            int shots = CutTheBase(save, 120f, out var top);
            TestContext.WriteLine($"Save {save}: biggest group that fell {top.volume:0.0} m3");
            Assert.AreEqual(0, shots);
            Assert.IsTrue(Enumerable.Range(0, live.Count).Any(i => live.Shapes.Corners[live.Shapes.Pieces[i].CornerStart].y > 17f));
        }

        [Test]
        public void SmallPiecesComeLooseAndLeftoversStay()
        {
            BuildTower();
            Shoot(0f, 9f, 77u);
            foreach (int2 g in groups.AsArray()) Assert.AreEqual(1, g.y);
            BuildTower();
            live.BreakAround(50, new float3(0f, 9f, 3f), Tier4, 0.05f, 0.5f, 77u, broken);
            string falling = Falling();
            int loose = 0, leftovers = 0;
            for (int i = 0; i < live.Count; i++)
            {
                if (live[i].Id < 180) continue;
                if (live[i].Loose)
                {
                    loose++;
                    Assert.IsFalse(live[i].PartOfWall);
                    CollectionAssert.Contains(falling.Split(new[] { " | " }, StringSplitOptions.None), live[i].Id.ToString());
                }
                else leftovers++;
            }
            TestContext.WriteLine($"{loose} loose, {leftovers} leftovers, {ids.Length} fall in {groups.Length} groups");
            Assert.Greater(loose, 10);
            Assert.Greater(leftovers, 5);
        }

        /// <summary>
        /// Every bit of a chunk's surface either touches another chunk or is the tower's own outside. So all surfaces
        /// together are twice the touching areas plus the untouched tower's outside. A missed or doubled contact shows.
        /// </summary>
        [Test]
        public void NoContactIsMissedOrCountedTwice()
        {
            BuildTower();
            double outside = Surface() - 2.0 * Contacts();
            Assert.Greater(outside, 100.0);
            live.BreakAround(50, new float3(0f, 9f, 3f), Tier4, 0.05f, 0.5f, 77u, broken);
            live.BreakAround(live.PieceAt(50, new float3(0.5f, 9f, 3f)), new float3(0.5f, 9f, 3f), Tier4, 0.05f, 0.5f, 78u, broken);
            live.BreakAround(0, live.Shapes.Corners[0], Tier4, 0.05f, 0.5f, 79u, broken);
            double surface = Surface(), contacts = Contacts();
            TestContext.WriteLine($"{live.Count} chunks: surface {surface:0.000} m2, contacts {contacts:0.000} m2, " +
                                  $"outside {surface - 2.0 * contacts:0.000} m2 (untouched tower {outside:0.000})");
            Assert.AreEqual(outside, surface - 2.0 * contacts, 0.05, "0.05 m2 is the least area that holds");
        }

        private double Surface() => PieceChecks.Area(live.Shapes, true) + PieceChecks.Area(live.Shapes, false);

        private double Contacts()
        {
            double sum = 0.0;
            for (int i = 0; i < live.Count; i++)
                for (int j = 0; j < i; j++) sum += holds.TouchingArea(live.Shapes, j, i);
            return sum;
        }

        [Test]
        public void ALeftoverWithNoSupportFalls()
        {
            // Break the wall, then take away everything but one leftover and the floor slabs.
            BuildTower();
            live.BreakAround(50, new float3(0f, 9f, 3f), Tier4, 0.05f, 0.5f, 77u, broken);
            int leftover = Enumerable.Range(0, live.Count).Where(i => live[i].PartOfWall).Select(i => live[i].Id).First();
            Remove(Enumerable.Range(0, live.Count).Where(i => !live[i].Anchored && live[i].Id != leftover)
                .Select(i => live[i].Id).ToArray());
            Assert.AreEqual(leftover.ToString(), Falling());
        }

        [Test]
        public void UpdatingAfterEachHitEqualsStartingOver()
        {
            BuildTower();
            double slowest = 0.0;
            for (int n = 0; n < 12; n++)
            {
                Shoot(n * 47f, 1.5f + n * 1.4f, HitSeed.For(9u, n));
                live.BreakAround(live[live.Count - 1].Id, live.Shapes.Corners[live.Shapes.Corners.Length - 1], Tier4, 0.05f, 0.5f,
                    HitSeed.For(10u, n), broken);
                long start = Stopwatch.GetTimestamp();
                string falling = Falling();
                slowest = math.max(slowest, (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
                using var fresh = new Attachments(LeastArea);
                fresh.Update(live);
                string Text(Attachments a) => string.Join(";", a.All.ToArray().OrderBy(x => x.A).ThenBy(x => x.B).Select(x => $"{x.A}-{x.B}:{x.Area}"));
                Assert.AreEqual(Text(fresh), Text(holds));
                Assert.AreEqual(falling, Falling(), "Asking twice changes nothing");
                live.Remove(ids.AsArray());
            }
            TestContext.WriteLine($"Slowest update and search: {slowest:0.00} ms ({live.Count} chunks, {holds.All.Length} attachments)");
        }

        [Test]
        public void TheSameHitsGiveTheSameGroups()
        {
            List<string> Run(uint save)
            {
                BuildTower();
                var log = new List<string>();
                CutTheBase(save, 0f, out _, log);
                return log;
            }
            List<string> first = Run(1u);
            CollectionAssert.AreEqual(first, Run(1u));
            CollectionAssert.AreNotEqual(first, Run(2u), "Another save seed breaks differently");
        }
    }
}
