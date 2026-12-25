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
    /// Checks which part of a structure is too heavy for the connections under it (load-bearing failure, slice L1): first on
    /// boxes that can be worked out by hand, then on the baseline tower with the real stone. No scene, no physics.
    /// </summary>
    public class LoadCheckTests
    {
        private const double Gravity = 9.81;

        private LiveChunks live;
        private Attachments holds;
        private LoadCheck check;
        private NativeList<int> tooHeavy, pillars;

        [SetUp]
        public void SetUp()
        {
            live = new LiveChunks();
            holds = new Attachments(0.05f);
            check = new LoadCheck();
            tooHeavy = new NativeList<int>(Allocator.Persistent);
            pillars = new NativeList<int>(Allocator.Persistent);
        }

        [TearDown]
        public void TearDown()
        {
            live.Dispose();
            holds.Dispose();
            check.Dispose();
            tooHeavy.Dispose();
            pillars.Dispose();
        }

        private void AddBox(float3 min, float3 max, bool anchored = false)
        {
            NativeArray<float3> corners = PieceChecks.Box(min, max);
            live.AddSlab(new Chunk { Id = live.NextId, ParentId = Chunk.NoParent, Anchored = anchored, CornerCount = 8 }, corners);
            corners.Dispose();
        }

        /// <summary>What is too heavy and what gives way, as text: "1 2 / 0". "" when it stands. A cubic metre weighs 1 N here.</summary>
        private string Find(double loadStrength)
        {
            holds.Update(live);
            bool found = check.Find(live, holds, 1.0, loadStrength, 1.0, tooHeavy, pillars);
            Assert.AreEqual(found, tooHeavy.Length > 0);
            Assert.AreEqual(found, pillars.Length > 0, "Something gives way whenever something is too heavy");
            return found ? string.Join(" ", tooHeavy.AsArray().ToArray()) + " / " + string.Join(" ", pillars.AsArray().ToArray()) : "";
        }

        [Test]
        public void AThinPillarGivesWayUnderWhatItCarries()
        {
            AddBox(new float3(2f, 0f, 2f), new float3(3f, 2f, 3f), anchored: true);   // 1 m2 thick, 2 N
            AddBox(new float3(0f, 2f, 0f), new float3(5f, 6f, 5f));                    // 100 N
            // The floor under the pillar carries 102 N, the top of the pillar 100 N.
            Assert.AreEqual("", Find(102.0));
            Assert.AreEqual("0 1 / 0", Find(101.0), "At the floor");
            Assert.AreEqual("0 1 / 0", Find(99.0), "And at its top");
        }

        [Test]
        public void ANeckOnAWideBaseGivesWayAndTheBaseStays()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(6f, 2f, 6f), anchored: true);
            AddBox(new float3(2f, 2f, 2f), new float3(3f, 4f, 3f));
            AddBox(new float3(0f, 4f, 0f), new float3(5f, 8f, 5f));
            Assert.AreEqual("1 2 / 1", Find(50.0));
        }

        /// <summary>Or the top comes to rest on what is left of its pillars, which carry nothing any more and so look sound.</summary>
        [Test]
        public void TheStumpsUnderBrokenNecksGiveWayToo()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(2f, 2f, 1f), anchored: true);   // 4 N, 2 m2 thick
            AddBox(new float3(3f, 0f, 4f), new float3(5f, 2f, 5f), anchored: true);
            AddBox(new float3(0f, 2f, 0f), new float3(1f, 3f, 1f));                    // necks, 1 m2
            AddBox(new float3(4f, 2f, 4f), new float3(5f, 3f, 5f));
            AddBox(new float3(0f, 3f, 0f), new float3(5f, 7f, 5f));                    // 100 N
            Assert.AreEqual("", Find(56.0));
            Assert.AreEqual("2 3 4 / 0 1 2 3", Find(30.0), "One stump alone carries 60 N, not 102");
        }

        [Test]
        public void ASliverCannotHoldABigBlockButASmallOne()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(2f, 10f, 2f), anchored: true);
            AddBox(new float3(2f, 5f, 0f), new float3(5f, 8f, 3f));      // 27 N against the side, touching over 6 m2
            Assert.AreEqual("", Find(30.0));
            live.Dispose();
            holds.Dispose();
            live = new LiveChunks();
            holds = new Attachments(0.05f);
            AddBox(new float3(0f, 0f, 0f), new float3(2f, 10f, 2f), anchored: true);
            AddBox(new float3(2f, 9.9f, 1f), new float3(5f, 12.9f, 4f));   // the same block, touching over 0.1 m2
            AddBox(new float3(2f, 9.8f, 0f), new float3(2.5f, 10f, 0.5f));   // 0.05 N, touching over 0.1 m2
            Assert.AreEqual("1 / 1", Find(30.0));
        }

        [Test]
        public void ABridgeUsesBothPillarsHoweverTheWeightLies()
        {
            // Pillars of 1 m2 and 2 m2, and a heavy block at the end above the small one.
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 1f, 1f), anchored: true);
            AddBox(new float3(8f, 0f, 0f), new float3(10f, 1f, 1f), anchored: true);
            for (int i = 0; i < 5; i++) AddBox(new float3(2 * i, 1f, 0f), new float3(2 * i + 2, 11f, 1f));   // 20 N each
            AddBox(new float3(0f, 11f, 0f), new float3(2f, 31f, 1f));   // 40 N
            // 143 N on 3 m2 in all: 47.7 N per m2 needed at the floor.
            Assert.AreEqual("", Find(48.0));
            Assert.AreEqual("0 1 2 3 4 5 6 7 / 0 1", Find(47.0), "Both give way, the whole bridge comes down");
        }

        [Test]
        public void OnlyTheOverloadedPartIsTooHeavy()
        {
            // A sound house beside a mushroom that touches nothing else.
            AddBox(new float3(0f, 0f, 0f), new float3(3f, 3f, 3f), anchored: true);
            AddBox(new float3(10f, 0f, 0f), new float3(10.5f, 8f, 0.5f), anchored: true);   // 2 N
            AddBox(new float3(9f, 8f, 0f), new float3(12f, 11f, 3f));                        // 27 N
            Assert.AreEqual("1 2 / 1", Find(20.0));
        }

        [Test]
        public void LoosePiecesAndMissingWeightCountForNothing()
        {
            AddBox(new float3(0f, 0f, 0f), new float3(1f, 10f, 1f), anchored: true);
            Assert.AreEqual("", Find(10.0), "Exactly enough holds");
            Assert.AreEqual("0 / 0", Find(9.0));
            holds.Update(live);
            Assert.IsFalse(check.Find(live, holds, 1.0, 0.001, 0.0, tooHeavy, pillars), "No gravity, no weight");
            using var none = new LiveChunks();
            Assert.IsFalse(check.Find(none, holds, 1.0, 1.0, 1.0, tooHeavy, pillars));
        }

        // ----- Compared with a much simpler, slower way -----

        /// <summary>
        /// For up to 10 chunks every possible part can be tried: a structure stands exactly when no part of it weighs more than all
        /// connections out of that part carry. The part that is found must be one of the most overloaded, and the smallest of those.
        /// </summary>
        [Test]
        public void TheAnswerIsTheSameAsTryingEveryPart()
        {
            var random = new HitRandom(4711u);
            int fell = 0, stood = 0;
            for (int round = 0; round < 60; round++)
            {
                live.Dispose();
                holds.Dispose();
                live = new LiveChunks();
                holds = new Attachments(0.05f);
                // A wall 3 wide and 3 high with random gaps and random widths.
                for (int y = 0; y < 3; y++)
                    for (int x = 0; x < 3; x++)
                    {
                        float deep = 0.2f + (float)random.NextDouble();
                        if (random.NextDouble() < 0.1) continue;
                        AddBox(new float3(x, y, 0f), new float3(x + 1, y + 1, deep), anchored: y == 0);
                    }
                double strength = 500.0 + 8000.0 * random.NextDouble();
                holds.Update(live);
                check.Find(live, holds, 1000.0, strength, 1.0, tooHeavy, pillars);
                string found = string.Join(" ", tooHeavy.AsArray().ToArray());

                int n = live.Count, best = 0;
                long most = 0;
                var weight = new long[n];
                var floor = new long[n];
                for (int i = 0; i < n; i++)
                {
                    weight[i] = (long)math.round(live.VolumeOf(i) * 1000.0);
                    floor[i] = live[i].Anchored ? (long)math.round(live.FloorArea(i) * strength) : 0;
                }
                for (int part = 1; part < 1 << n; part++)
                {
                    long extra = 0;
                    for (int i = 0; i < n; i++) if ((part >> i & 1) != 0) extra += weight[i] - floor[i];
                    foreach (Attachment a in holds.All)
                        if ((part >> live.IndexOf(a.A) & 1) != (part >> live.IndexOf(a.B) & 1)) extra -= (long)math.round(a.Area * strength);
                    if (extra > most || extra == most && extra > 0 && math.countbits(part) < math.countbits(best)) (most, best) = (extra, part);
                }
                string expected = string.Join(" ", Enumerable.Range(0, n).Where(i => (best >> i & 1) != 0).Select(i => live[i].Id));
                Assert.AreEqual(expected, found, $"Round {round}");
                if (best == 0) stood++;
                else fell++;
            }
            TestContext.WriteLine($"{fell} fell, {stood} stood");
            Assert.Greater(fell, 10);
            Assert.Greater(stood, 10);
        }

        // ----- The baseline tower -----

        private static DestructibleMaterial Stone =>
            AssetDatabase.LoadAssetAtPath<DestructibleMaterial>("Assets/_Project/Data/Materials/Stone.asset");

        /// <param name="keep">Which sides keep their slab in the lowest layer.</param>
        private bool TowerFalls(Func<int, bool> keep)
        {
            live.Dispose();
            holds.Dispose();
            live = new LiveChunks();
            holds = new Attachments(Stone.LeastHoldingArea);
            using var slabs = new NativeList<Chunk>(Allocator.Persistent);
            using var corners = new NativeList<float3>(Allocator.Persistent);
            TowerBuilder.Build(TowerShape.FromData(AssetDatabase.LoadAssetAtPath<TowerData>("Assets/_Project/Data/Towers/BaselineTower.asset")), slabs, corners);
            for (int i = 0; i < slabs.Length; i++) live.AddSlab(slabs[i], corners.AsArray());
            using var gone = new NativeList<int>(Allocator.Persistent);
            for (int side = 0; side < 12; side++) if (!keep(side)) gone.Add(side);
            live.Remove(gone.AsArray());
            holds.Update(live);
            var watch = Stopwatch.StartNew();
            bool falls = check.Find(live, holds, Stone.Density, Stone.LoadStrength, Gravity, tooHeavy, pillars);
            TestContext.WriteLine($"{12 - gone.Length} of 12 left: {(falls ? "falls" : "stands")}, {tooHeavy.Length} too heavy, " +
                                  $"{pillars.Length} give way, {watch.Elapsed.TotalMilliseconds:0.00} ms");
            return falls;
        }

        [Test]
        public void TheUntouchedTowerStands()
        {
            Assert.IsFalse(TowerFalls(_ => true));
            Assert.AreEqual(12.0 * math.tan(math.PI_DBL / 12.0) * 5.0, Enumerable.Range(0, live.Count).Sum(i => live.FloorArea(i)), 1e-3, "All of the base");
        }

        [Test]
        public void GapsAllAroundDropTheTopWhenAboutSixtyPercentOfTheBaseIsGone()
        {
            Assert.IsFalse(TowerFalls(s => s % 2 == 0), "Half left");
            Assert.IsFalse(TowerFalls(s => s % 5 == 0 || s == 3 || s == 8), "5 of 12 left, 42%");
            Assert.IsTrue(TowerFalls(s => s % 3 == 0), "4 of 12 left, 33%");
            Assert.AreEqual(172, tooHeavy.Length, "Everything above, and the pillars themselves");
            CollectionAssert.AreEqual(new[] { 0, 3, 6, 9 }, pillars.AsArray().ToArray());
            Assert.IsTrue(TowerFalls(s => s == 0), "One thin pillar");
            Assert.AreEqual(0.4, LoadCheck.ShareNeeded(20.0, Stone.Density, Gravity, Stone.LoadStrength), 0.005);
        }

        [Test]
        public void TheSameChunksGiveTheSameAnswer()
        {
            var first = new List<int>();
            for (int run = 0; run < 3; run++)
            {
                Assert.IsTrue(TowerFalls(s => s % 3 == 0));
                if (run == 0) first.AddRange(tooHeavy.AsArray().ToArray());
                else CollectionAssert.AreEqual(first, tooHeavy.AsArray().ToArray());
            }
        }
    }
}
