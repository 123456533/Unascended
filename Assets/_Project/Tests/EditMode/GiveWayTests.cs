using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks that overloaded pillars give way in the real tower (load-bearing failure, slice L1): the top falls when too little of
    /// the base is left, nothing is lost, and it is the same every time. Without Play mode. The sums are in LoadCheckTests.
    /// </summary>
    public class GiveWayTests
    {
        private const string Data = "Assets/_Project/Data/";
        private readonly List<GameObject> hosts = new List<GameObject>();
        private TowerSpawner spawner;
        private DestructibleStructure tower;

        [SetUp]
        public void SetUp()
        {
            spawner = Make();
            spawner.Spawn();
            tower = spawner.Structure;
            tower.MostBodies = int.MaxValue;   // so all that falls can be counted
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject host in hosts)
            {
                host.GetComponent<TowerSpawner>().Clear();
                Object.DestroyImmediate(host);
            }
            hosts.Clear();
        }

        private TowerSpawner Make()
        {
            var host = new GameObject("GiveWayTests tower");
            hosts.Add(host);
            var made = host.AddComponent<TowerSpawner>();
            var so = new SerializedObject(made);
            so.FindProperty("tower").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TowerData>(Data + "Towers/BaselineTower.asset");
            so.FindProperty("fracture").objectReferenceValue = AssetDatabase.LoadAssetAtPath<FractureData>(Data + "Fracture/BaselineFracture.asset");
            so.FindProperty("budgets").objectReferenceValue = AssetDatabase.LoadAssetAtPath<DestructionBudgets>(Data + "Budgets/BaselineBudgets.asset");
            foreach ((string field, string file) in new[]
                { ("slabMaterial", "StoneExterior"), ("interiorMaterial", "StoneInterior"), ("floorMaterial", "FloorPlaceholder") })
                so.FindProperty(field).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/Art/Materials/{file}.mat");
            so.ApplyModifiedPropertiesWithoutUndo();
            return made;
        }

        /// <summary>Takes whole slabs of the lowest layer away, as if they had never been there.</summary>
        private static void TakeAway(DestructibleStructure from, params int[] slabs)
        {
            foreach (int id in slabs) from.ObjectFor(id).SetActive(false);
            using var ids = new NativeArray<int>(slabs, Allocator.Temp);
            from.Live.Remove(ids);
        }

        private static BreakResult Hit(DestructibleStructure structure, int chunk, int tier, uint seed)
        {
            Assert.IsTrue(structure.TryBreak(chunk, structure.ObjectFor(chunk).transform.localPosition, tier, seed, out BreakResult result));
            return result;
        }

        private static double Volume(LiveChunks list) => Enumerable.Range(0, list.Count).Sum(i => list.VolumeOf(i));

        /// <summary>Everything that stands or fell, as text.</summary>
        private static string Everything(DestructibleStructure s)
        {
            string List(LiveChunks l) => string.Join("\n", Enumerable.Range(0, l.Count).Select(i =>
                $"{l[i].Id} {l[i].Body} {l[i].Loose} " + string.Join(" ", Enumerable.Range(0, l.Shapes.Pieces[i].CornerCount)
                    .Select(c => { float3 p = l.Shapes.Corners[l.Shapes.Pieces[i].CornerStart + c]; return $"{p.x:R} {p.y:R} {p.z:R}"; }))));
            return List(s.Live) + "\n--\n" + List(s.Fallen);
        }

        private static readonly int[] KeepEveryThird = { 1, 2, 4, 5, 7, 8, 10, 11 };

        [Test]
        public void AHitHighUpBringsNothingElseDown([Values(1, 4)] int tier)
        {
            BreakResult result = Hit(tower, 120, tier, 5u);
            Assert.AreEqual(0, result.GaveWayCount);
            Assert.Greater(tower.Live.Count, 150);
        }

        [Test]
        public void ThePillarsSnapAndTheTopFallsAsOneBody()
        {
            double all = Volume(tower.Live), gone = KeepEveryThird.Sum(i => tower.Live.VolumeOf(i));
            TakeAway(tower, KeepEveryThird);
            BreakResult result = Hit(tower, 170, 1, 5u);   // a weak hit at the top is only the moment of looking
            Assert.AreEqual(4, result.GaveWayCount);
            Assert.AreEqual(4, result.Pillars.Spots);
            Assert.AreEqual(0, result.Pillars.Whole);
            Assert.Greater(result.PieceCount, 32, "The pillars', and those of the hit");
            Assert.AreEqual(0, tower.Live.Count, "Nothing was left to stand on");
            Assert.Greater(result.LargestFall, 150);
            Assert.IsTrue(new[] { 0, 3, 6, 9 }.All(tower.Live.WasBroken));

            tower.FinishBuilding();
            Assert.IsFalse(tower.IsBuilding);
            Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
            Assert.Greater(top.mass, 0.85f * 2500f * (float)(all - gone), "One big body");
            Assert.AreEqual(all - gone, Volume(tower.Fallen) + tower.Dissolved.Volume, all * 1e-6, "Nothing lost");
            Assert.AreEqual(result.FallenCount, tower.Fallen.Count);
            for (int i = 0; i < tower.Fallen.Count; i++) Assert.IsNotNull(tower.ObjectFor(tower.Fallen[i].Id), $"Chunk {tower.Fallen[i].Id}");
            Assert.AreEqual(0, spawner.TowerRoot.GetComponentsInChildren<Collider>().Length, "No old object left in the air");
        }

        [Test]
        public void FiveOfTwelveStillHold()
        {
            TakeAway(tower, 1, 2, 4, 6, 7, 9, 11);
            Assert.AreEqual(0, Hit(tower, 170, 1, 5u).GaveWayCount);
            Assert.Greater(tower.Live.Count, 165);
        }

        [Test]
        public void TheRestIsCheckedAgainUntilItHolds([Values(1u, 2u, 3u)] uint save)
        {
            // Real hits all over the lower half until the top is down. After each one, what stands must carry itself.
            var stone = AssetDatabase.LoadAssetAtPath<DestructibleMaterial>(Data + "Materials/Stone.asset");
            double all = Volume(tower.Live);
            using var check = new LoadCheck();
            using var heavy = new NativeList<int>(Allocator.Persistent);
            using var pillars = new NativeList<int>(Allocator.Persistent);
            using var ids = new NativeList<int>(Allocator.Persistent);
            using var groups = new NativeList<int2>(Allocator.Persistent);
            int gaveWay = 0, hits = 0;
            for (; hits < 60 && tower.Live.Count > 0; hits++)
            {
                int low = Enumerable.Range(0, tower.Live.Count).Count(i => tower.Live[i].Id < 90);
                int chunk = tower.Live[(hits * 37 + (int)save) % math.max(1, low)].Id;
                if (!tower.TryBreak(chunk, tower.ObjectFor(chunk).transform.localPosition, 1 + hits % 4, HitSeed.For(save, hits), out BreakResult result)) continue;
                tower.FinishBuilding();
                gaveWay += result.GaveWayCount;
                Assert.AreEqual(all, Volume(tower.Live) + Volume(tower.Fallen) + tower.Dissolved.Volume, all * 1e-5, $"Hit {hits}: nothing lost");
                tower.Holds.Update(tower.Live);
                tower.Holds.FindFalling(tower.Live, ids, groups);
                Assert.AreEqual(0, ids.Length, $"Hit {hits}: all connected");
                Assert.IsFalse(check.Find(tower.Live, tower.Holds, stone.Density, stone.LoadStrength, Physics.gravity.magnitude, heavy, pillars), $"Hit {hits}");
                for (int i = 0; i < tower.Live.Count; i++) Assert.AreEqual(0, tower.Live[i].Side, "The mark never stays on what stands, so saves need not hold it");
            }
            TestContext.WriteLine($"Save {save}: {hits} hits, {gaveWay} gave way, {tower.Live.Count} chunks stand");
            Assert.Greater(gaveWay, 0);
        }

        [Test]
        public void TheSameHitGivesTheSameFallHoweverThePiecesAreBuilt()
        {
            string first = null;
            for (int run = 0; run < 3; run++)
            {
                TowerSpawner other = Make();
                other.Spawn();
                other.Structure.MostBodies = int.MaxValue;
                TakeAway(other.Structure, KeepEveryThird);
                Hit(other.Structure, 170, 1, 5u);
                if (run == 0) other.Structure.FinishBuilding();
                else for (int frame = 1; other.Structure.IsBuilding; frame++) other.Structure.ContinueBuilding(Time.frameCount + frame);
                string now = Everything(other.Structure);
                first ??= now;
                Assert.AreEqual(first, now, $"Run {run}");
                other.Clear();
            }
        }

        /// <summary>As in Play mode (slice L4): what gives way waits for the next frame. A second hit in between changes nothing.</summary>
        [Test]
        public void GivingWayInTheNextFrameLeavesTheSameTowerAlsoWithAHitInBetween()
        {
            var results = new List<string>();
            foreach (string way in new[] { "at once", "next frame", "hit in between" })
            {
                TowerSpawner other = Make();
                other.Spawn();
                DestructibleStructure s = other.Structure;
                s.MostBodies = int.MaxValue;
                s.GivesWayInNextFrame = way != "at once";
                var log = new HitLog(7u);
                TakeAway(s, 1, 2, 4, 5, 7, 8);   // four pillars and two more: the first hit takes some of them
                ImpactTarget foot = s.ObjectFor(9).GetComponent<ImpactTarget>(), upper = s.ObjectFor(12).GetComponent<ImpactTarget>();
                Vector3 at = foot.transform.position, above = upper.transform.position;
                Assert.IsTrue(DestructibleStructure.ApplyHit(log, foot, 1f, 4, at, Vector3.forward, out _, out BreakResult first, 1000f, 40f));
                Assert.IsTrue(s.IsBuilding);
                if (way == "next frame")
                {
                    Assert.AreEqual(0, first.GaveWayCount + first.TippedCount, "Not yet");
                    s.ContinueBuilding(Time.frameCount);
                    Assert.AreEqual(0, s.LastHitBreak.GaveWayCount + s.LastHitBreak.TippedCount, "Not in the frame of the hit");
                    s.ContinueBuilding(Time.frameCount + 1);
                }
                if (way != "hit in between")
                {
                    Assert.Greater(s.LastHitBreak.GaveWayCount + s.LastHitBreak.TippedCount, 0, way);
                    Assert.Greater(s.LastHitBreak.LargestFall, 100, way);
                }
                Assert.IsTrue(DestructibleStructure.ApplyHit(log, upper, 1f, 4, above, Vector3.forward, out _, out _, 1000f, 40f));
                s.FinishBuilding();
                BreakResult last = s.LastHitBreak;
                results.Add($"{last.PieceCount} {last.BrokenCount} {last.FallenCount} {last.BodiesNow}\n" + Everything(s));
                other.Clear();
            }
            Assert.AreEqual(results[0], results[1]);
            Assert.AreEqual(results[0], results[2]);
        }

        /// <summary>Owner decision: loading checks nothing, so an overloaded tower from an older save stands until its next hit.</summary>
        [Test]
        public void AnOverloadedSaveStandsUntilTheNextHitThatBreaksSomething()
        {
            TakeAway(tower, KeepEveryThird);
            var log = new HitLog(12345u);
            string json = spawner.TakeSnapshot(log).ToJson();
            TowerSpawner loaded = Make();
            loaded.Load(StructureSnapshot.FromJson(json));
            loaded.Structure.MostBodies = int.MaxValue;
            Assert.AreEqual(172, loaded.Structure.Live.Count);
            Assert.AreEqual(0, loaded.Structure.Fallen.Count);
            Assert.AreEqual(json, loaded.TakeSnapshot(log).ToJson());

            Assert.AreEqual(4, Hit(loaded.Structure, 170, 1, 5u).GaveWayCount);
            Hit(tower, 170, 1, 5u);
            Assert.AreEqual(Everything(tower), Everything(loaded.Structure), "The same as without saving");
        }

        [Test]
        public void TheCapHoldsWhenTheTopFalls()
        {
            tower.MostBodies = 10;
            TakeAway(tower, KeepEveryThird);
            Hit(tower, 170, 4, 5u);
            tower.FinishBuilding();
            Assert.LessOrEqual(tower.Bodies.Count, 10);
            Assert.Greater(tower.Bodies.Max(b => b.mass), 500000f, "The top goes last");
        }

        /// <summary>Slice L2: at most so many spots per hit, over all rounds of looking together, whatever the limit is.</summary>
        [Test]
        public void NoHitCracksMoreSpotsThanTheLimit([Values(0, 1, 2, 6)] int most)
        {
            var original = AssetDatabase.LoadAssetAtPath<FractureData>(Data + "Fracture/BaselineFracture.asset");
            FractureData copy = Object.Instantiate(original);
            var so = new SerializedObject(copy);
            Assert.AreEqual(6, so.FindProperty("mostPillarSpots").intValue, "In the data file");
            so.FindProperty("mostPillarSpots").intValue = most;
            so.ApplyModifiedPropertiesWithoutUndo();
            var use = new SerializedObject(spawner);
            use.FindProperty("fracture").objectReferenceValue = copy;
            use.ApplyModifiedPropertiesWithoutUndo();
            foreach (int[] gone in new[] { KeepEveryThird, new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, new[] { 0, 1, 3, 4, 6, 7, 9, 10, 11 } })
            {
                spawner.Spawn();
                tower = spawner.Structure;
                tower.MostBodies = int.MaxValue;
                TakeAway(tower, gone);
                double all = Volume(tower.Live);
                BreakResult result = Hit(tower, 170, 1, 5u);
                Assert.LessOrEqual(result.Pillars.Spots, most);
                Assert.Greater(result.GaveWayCount, 0);
                Assert.Greater(result.LargestFall, 140, "The top falls anyway");
                tower.FinishBuilding();
                Assert.AreEqual(all, Volume(tower.Live) + Volume(tower.Fallen) + tower.Dissolved.Volume, all * 1e-6, "Nothing lost");
            }
            spawner.Clear();
            Object.DestroyImmediate(copy);
        }

        [Test]
        public void ReadoutShowsTheShareAndWhatGaveWay()
        {
            Assert.AreEqual(0.4, tower.BaseShareNeeded, 0.005);
            Assert.AreEqual("Load: falls below 40% of the base", BaselineCaster.DescribeLoad(tower.BaseShareNeeded, 0));
            Assert.AreEqual("Load: falls below 25% of the base   gave way: overload (4)", BaselineCaster.DescribeLoad(0.25, 4));
            Assert.AreEqual("Load: falls below 25% of the base   gave way: overload (4)\n   cracked at 4 spots into 70 pieces",
                BaselineCaster.DescribeLoad(0.25, 4, new PillarBreakResult { Spots = 4, Pieces = 70 }));
            Assert.AreEqual("Load: falls below 25% of the base   gave way: overload (2)\n   cracked at 1 spot into 20 pieces, 1 came loose whole",
                BaselineCaster.DescribeLoad(0.25, 2, new PillarBreakResult { Spots = 1, Pieces = 20, Whole = 1 }));
        }
    }
}
