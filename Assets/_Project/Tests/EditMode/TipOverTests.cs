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
    /// Checks that the real tower tips over when it is cut from one side (load-bearing failure, slice L3), and which way. Runs
    /// Unity's physics step by step, without Play mode. The sums are in BalanceCheckTests.
    /// </summary>
    public class TipOverTests
    {
        private const string Data = "Assets/_Project/Data/";
        private const float Step = 0.02f;   // as in the project's Time settings
        private readonly List<GameObject> hosts = new List<GameObject>();
        private TowerSpawner spawner;
        private DestructibleStructure tower;
        private SimulationMode oldMode;
        private int lastShot;
        private static IcicleSpellData Icicle => Load<IcicleSpellData>("Spells/Icicle");

        [SetUp]
        public void SetUp()
        {
            oldMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            spawner = Make();
            Spawn();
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
            Physics.simulationMode = oldMode;
            // Otherwise Unity writes the project's physics settings file again, though nothing in it changed.
            EditorUtility.ClearDirty(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset")[0]);
        }

        private void Spawn()
        {
            spawner.Spawn();
            tower = spawner.Structure;
            tower.MostBodies = int.MaxValue;   // so all that falls can be counted
        }

        private static T Load<T>(string file) where T : Object => AssetDatabase.LoadAssetAtPath<T>(Data + file + ".asset");

        private TowerSpawner Make()
        {
            var host = new GameObject("TipOverTests tower");
            hosts.Add(host);
            var made = host.AddComponent<TowerSpawner>();
            var so = new SerializedObject(made);
            so.FindProperty("tower").objectReferenceValue = Load<TowerData>("Towers/BaselineTower");
            so.FindProperty("fracture").objectReferenceValue = Load<FractureData>("Fracture/BaselineFracture");
            so.FindProperty("budgets").objectReferenceValue = Load<DestructionBudgets>("Budgets/BaselineBudgets");
            foreach ((string field, string file) in new[]
                { ("slabMaterial", "StoneExterior"), ("interiorMaterial", "StoneInterior"), ("floorMaterial", "FloorPlaceholder") })
                so.FindProperty(field).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/Art/Materials/{file}.mat");
            so.ApplyModifiedPropertiesWithoutUndo();
            return made;
        }

        /// <summary>Takes whole slabs away, as if they had never been there.</summary>
        private void TakeAway(IEnumerable<int> slabs)
        {
            using var ids = new NativeArray<int>(slabs.ToArray(), Allocator.Temp);
            foreach (int id in ids) tower.ObjectFor(id).SetActive(false);
            tower.Live.Remove(ids);
        }

        /// <summary>A weak hit high up: only the moment of looking.</summary>
        private static BreakResult Look(DestructibleStructure at, int chunk = 130)
        {
            Assert.IsTrue(at.TryBreak(chunk, at.ObjectFor(chunk).transform.localPosition, 1, 5u, out BreakResult result));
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

        /// <summary>Which way a side faces. Side 0 faces +X, the next ones follow toward +Z.</summary>
        private static Vector3 Way(float side) => new Vector3(math.cos(side * math.PI / 6f), 0f, math.sin(side * math.PI / 6f));

        private void Simulate(float time)
        {
            for (float t = 0f; t < time; t += Step)
            {
                tower.TendLoosePieces(Step);
                Physics.Simulate(Step);
            }
        }

        /// <summary>Lets the biggest body fall until its center of mass has dropped 3 m, at most 8 s. Returns how far it went.</summary>
        private Vector3 LetFall(out float seconds)
        {
            Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
            Assert.Greater(top.mass, 0.6f * 322f * 2500f, "More than 60% of the tower in one body");
            Vector3 start = top.worldCenterOfMass;
            for (seconds = 0f; start.y - top.worldCenterOfMass.y < 3f && seconds < 8f; seconds += Step)
            {
                tower.TendLoosePieces(Step);
                Physics.Simulate(Step);
            }
            return top.worldCenterOfMass - start;
        }

        [Test]
        public void FiveOfTwelveOnOneSideTipsTowardTheMissingSide([Values(0, 4, 9)] int from)
        {
            double all = Volume(tower.Live);
            int[] gone = Enumerable.Range(from + 5, 7).Select(s => s % 12).ToArray();
            double missing = gone.Sum(i => tower.Live.VolumeOf(i));
            TakeAway(gone);
            BreakResult result = Look(tower);
            Assert.AreEqual(1, result.TippedCount);
            Assert.AreEqual(0, result.GaveWayCount, "The rest could carry it");
            Assert.Greater(result.LargestFall, 160);
            Assert.IsTrue(new[] { 1, 2, 3 }.All(i => tower.Live.IndexOf((from + i) % 12) >= 0), "The middle stumps stay");
            Assert.AreEqual(2, result.Pillars.Spots, "Those at the edge it tips over are crushed");
            Assert.AreEqual(tower.Live.Count, result.ChunksNow);

            tower.FinishBuilding();
            Assert.AreEqual(result.FallenCount, tower.Fallen.Count);
            Assert.AreEqual(all - missing, Volume(tower.Live) + Volume(tower.Fallen) + tower.Dissolved.Volume, all * 1e-6, "Nothing lost");
            Vector3 moved = LetFall(out float seconds), open = Way(from + 8);
            Assert.Less(moved.y, -2.9f, "It hangs");
            moved.y = 0f;
            TestContext.WriteLine($"Down 3 m after {seconds:0.0} s, went {moved}");
            Assert.Greater(Vector3.Dot(moved.normalized, open), 0.9f, "Toward the middle of the gap");
            Assert.Greater(moved.magnitude, 1f);
        }

        [Test]
        public void EightOfTwelveAndTheUntouchedTowerStand()
        {
            Assert.AreEqual(0, Look(tower).TippedCount);
            Assert.Greater(tower.Live.Count, 175);
            Spawn();
            TakeAway(new[] { 2, 3, 4, 5 });
            BreakResult result = Look(tower);
            Assert.AreEqual((0, 0), (result.TippedCount, result.GaveWayCount));
            Assert.Greater(tower.Live.Count, 170);
        }

        /// <summary>One and a half slabs stick out at the top, held only at one end.</summary>
        [Test]
        public void ASmallLedgeStaysAndTheDataValueDecides([Values(8f, 1f)] float least)
        {
            FractureData copy = Object.Instantiate(Load<FractureData>("Fracture/BaselineFracture"));
            var so = new SerializedObject(copy);
            Assert.AreEqual(8f, so.FindProperty("balanceLeastVolume").floatValue, "In the data file");
            Assert.AreEqual(0.5f, so.FindProperty("balanceStep").floatValue, "In the data file");
            so.FindProperty("balanceLeastVolume").floatValue = least;
            so.ApplyModifiedPropertiesWithoutUndo();
            var use = new SerializedObject(spawner);
            use.FindProperty("fracture").objectReferenceValue = copy;
            use.ApplyModifiedPropertiesWithoutUndo();
            Spawn();
            // The top layer is 156 to 179, two per side, on 144 to 155. Left of it: 157 on 144, and 158 and 159 over the gap of 145.
            TakeAway(Enumerable.Range(156, 24).Except(new[] { 157, 158, 159 }).Append(145));
            BreakResult result = Look(tower, 50);
            Assert.AreEqual(least == 8f ? 0 : 1, result.TippedCount);
            Assert.AreEqual(least == 8f, new[] { 157, 158, 159 }.All(id => tower.Live.IndexOf(id) >= 0));
            Assert.Greater(tower.Live.Count, 145);
            spawner.Clear();
            Object.DestroyImmediate(copy);
        }

        // ----- Real hits -----

        /// <summary>Tier 3 hits low on one side, from the middle of it outward, until most of the tower came off. Every one meets sound wall.</summary>
        private List<BreakResult> CutOneSide(DestructibleStructure at, uint save, int side, int first = 0, int end = 20, bool slowly = false, float secondsBetween = 0f, int tier = 3)
        {
            var results = new List<BreakResult>();
            for (int shot = first; shot < end; shot++)
            {
                // 0, 1, -1, 2, -2 and so on, a third of a side apart, first at 1 m and then at 0.4 m.
                float turn = (shot % 10 + 1) / 2 * (shot % 2 == 0 ? -0.6f : 0.6f);
                Vector3 outward = Way(side + turn), from = 20f * outward + (shot < 10 ? 1f : 0.4f) * Vector3.up;
                // Only the near wall: through a hole the shot would hit the far side.
                if (!at.RaycastStanding(from, -outward, 18.5f, out RaycastHit hit)) continue;
                if (!DestructibleStructure.ApplyHit(new HitLog(HitSeed.For(save, shot)), hit.collider.GetComponent<ImpactTarget>(), 0.25f * tier, tier, hit.point,
                        -outward, out _, out BreakResult result, Icicle.MassForPower(0.25f * tier), Icicle.FlightSpeed, Icicle.EvaporationForPower(0.25f * tier))) continue;
                results.Add(result);
                lastShot = shot;
                if (!slowly) at.FinishBuilding();
                else for (int frame = 1; at.IsBuilding; frame++) at.ContinueBuilding(Time.frameCount + frame);
                if (result.LargestFall > 100) break;
                Simulate(secondsBetween);
            }
            return results;
        }

        /// <summary>
        /// Every cut tips, and it falls toward the cut. Now and then the top jams on the rubble of the crushed edge (4 of 84 cuts
        /// when this was built), and physics is not exactly repeatable, so one of the eight may.
        /// </summary>
        [Test]
        public void RealHitsOnOneSideTipItThatWay([Values(0, 5)] int side)
        {
            int jammed = 0;
            for (uint save = 1; save <= 8; save++)
            {
                Spawn();
                List<BreakResult> hits = CutOneSide(tower, save, side, secondsBetween: 0.5f);
                BreakResult last = hits.Last();
                Assert.Greater(last.LargestFall, 100, $"Save {save}");
                Assert.AreEqual(1, last.TippedCount, $"Save {save}");
                Vector3 moved = LetFall(out float seconds);
                bool down = moved.y < -2.9f;
                moved.y = 0f;
                TestContext.WriteLine($"Save {save}: {hits.Count} hits, {last.LargestFall} chunks fall, {tower.Live.Count} stand, " +
                                      (down ? $"down 3 m after {seconds:0.0} s, {Vector3.Angle(moved, Way(side)):0} degrees off" : "jammed"));
                if (!down) jammed++;
                else Assert.Less(Vector3.Angle(moved, Way(side)), 60f, $"Save {save}: toward the side that was cut");
            }
            Assert.LessOrEqual(jammed, 1);
        }

        [Test]
        public void TheSameHitsGiveTheSameFallHoweverThePiecesAreBuiltAndAfterSaveAndLoad()
        {
            int hits = CutOneSide(tower, 1u, 0).Count;
            int tips = lastShot;
            string expected = Everything(tower);
            Assert.Greater(hits, 1);

            Spawn();
            Assert.AreEqual(hits, CutOneSide(tower, 1u, 0, slowly: true).Count);
            Assert.AreEqual(expected, Everything(tower), "Spread over frames");

            // Save just before the hit that tips it. Compare what stands: debris is not in saves.
            string standing = expected.Substring(0, expected.IndexOf("--"));
            Spawn();
            CutOneSide(tower, 1u, 0, end: tips);
            string json = spawner.TakeSnapshot(new HitLog(1u)).ToJson();
            TowerSpawner loaded = Make();
            loaded.Load(StructureSnapshot.FromJson(json));
            loaded.Structure.MostBodies = int.MaxValue;
            spawner.Clear();   // both towers stand in the same place
            BreakResult last = CutOneSide(loaded.Structure, 1u, 0, first: tips).Single();
            Assert.AreEqual(1, last.TippedCount);
            string now = Everything(loaded.Structure);
            Assert.AreEqual(standing, now.Substring(0, now.IndexOf("--")), "After loading");
        }

        [Test]
        public void AnUnbalancedSaveStandsUntilTheNextHit()
        {
            TakeAway(Enumerable.Range(5, 7));
            string json = spawner.TakeSnapshot(new HitLog(1u)).ToJson();
            TowerSpawner loaded = Make();
            loaded.Load(StructureSnapshot.FromJson(json));
            loaded.Structure.MostBodies = int.MaxValue;
            Assert.AreEqual(173, loaded.Structure.Live.Count);
            Assert.AreEqual(0, loaded.Structure.Fallen.Count);
            Assert.AreEqual(1, Look(loaded.Structure).TippedCount);
            Look(tower);
            Assert.AreEqual(Everything(tower), Everything(loaded.Structure), "The same as without saving");
        }

        [Test]
        public void TheReadoutSaysBalance()
        {
            Assert.AreEqual("Load: falls below 40% of the base   gave way: balance", BaselineCaster.DescribeLoad(0.4, 0, tipped: 1));
            Assert.AreEqual("Load: falls below 40% of the base   gave way: overload (2), balance\n   cracked at 1 spot into 20 pieces",
                BaselineCaster.DescribeLoad(0.4, 2, new PillarBreakResult { Spots = 1, Pieces = 20 }, 1));
        }
    }
}
