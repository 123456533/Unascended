using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks which part of a structure loses its balance (load-bearing failure, slice L3): first on boxes that can be worked
    /// out by hand, then against a much simpler way, then on the baseline tower. No scene, no physics.
    /// </summary>
    public class BalanceCheckTests
    {
        private LiveChunks live;
        private Attachments holds;
        private BalanceCheck check;
        private NativeList<int> tipping, crushed;
        private readonly List<(float3 min, float3 max)> boxes = new List<(float3, float3)>();

        [SetUp]
        public void SetUp()
        {
            check = new BalanceCheck();
            tipping = new NativeList<int>(Allocator.Persistent);
            crushed = new NativeList<int>(Allocator.Persistent);
            StartAgain();
        }

        [TearDown]
        public void TearDown()
        {
            live.Dispose();
            holds.Dispose();
            check.Dispose();
            tipping.Dispose();
            crushed.Dispose();
        }

        private void StartAgain(float leastArea = 0.05f)
        {
            live?.Dispose();
            holds?.Dispose();
            live = new LiveChunks();
            holds = new Attachments(leastArea);
            boxes.Clear();
        }

        private void AddBox(float3 min, float3 max)
        {
            NativeArray<float3> corners = PieceChecks.Box(min, max);
            live.AddSlab(new Chunk { Id = live.NextId, ParentId = Chunk.NoParent, Anchored = min.y == 0f, CornerCount = 8 }, corners);
            corners.Dispose();
            boxes.Add((min, max));
        }

        /// <summary>The chunks that tip, as text. "" when all is balanced.</summary>
        private string Find(double leastVolume = 0.0, double step = 0.5)
        {
            holds.Update(live);
            int parts = check.Find(live, holds, step, leastVolume, tipping, crushed);
            Assert.AreEqual(parts > 0, tipping.Length > 0);
            return string.Join(" ", tipping.AsArray().ToArray());
        }

        // ----- Boxes -----

        [TestCase(1f, "", "In the middle")]
        [TestCase(0.55f, "", "The center of mass is 5 cm inside the edge of the pillar")]
        [TestCase(0.5f, "", "Exactly above the edge: a tie stands")]
        [TestCase(0.45f, "1", "5 cm outside")]
        [TestCase(-0.5f, "1", "Far outside")]
        public void ABlockOnAPillarTipsWhenItsMiddleIsNotOverIt(float right, string expected, string why)
        {
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 4f, 1f));
            AddBox(new float3(right - 4f, 4f, 0f), new float3(right + 3f, 6f, 1f));   // its middle is at right - 0.5
            Assert.AreEqual(expected, Find(), why);
        }

        [Test]
        public void OnlyTheStonesAtTheEdgeItTipsOverAreCrushed()
        {
            // Three feet in a row under one end of a long beam. It tips over the last one. The fourth foot is too short and holds nothing.
            for (int x = 0; x < 3; x++) AddBox(new float3(x, 0f, 0f), new float3(x + 1f, 2f, 1f));
            AddBox(new float3(0f, 2f, 0f), new float3(20f, 4f, 1f));
            AddBox(new float3(8f, 0f, 0f), new float3(9f, 1.9f, 1f));
            Assert.AreEqual("3", Find());
            CollectionAssert.AreEqual(new[] { 2 }, crushed.AsArray().ToArray());
            OverloadedSpot spot = check.Spots.Single();
            Assert.AreEqual(2, spot.Chunk);
            Assert.AreEqual(0f, math.distance(new float3(2.5f, 2f, 0.5f), spot.Point), 1e-3f, "The middle of its top");

            // The same with a foot beyond the edge that touches the beam only with a sliver of 0.02 m2.
            AddBox(new float3(5f, 0f, 0.98f), new float3(6f, 2f, 1.98f));
            Assert.AreEqual("3", Find());
            CollectionAssert.AreEqual(new[] { 2, 5 }, crushed.AsArray().ToArray());
        }

        [Test]
        public void EachPartKnowsWhichWayItTips()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 4f, 1f));
            AddBox(new float3(-4f, 4f, 0f), new float3(1f, 6f, 1f));      // to the left
            AddBox(new float3(20f, 0f, 0f), new float3(21f, 4f, 1f));
            AddBox(new float3(20f, 4f, 0f), new float3(21f, 6f, 9f));     // forward
            Assert.AreEqual("1 3", Find());
            CollectionAssert.AreEqual(new[] { 0, 1 }, check.PartOfTipping.ToArray());
            Assert.AreEqual(0.0, math.distance(new double2(-1.0, 0.0), check.Parts[0].Way), 1e-6);
            Assert.AreEqual(0.0, math.distance(new double2(0.0, 1.0), check.Parts[1].Way), 1e-6);
            Assert.AreEqual(0.5, check.Parts[0].Height, 1e-6, "Its middle is at 5 m, and 4.5 m is the first height below that");
        }

        [Test]
        public void TwoFeetHoldWhatIsBetweenThem()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 2f, 1f));
            AddBox(new float3(9f, 0f, 0f), new float3(10f, 2f, 1f));
            AddBox(new float3(0f, 2f, 0f), new float3(10f, 4f, 1f));
            Assert.AreEqual("", Find(), "Nothing under the middle, but a foot on each side");
        }

        [Test]
        public void WhatStandsWellByItselfUnderTheBreakStays()
        {
            // A house with a mast on it, and a big block at the top of the mast, out to one side. A second mast is fine.
            AddBox(new float3(0f, 0f, 0f), new float3(10f, 4f, 10f));
            AddBox(new float3(4f, 4f, 4f), new float3(5f, 9f, 5f));
            AddBox(new float3(4f, 9f, 4f), new float3(9f, 12f, 5f));
            AddBox(new float3(8f, 4f, 8f), new float3(9f, 9f, 9f));
            Assert.AreEqual("2", Find());
        }

        [Test]
        public void TheWholeThingTipsFromTheFloorWhenOnlyItsFootIsTooSmall()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 1f, 1f));
            AddBox(new float3(0f, 1f, 0f), new float3(1f, 2f, 1f));
            AddBox(new float3(1f, 0.5f, 0f), new float3(4f, 1.5f, 1f));   // hangs on the side of both, 3 m3 beside 2 m3
            Assert.AreEqual("0 1 2", Find(leastVolume: 4.5), "Without the foot, the upper two are 4 m3 and skipped");
        }

        [Test]
        public void SmallPartsAreSkippedByTheDataValue()
        {
            // A ledge of 6 m3 on the side of a wall: only a side of it is held.
            AddBox(new float3(0f, 0f, 0f), new float3(10f, 10f, 2f));
            AddBox(new float3(4f, 8f, 2f), new float3(7f, 9f, 4f));
            Assert.AreEqual("", Find(leastVolume: 8.0));
            Assert.AreEqual("", Find(leastVolume: 6.01));
            Assert.AreEqual("1", Find(leastVolume: 5.99));
        }

        [Test]
        public void TwoPartsAtTheSameHeightTipTogether()
        {
            foreach (float x in new[] { 0f, 20f })
            {
                AddBox(new float3(x, 0f, 0f), new float3(x + 1f, 2f, 1f));
                AddBox(new float3(x, 2f, 0f), new float3(x + 5f, 4f, 1f));
            }
            AddBox(new float3(40f, 0f, 0f), new float3(41f, 4f, 1f));
            holds.Update(live);
            Assert.AreEqual(2, check.Find(live, holds, 0.5, 0.0, tipping, crushed));
            CollectionAssert.AreEqual(new[] { 1, 3 }, tipping.AsArray().ToArray());
        }

        [Test]
        public void NothingAndNonsenseDoNoHarm()
        {
            Assert.AreEqual("", Find());
            Assert.Throws<ArgumentOutOfRangeException>(() => check.Find(live, holds, 0.0, 0.0, tipping, crushed));
            Assert.Throws<ArgumentOutOfRangeException>(() => check.Find(live, holds, double.NaN, 0.0, tipping, crushed));
        }

        // ----- Compared with a much simpler, slower way -----

        /// <summary>
        /// Random piles of boxes. The simple way works from the boxes only: flood fill above every height, and a center of mass is
        /// outside when, seen in one of 3,600 directions, every contact lies on the other side.
        /// </summary>
        [Test]
        public void TheAnswerIsTheSameAsTheSimpleWay()
        {
            var random = new HitRandom(4711u);
            int tipped = 0, stood = 0, tooClose = 0;
            for (int round = 0; round < 300; round++)
            {
                StartAgain();
                // Up to three boxes per layer, on a grid so they never overlap, each on or beside one that is there already.
                var there = new bool[3];
                for (int y = 0; y < 5; y++)
                    for (int x = 0; x < 3; x++)
                    {
                        float left = 2f * x + (random.NextDouble() < 0.6 ? 0f : (float)random.NextDouble());
                        bool below = y == 0 || there[x], beside = x > 0 && there[x - 1] && left == 2f * x;
                        there[x] = random.NextDouble() > 0.35 && (below || beside);
                        if (!there[x]) continue;
                        AddBox(new float3(left, y, (float)random.NextDouble()), new float3(2f * x + 2f, y + 1, 1.5f + (float)random.NextDouble()));
                    }
                if (!Simple(0.5, 1.5, out string expected))
                {
                    tooClose++;
                    continue;
                }
                Assert.AreEqual(expected, Find(1.5), $"Round {round}");
                if (expected == "") stood++;
                else tipped++;
            }
            TestContext.WriteLine($"{tipped} tipped, {stood} stood, {tooClose} too close to tell");
            Assert.Greater(tipped, 50);
            Assert.Greater(stood, 50);
            Assert.Less(tooClose, 15);
        }

        private bool Simple(double step, double leastVolume, out string answer)
        {
            answer = "";
            double3 Size(int i) => boxes[i].max - (double3)boxes[i].min;
            double Volume(int i) => Size(i).x * Size(i).y * Size(i).z;
            // Where two boxes touch, from above, or null.
            double4? Touch(int a, int b)
            {
                double3 low = math.max(boxes[a].min, boxes[b].min), high = math.min(boxes[a].max, boxes[b].max), over = high - low;
                if (math.any(over < 0.0)) return null;
                double area = over.x == 0.0 ? over.y * over.z : over.y == 0.0 ? over.x * over.z : over.x * over.y;
                return area < 0.05 ? null : new double4(low.xz, high.xz);
            }
            for (double height = 10.0; height >= 0.0; height -= step)
            {
                var open = Enumerable.Range(0, boxes.Count).Where(i => (boxes[i].min.y + boxes[i].max.y) / 2f > height).ToList();
                var falls = new List<int>();
                while (open.Count > 0)
                {
                    var part = new List<int> { open[0] };
                    open.RemoveAt(0);
                    for (int p = 0; p < part.Count; p++)
                    {
                        part.AddRange(open.Where(o => Touch(part[p], o) != null));
                        open.RemoveAll(part.Contains);
                    }
                    double volume = part.Sum(Volume);
                    if (volume < leastVolume) continue;
                    double x = part.Sum(i => Volume(i) * (boxes[i].min.x + (double)boxes[i].max.x) / 2.0) / volume;
                    double z = part.Sum(i => Volume(i) * (boxes[i].min.z + (double)boxes[i].max.z) / 2.0) / volume;
                    var contacts = new List<double4>();
                    foreach (int i in part)
                    {
                        if (boxes[i].min.y == 0f) contacts.Add(new double4(boxes[i].min.xz, boxes[i].max.xz));
                        for (int o = 0; o < boxes.Count; o++) if (!part.Contains(o) && Touch(i, o) is { } t) contacts.Add(t);
                    }
                    if (contacts.Count == 0) return false;   // in the air: the check is never asked about that
                    double least = double.MaxValue;
                    for (int d = 0; d < 3600; d++)
                    {
                        double c = math.cos(d * math.PI_DBL / 1800.0), s = math.sin(d * math.PI_DBL / 1800.0);
                        least = math.min(least, contacts.Max(t => math.max((t.x - x) * c, (t.z - x) * c) + math.max((t.y - z) * s, (t.w - z) * s)));
                    }
                    if (math.abs(least + BalanceCheck.EdgeTolerance) < 1e-3) return false;
                    if (least < -BalanceCheck.EdgeTolerance) falls.AddRange(part);
                }
                if (falls.Count == 0) continue;
                falls.Sort();
                answer = string.Join(" ", falls);
                return true;
            }
            return true;
        }

        // ----- The baseline tower -----

        private static T Load<T>(string file) where T : UnityEngine.Object => AssetDatabase.LoadAssetAtPath<T>($"Assets/_Project/Data/{file}.asset");

        /// <param name="keep">Which sides keep their slab in the lowest layer.</param>
        private int TowerTips(Func<int, bool> keep)
        {
            var stone = Load<DestructibleMaterial>("Materials/Stone");
            var fracture = Load<FractureData>("Fracture/BaselineFracture");
            StartAgain(stone.LeastHoldingArea);
            using var slabs = new NativeList<Chunk>(Allocator.Persistent);
            using var corners = new NativeList<float3>(Allocator.Persistent);
            TowerBuilder.Build(TowerShape.FromData(Load<TowerData>("Towers/BaselineTower")), slabs, corners);
            for (int i = 0; i < slabs.Length; i++) live.AddSlab(slabs[i], corners.AsArray());
            using var gone = new NativeList<int>(Allocator.Persistent);
            for (int side = 0; side < 12; side++) if (!keep(side)) gone.Add(side);
            live.Remove(gone.AsArray());
            holds.Update(live);
            var watch = Stopwatch.StartNew();
            int parts = check.Find(live, holds, fracture.BalanceStep, fracture.BalanceLeastVolume, tipping, crushed);
            TestContext.WriteLine($"{12 - gone.Length} of 12 left: {parts} tip, {tipping.Length} chunks, {watch.Elapsed.TotalMilliseconds:0.00} ms");
            return parts;
        }

        [Test]
        public void TheUntouchedTowerIsBalanced() => Assert.AreEqual(0, TowerTips(_ => true));

        [Test]
        public void ATowerCutFromOneSideTipsWhenMoreThanHalfOfItsBaseIsGone([Range(0, 11)] int from)
        {
            bool Keep(int side, int count) => (side - from + 12) % 12 < count;
            for (int count = 6; count < 12; count++) Assert.AreEqual(0, TowerTips(s => Keep(s, count)), $"{count} of 12 left");
            for (int count = 5; count > 0; count--)
            {
                Assert.AreEqual(1, TowerTips(s => Keep(s, count)), $"{count} of 12 left");
                CollectionAssert.AreEqual(Enumerable.Range(12, 168), tipping.AsArray().ToArray(), "Everything above. What is left of the base stays");
                CollectionAssert.AreEqual(new[] { from, (from + count - 1) % 12 }.Distinct().OrderBy(i => i), crushed.AsArray().ToArray(), "Both ends of what is left");
            }
        }

        [Test]
        public void GapsSpreadAllAroundNeverTipIt()
        {
            Assert.AreEqual(0, TowerTips(s => s % 2 == 0));
            Assert.AreEqual(0, TowerTips(s => s % 3 == 0));
            Assert.AreEqual(0, TowerTips(s => s % 4 == 0), "Three feet are enough. If they carry it is up to the load check");
        }

        [Test]
        public void TheSameChunksGiveTheSameAnswer()
        {
            int[] first = null;
            for (int run = 0; run < 3; run++)
            {
                Assert.AreEqual(1, TowerTips(s => s < 4));
                first ??= tipping.AsArray().ToArray();
                CollectionAssert.AreEqual(first, tipping.AsArray().ToArray());
            }
        }
    }
}
