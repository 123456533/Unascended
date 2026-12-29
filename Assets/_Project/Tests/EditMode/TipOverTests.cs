using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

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
                { ("slabMaterial", "Stone"), ("floorMaterial", "FloorPlaceholder") })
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
        private Vector3 LetFall(out float seconds) => LetFall(out seconds, out _);

        /// <param name="began">Which way it went first, when it had moved 25 cm sideways. Rubble has hardly turned it yet then. Zero: it never did.</param>
        private Vector3 LetFall(out float seconds, out Vector3 began)
        {
            Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
            Assert.Greater(top.mass, 0.6f * 322f * 2500f, "More than 60% of the tower in one body");
            Vector3 start = top.worldCenterOfMass;
            began = Vector3.zero;
            for (seconds = 0f; start.y - top.worldCenterOfMass.y < 3f && seconds < 8f; seconds += Step)
            {
                tower.TendLoosePieces(Step);
                Physics.Simulate(Step);
                Vector3 aside = top.worldCenterOfMass - start;
                aside.y = 0f;
                if (began == Vector3.zero && aside.magnitude > 0.25f) began = aside;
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

        /// <summary>
        /// Without the push, a heavy top now and then stayed up in Unity's physics though nothing sound held it (owner decision
        /// 2026-12-29). Physics does not run here.
        /// </summary>
        [Test]
        public void WhatTipsIsPushedThatWayAndKeptAwakeUntilItIsOnItsWay()
        {
            TakeAway(Enumerable.Range(5, 7));
            Look(tower);
            tower.TendLoosePieces(Step);
            Assert.AreEqual(0, tower.TipPushes, "Not before it is let go");
            tower.FinishBuilding();
            Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
            float Along() => Vector3.Dot(top.linearVelocity, Way(8));

            tower.TendLoosePieces(Step);
            Assert.AreEqual(1, tower.TipPushes);
            Assert.AreEqual(0.5f, Along(), 1e-3f, "As in the data file");
            Assert.AreEqual(0.5f, top.linearVelocity.magnitude, 1e-2f, "Straight toward the gap");
            Assert.Greater(Vector3.Dot(top.angularVelocity, Vector3.Cross(Vector3.up, Way(8))), 0.02f, "It leans that way");
            Assert.IsTrue(tower.Bodies.All(b => b == top || b.linearVelocity == Vector3.zero), "Nothing else is pushed");

            top.linearVelocity = top.angularVelocity = Vector3.zero;
            top.Sleep();
            tower.TendLoosePieces(Step);
            Assert.IsFalse(top.IsSleeping());
            Assert.AreEqual(0f, Along(), 1e-6f, "Not again so soon");
            tower.TendLoosePieces(0.5f);
            Assert.AreEqual((2, 0.5f), (tower.TipPushes, Mathf.Round(Along() * 1000f) / 1000f));

            top.linearVelocity = 3f * Way(8);
            tower.TendLoosePieces(0.5f);
            Assert.AreEqual((2, 3f), (tower.TipPushes, Mathf.Round(Along() * 1000f) / 1000f), "Fast enough by itself");

            top.position = top.transform.position += 1.1f * Vector3.down;
            Physics.SyncTransforms();
            top.linearVelocity = Vector3.zero;
            for (int i = 0; i < 5; i++) tower.TendLoosePieces(0.5f);
            Assert.AreEqual((2, 0f), (tower.TipPushes, top.linearVelocity.magnitude), "On its way: left alone");
        }

        [Test]
        public void ATopThatStaysUpIsLeftAloneAfterTenPushes()
        {
            TakeAway(Enumerable.Range(5, 7));
            Look(tower);
            tower.FinishBuilding();
            Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
            for (int i = 0; i < 30; i++)
            {
                top.linearVelocity = top.angularVelocity = Vector3.zero;   // as if something held it
                tower.TendLoosePieces(0.5f);
            }
            Assert.AreEqual(10, tower.TipPushes);
            top.Sleep();
            tower.TendLoosePieces(0.5f);
            Assert.IsTrue(top.IsSleeping());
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
        private List<BreakResult> CutOneSide(DestructibleStructure at, uint save, int side, int first = 0, int end = 20, bool slowly = false, float secondsBetween = 0f, int tier = 3,
            Action looking = null, Action<BreakResult> after = null)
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
                looking?.Invoke();
                lastShot = shot;
                if (!slowly) at.FinishBuilding();
                else for (int frame = 1; at.IsBuilding; frame++) at.ContinueBuilding(Time.frameCount + frame);
                result = at.LastHitBreak;   // complete now, with what gave way
                results.Add(result);
                after?.Invoke(result);
                if (result.LargestFall > 100) break;
                Simulate(secondsBetween);
            }
            return results;
        }

        /// <summary>The middle of a chunk's volume times its volume, and the volume: four-cornered solids from the first corner.</summary>
        private static (double3 weighed, double volume) Weigh(in ConvexPieces p, int piece)
        {
            ConvexPiece info = p.Pieces[piece];
            double3 origin = p.Corners[info.CornerStart], weighed = double3.zero;
            double volume = 0.0;
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = p.Faces[info.FaceStart + f];
                var loop = new double3[face.LoopCount];
                for (int k = 0; k < loop.Length; k++) loop[k] = p.Corners[info.CornerStart + p.Loops[face.LoopStart + k]] - origin;
                for (int k = 1; k + 1 < loop.Length; k++)
                {
                    double one = math.dot(loop[0], math.cross(loop[k], loop[k + 1])) / 6.0;
                    volume += one;
                    weighed += one * (loop[0] + loop[k] + loop[k + 1]) / 4.0;
                }
            }
            return (weighed + origin * volume, volume);
        }

        // ----- Real hits: the decision -----

        /// <summary>A part that must tip, worked out by <see cref="WhatMustTip"/>.</summary>
        private sealed class Tip
        {
            public HashSet<int> Chunks;     // what lets go
            public double Volume;
            public double2 Way;             // where its center of mass lies, seen from the nearest edge of what holds it
            public double Edge;             // how far that edge is from the center of mass, along the way. Below 0: it is not held there
            public HashSet<int> EdgeStones; // what holds it at that edge
        }

        /// <summary>
        /// Which parts lose their balance, worked out in a much simpler and slower way than <see cref="BalanceCheck"/>: at every
        /// height from the top down, follow the attachments to find each part above it, then look along 720 directions for one in
        /// which everything that holds the part lies behind its center of mass.
        /// </summary>
        private static List<Tip> WhatMustTip(DestructibleStructure at)
        {
            FractureData fracture = Load<FractureData>("Fracture/BaselineFracture");
            LiveChunks live = at.Live;
            int count = live.Count;
            var middle = new double[count];
            var volume = new double[count];
            var weighed = new double3[count];
            // Who holds whom, and over which corners. -1 is the floor.
            var holds = Enumerable.Range(0, count).Select(_ => new List<(int other, double2[] corners)>()).ToArray();
            using var corners = new NativeList<double3>(Allocator.Temp);
            double2[] Take()
            {
                double2[] taken = corners.AsArray().ToArray().Select(c => c.xz).ToArray();
                corners.Clear();
                return taken;
            }
            for (int i = 0; i < count; i++)
            {
                ConvexPiece info = live.Shapes.Pieces[i];
                double[] heights = Enumerable.Range(0, info.CornerCount).Select(c => (double)live.Shapes.Corners[info.CornerStart + c].y).ToArray();
                middle[i] = (heights.Min() + heights.Max()) / 2.0;
                (weighed[i], volume[i]) = Weigh(live.Shapes, i);
                if (live[i].Loose || !live[i].Anchored) continue;
                live.FloorArea(i, out _, corners);
                holds[i].Add((-1, Take()));
            }
            foreach (Attachment hold in at.Holds.All)
            {
                int a = live.IndexOf(hold.A), b = live.IndexOf(hold.B);
                if (a < 0 || b < 0 || live[a].Loose || live[b].Loose) continue;   // what just fell is still listed
                at.Holds.TouchingArea(live.Shapes, math.min(a, b), math.max(a, b), out _, corners);
                double2[] touching = Take();
                holds[a].Add((b, touching));
                holds[b].Add((a, touching));
            }

            var tips = new List<Tip>();
            for (double height = math.ceil(middle.Max() / fracture.BalanceStep) * fracture.BalanceStep; height >= 0.0 && tips.Count == 0; height -= fracture.BalanceStep)
            {
                var open = new HashSet<int>(Enumerable.Range(0, count).Where(i => !live[i].Loose && middle[i] > height));
                while (open.Count > 0)
                {
                    var part = new List<int> { open.First() };
                    open.Remove(part[0]);
                    for (int p = 0; p < part.Count; p++)
                        foreach ((int other, _) in holds[part[p]])
                            if (open.Remove(other)) part.Add(other);
                    double all = part.Sum(i => volume[i]);
                    if (all < fracture.BalanceLeastVolume) continue;
                    var inside = new HashSet<int>(part);
                    double2 center = part.Aggregate(double3.zero, (sum, i) => sum + weighed[i]).xz / all;
                    var held = part.SelectMany(i => holds[i].Where(h => !inside.Contains(h.other)).Select(h => (stone: h.other < 0 ? i : h.other, h.corners))).ToArray();
                    double2[] points = held.SelectMany(h => h.corners).Select(c => c - center).ToArray();
                    double edge = double.MaxValue;
                    double2 way = default;
                    for (int d = 0; d < 720; d++)
                    {
                        var look = new double2(math.cos(d * math.PI_DBL / 360.0), math.sin(d * math.PI_DBL / 360.0));
                        double reach = points.Max(c => math.dot(c, look));
                        if (reach >= edge) continue;
                        edge = reach;
                        way = look;
                    }
                    Assert.Greater(math.abs(edge + BalanceCheck.EdgeTolerance), 1e-4, "Too close to tell. Use other hits");
                    if (edge > -BalanceCheck.EdgeTolerance) continue;
                    tips.Add(new Tip
                    {
                        Chunks = new HashSet<int>(part.Select(i => live[i].Id)), Volume = all, Way = way, Edge = edge,
                        EdgeStones = new HashSet<int>(held.Where(h => h.corners.Any(c => math.dot(c - center, way) >= edge - 1e-3)).Select(h => live[h.stone].Id)),
                    });
                }
            }
            return tips;
        }

        /// <summary>The chunks among these that the floor holds up, directly or through each other.</summary>
        private static HashSet<int> HeldUp(HashSet<int> among, IEnumerable<int> feet, (int a, int b)[] holds)
        {
            var held = new HashSet<int>(feet.Where(among.Contains));
            for (int before = -1; before < held.Count;)
            {
                before = held.Count;
                foreach ((int a, int b) in holds)
                    if (among.Contains(a) && among.Contains(b) && (held.Contains(a) || held.Contains(b))) { held.Add(a); held.Add(b); }
            }
            return held;
        }

        /// <summary>
        /// What must hold for every cut, whatever the physics does afterwards: the part that lets go is exactly the one that is out of
        /// balance, it is out of balance toward the cut, the stones at the edge it tips over are crushed, and nothing else comes
        /// down that is still held up. Every hit before that tips nothing. No physics runs here, so every run gives the same.
        /// </summary>
        [Test]
        public void RealHitsOnOneSideLetGoOfWhatIsOutOfBalanceTowardThatSide([Values(0, 5)] int side)
        {
            double all = Volume(tower.Live);
            for (uint save = 1; save <= 8; save++)
            {
                Spawn();
                tower.GivesWayInNextFrame = true;   // as in the game, so the test can look between the hit and what gives way
                List<Tip> tips = null;
                HashSet<int> before = null;
                int[] feet = null;
                (int, int)[] holds = null;
                int tipped = 0;
                CutOneSide(tower, save, side, looking: () =>
                {
                    tips = WhatMustTip(tower);
                    LiveChunk[] stood = Enumerable.Range(0, tower.Live.Count).Select(i => tower.Live[i]).ToArray();
                    before = new HashSet<int>(stood.Select(c => c.Id));
                    feet = stood.Where(c => c.Anchored).Select(c => c.Id).ToArray();
                    holds = tower.Holds.All.ToArray().Select(h => (h.A, h.B)).ToArray();
                }, after: result =>
                {
                    string name = $"Save {save}, shot {lastShot}";
                    Assert.AreEqual(0, result.GaveWayCount, $"{name}: what is left can carry it, so only balance decides");
                    Assert.AreEqual(tips.Count, result.TippedCount, name);
                    CollectionAssert.IsEmpty(WhatMustTip(tower), $"{name}: what stands now is balanced");
                    if (tips.Count == 0) return;
                    tipped++;
                    Tip tip = tips.Single();
                    var stands = new HashSet<int>(Enumerable.Range(0, tower.Live.Count).Select(i => tower.Live[i].Id));
                    int[] crushed = before.Where(id => !tip.Chunks.Contains(id) && tower.Live.WasBroken(id)).ToArray();
                    float off = Vector3.Angle(new Vector3((float)tip.Way.x, 0f, (float)tip.Way.y), Way(side));
                    TestContext.WriteLine($"{name}: {tip.Chunks.Count} chunks tip, {-tip.Edge:0.00} m out of balance, {off:0} degrees off, " +
                                          $"{crushed.Length} stones crushed ({tip.EdgeStones.Count} at the very edge), {stands.Count} stand");
                    Assert.Greater(tip.Volume, 0.6 * all, $"{name}: the top");
                    Assert.Less(off, 45f, $"{name}: out of balance toward the cut");
                    CollectionAssert.IsEmpty(tip.Chunks.Intersect(stands), $"{name}: all of the part let go");
                    CollectionAssert.IsSubsetOf(tip.EdgeStones, crushed, $"{name}: the edge it tips over is crushed");
                    HashSet<int> sound = HeldUp(new HashSet<int>(before.Except(tip.Chunks).Except(crushed)), feet, holds);
                    CollectionAssert.IsSubsetOf(sound, stands, $"{name}: sound stones that still have a way to the floor stay");
                });
                Assert.AreEqual(1, tipped, $"Save {save}");
            }
        }

        // ----- Real hits: the fall -----

        /// <summary>
        /// The same cuts, and then physics, which is not exactly repeatable in Unity:
        /// - A top that comes down must set off toward the cut. Rubble can turn it aside later (by up to 70 degrees), so only the start counts.
        /// - A top that jams must not have moved away from the cut. The test above shows that nothing sound holds it on that side.
        /// - At most one of the eight may jam. With the push (see WhatTipsIsPushedThatWayAndKeptAwakeUntilItIsOnItsWay) none of 560 cuts did,
        ///   without it 28. So one is possible but rare, and two in one series would mean that something is broken.
        /// </summary>
        [Test]
        public void RealHitsOnOneSideTipItThatWay([Values(0, 5)] int side)
        {
            const int cuts = 8;
            int jammed = 0;
            for (uint save = 1; save <= cuts; save++)
            {
                Spawn();
                List<BreakResult> hits = CutOneSide(tower, save, side, secondsBetween: 0.5f);
                BreakResult last = hits.Last();
                Assert.Greater(last.LargestFall, 100, $"Save {save}");
                Assert.AreEqual(1, last.TippedCount, $"Save {save}");
                Vector3 moved = LetFall(out float seconds, out Vector3 began);
                string what = $"Save {save}: {hits.Count} hits, {last.LargestFall} chunks fall, {tower.Live.Count} stand, ";
                if (moved.y > -2.9f)
                {
                    jammed++;
                    TestContext.WriteLine(what + $"jammed after moving {moved}");
                    Assert.Greater(Vector3.Dot(moved, Way(side)), -0.01f, $"Save {save}: it moved back over its stump, so this is no jam");
                    continue;
                }
                float off = Vector3.Angle(began, Way(side));
                TestContext.WriteLine(what + $"down 3 m after {seconds:0.0} s, set off {off:0} degrees from the cut");
                Assert.Greater(began.magnitude, 0.25f, $"Save {save}: it tips, not only drops");
                Assert.Less(off, 60f, $"Save {save}: toward the side that was cut");
            }
            TestContext.WriteLine($"{jammed} of {cuts} jammed");
            Assert.LessOrEqual(jammed, 1, "Jamming is the exception");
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
