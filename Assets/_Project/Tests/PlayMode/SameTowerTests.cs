using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Unascended.Tests
{
    /// <summary>
    /// The same hits leave the same standing chunks at any frame rate, through a whole collapse in the real scene with
    /// landings and dissolving pieces (Step 4 slice 4f). What falls differs a little each time, because Unity's physics
    /// is not exactly repeatable: that must never show in what stands. EditMode tests check single hits this way.
    /// Nor may the cap on bodies show there (Step 5 slice 5b), so it also runs with a cap of only 10.
    /// </summary>
    public class SameTowerTests
    {
        private sealed class Run
        {
            /// <summary>One number for everything that stands, after each hit.</summary>
            public readonly List<uint> AfterHit = new List<uint>();
            public int[] Ids;
            public float3[] Corners;
            public int BeforeCut, Landings, Dissolved;
            public BodyCounter Counter;
        }

        /// <summary>Counts the bodies that are really in the scene, just before every physics step.</summary>
        private sealed class BodyCounter : MonoBehaviour
        {
            public int Steps, Most;

            private void FixedUpdate()
            {
                Steps++;
                Most = Math.Max(Most, FindObjectsByType<Rigidbody>().Length);
            }
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureFramerate = 0;
            Time.timeScale = 1f;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator SameHitsLeaveTheSameStandingChunksAtAnyFrameRate()
        {
            var speeds = new (string name, Func<int, int> perSecond, int cap)[]
            {
                ("144", _ => 144, 300), ("60", _ => 60, 300), ("15", _ => 15, 300), ("uneven", i => i % 7 == 0 ? 12 : 200, 300),
                ("60, cap 10,", _ => 60, 10), ("uneven, cap 10,", i => i % 7 == 0 ? 12 : 200, 10),
            };
            Run first = null;
            foreach ((string name, Func<int, int> perSecond, int cap) in speeds)
            {
                var run = new Run();
                yield return Collapse(perSecond, cap, run);
                Debug.Log($"{name} frames per second: {run.AfterHit.Count} hits, {run.BeforeCut} chunks before the cut, {run.Ids.Length} stand, " +
                          $"{run.Landings} landings, {run.Dissolved} dissolved, most bodies {run.Counter.Most} in {run.Counter.Steps} physics steps");
                Assert.Greater(run.Counter.Steps, 100);
                Assert.LessOrEqual(run.Counter.Most, cap, $"Never over the cap, {name}");
                if (cap == 10) Assert.AreEqual(cap, run.Counter.Most, "The cap was reached, or this checks nothing");
                Assert.Greater(run.Landings, 0, "Something landed hard");
                Assert.Greater(run.Dissolved, 0);
                Assert.Greater(run.Ids.Length, 0, "Something still stands to compare");
                first ??= run;
                CollectionAssert.AreEqual(first.AfterHit, run.AfterHit, $"What stands after each hit, {name}");
                CollectionAssert.AreEqual(first.Ids, run.Ids, $"Chunk numbers, {name}");
                CollectionAssert.AreEqual(first.Corners, run.Corners, $"Shapes, {name}");
            }
        }

        /// <summary>Shots at the wall, the base cut, shots at the falling and landed top, and shots at the stump.</summary>
        private static IEnumerator Collapse(Func<int, int> perSecond, int cap, Run run)
        {
            Time.timeScale = 1f;
            yield return SceneManager.LoadSceneAsync("BaselineTest");
            yield return null;
            DestructibleStructure tower = UnityEngine.Object.FindAnyObjectByType<DestructibleStructure>();
            Assert.AreEqual(300, tower.MostBodies, "From the budgets file");
            tower.MostBodies = cap;
            run.Counter = new GameObject("Body counter").AddComponent<BodyCounter>();
            var spell = Resources.FindObjectsOfTypeAll<IcicleSpellData>().First();
            var cut = new BaseCut(Resources.FindObjectsOfTypeAll<BaselineCasterData>().First());
            var log = new HitLog(7u);

            BreakResult Hit(Collider at, Vector3 point, Vector3 direction, float power, int tier)
            {
                Assert.IsTrue(DestructibleStructure.ApplyHit(log, at.GetComponent<ImpactTarget>(), power, tier, point, direction,
                    out _, out BreakResult result, spell.MassForPower(power), spell.FlightSpeed, spell.EvaporationForPower(power)));
                run.Dissolved += result.EvaporatedCount;
                run.AfterHit.Add(Fingerprint(tower.Live));
                return result;
            }

            int shot = 0, stage = 0;
            float wait = 0f, seconds = 0f;
            for (int frame = 0; stage < 4; frame++)
            {
                Assert.Less(frame, 20000);
                Time.captureFramerate = perSecond(frame);
                yield return null;
                wait -= Time.deltaTime;
                seconds += Time.deltaTime;
                if (stage == 0 && wait <= 0f && !tower.IsBuilding)
                {
                    // As quickly as the pieces are ready, all tiers, around the tower and up and down.
                    int tier = 1 + shot % 4;
                    Vector3 way = Quaternion.Euler(0f, 77f * shot, 0f) * Vector3.forward;
                    var from = new Vector3(0f, 6f + 5f * shot % 13f, 0f) - 20f * way;
                    if (tower.RaycastStanding(from, way, 40f, out RaycastHit wall)) Hit(wall.collider, wall.point, way, 0.25f * tier, tier);
                    if (++shot < 10) continue;
                    run.BeforeCut = tower.Live.Count;
                    cut.Start(tower);
                    stage = 1;
                }
                else if (stage == 1)
                {
                    if (cut.TryNextShot(Time.deltaTime, out RaycastHit wall, out Vector3 way))
                        cut.Report(Hit(wall.collider, wall.point, way, BaseCut.Power, 4));
                    if (cut.IsRunning || tower.IsBuilding) continue;
                    stage = 2;
                    shot = 0;
                    seconds = 0f;
                }
                else if (stage == 2)
                {
                    // Where these land differs from run to run. Their number does not.
                    if (shot < 6 && wait <= 0f)
                    {
                        Rigidbody top = tower.Bodies.Where(b => b != null).OrderByDescending(b => b.mass).First();
                        Collider at = top.GetComponentInChildren<Collider>();
                        Hit(at, at.bounds.center, Vector3.forward, 1f, 4);
                        shot++;
                        wait = 0.4f;
                    }
                    if (seconds < 8f || tower.IsBuilding) continue;
                    stage = 3;
                    shot = 0;
                }
                else if (stage == 3 && !tower.IsBuilding)
                {
                    if (shot++ == 3 || tower.Live.Count == 0)
                    {
                        stage = 4;
                        continue;
                    }
                    Collider stump = tower.ObjectFor(tower.Live[0].Id).GetComponent<Collider>();
                    Hit(stump, stump.bounds.center, Vector3.forward, 0.25f, 1);
                }
            }
            run.Ids = Enumerable.Range(0, tower.Live.Count).Select(i => tower.Live[i].Id).ToArray();
            run.Corners = tower.Live.Shapes.Corners.AsArray().ToArray();
            run.Landings = tower.Landings.Count;

            // Nothing of what was removed is left. Stop the physics first, so nothing lands or gets lost any more, and wait
            // until the last landings are carried out: Unity only cleans up at the end of a frame.
            Time.timeScale = 0f;
            for (int still = 0; still < 10; still = tower.IsBuilding ? 0 : still + 1) yield return null;
            ImpactTarget[] chunks = UnityEngine.Object.FindObjectsByType<ImpactTarget>(FindObjectsInactive.Include).Where(t => !t.IsFloor).ToArray();
            Assert.AreEqual(tower.Live.Count + tower.Fallen.Count, chunks.Length, "One object for each chunk");
            foreach (Rigidbody body in tower.Bodies)
            {
                ImpactTarget[] parts = body.GetComponentsInChildren<ImpactTarget>();
                if (parts.Length == 1)
                    Assert.GreaterOrEqual(tower.Fallen.SizeOf(tower.Fallen.IndexOf(parts[0].SlabId)), 0.25f, "Too small to be a body");
            }
            Assert.AreEqual(2 * chunks.Count(c => c.name.StartsWith("Piece ")),
                Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name.StartsWith("Piece ")), "Two meshes for each piece, and no others");
        }

        private static uint Fingerprint(LiveChunks live)
        {
            uint hash = 2166136261u;
            for (int i = 0; i < live.Count; i++) hash = (hash ^ (uint)live[i].Id) * 16777619u;
            foreach (float3 corner in live.Shapes.Corners)
            {
                uint3 bits = math.asuint(corner);
                hash = (((hash ^ bits.x) * 16777619u ^ bits.y) * 16777619u ^ bits.z) * 16777619u;
            }
            return hash;
        }
    }
}
