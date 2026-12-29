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
    /// The tower in the real scene, cut from one side with icicle hits while the game runs (load-bearing failure, slice L3): it
    /// tips toward the cut, and what stays standing is the same at any frame rate. The sums are checked in EditMode.
    /// </summary>
    public class TipOverPlayTests
    {
        private static readonly Vector3 CutSide = Vector3.right;

        [TearDown]
        public void TearDown() => Time.captureFramerate = 0;

        [UnityTest, Timeout(300000)]
        public IEnumerator ATowerCutFromOneSideTipsThatWayAndLeavesTheSameStumpAtAnyFrameRate()
        {
            var speeds = new (string name, Func<int, int> perSecond)[]
                { ("60", _ => 60), ("144", _ => 144), ("15", _ => 15), ("uneven", i => i % 7 == 0 ? 12 : 200) };
            List<string> first = null;
            int down = 0;
            foreach ((string name, Func<int, int> perSecond) in speeds)
            {
                yield return SceneManager.LoadSceneAsync("BaselineTest");
                yield return null;
                var tower = UnityEngine.Object.FindAnyObjectByType<DestructibleStructure>();
                var spell = Resources.FindObjectsOfTypeAll<IcicleSpellData>().First();
                var log = new HitLog(1u);
                var standing = new List<string>();
                BreakResult last = default;
                float wait = 0f;
                for (int frame = 0, shot = 0; last.TippedCount == 0; frame++)
                {
                    Assert.Less(shot, 20, "It should have tipped by now");
                    Time.captureFramerate = perSecond(frame);
                    yield return null;
                    wait -= Time.deltaTime;
                    if (tower.IsBuilding) continue;
                    if (log.Hits.Count > standing.Count)
                    {
                        // The hit before is complete now, with what gave way after it.
                        last = tower.LastHitBreak;
                        standing.Add(Describe(tower.Live));
                    }
                    if (wait > 0f || last.TippedCount > 0) continue;
                    wait = 0.5f;
                    // From the middle of the side outward: 0, 1, -1, 2, -2 steps of 18 degrees, 1 m above the floor and then lower.
                    Vector3 outward = Quaternion.Euler(0f, 18f * ((shot % 10 + 1) / 2) * (shot % 2 == 0 ? 1f : -1f), 0f) * CutSide;
                    Vector3 from = 20f * outward + (shot < 10 ? 1f : 0.4f) * Vector3.up;
                    shot++;
                    if (!tower.RaycastStanding(from, -outward, 18.5f, out RaycastHit wall)) continue;
                    Assert.IsTrue(DestructibleStructure.ApplyHit(log, wall.collider.GetComponent<ImpactTarget>(), 0.75f, 3, wall.point, -outward,
                        out _, out _, spell.MassForPower(0.75f), spell.FlightSpeed, spell.EvaporationForPower(0.75f)));
                }
                Assert.Greater(last.LargestFall, 100, name);
                Assert.Greater(tower.Live.Count, 0, "Something still stands to compare");

                for (int frame = 0; tower.IsBuilding; frame++) yield return null;
                Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
                Vector3 start = top.worldCenterOfMass, moved = Vector3.zero, began = Vector3.zero;
                float seconds = 0f;
                // It may break when it lands, so stop when it is on its way down.
                for (int frame = 0; seconds < 8f && moved.y > -3f; frame++)
                {
                    Time.captureFramerate = perSecond(frame);
                    yield return null;
                    seconds += Time.deltaTime;
                    moved = top.worldCenterOfMass - start;
                    // Which way it sets off. Later on, rubble can turn it aside.
                    if (began == Vector3.zero && new Vector2(moved.x, moved.z).magnitude > 0.25f) began = new Vector3(moved.x, 0f, moved.z);
                }
                standing.Add(Describe(tower.Live));
                Debug.Log($"{name} frames per second: tipped after {log.Hits.Count} hits, {tower.Live.Count} chunks stand, moved {moved} in {seconds:0.0} s, set off {Vector3.Angle(began, CutSide):0} degrees from the cut, {tower.TipPushes} pushes");
                if (moved.y <= -3f)
                {
                    down++;
                    Assert.Greater(began.magnitude, 0.25f, $"It tips, not only drops, {name}");
                    Assert.Less(Vector3.Angle(began, CutSide), 60f, $"Toward the missing side, {name}");
                }
                else Assert.Greater(Vector3.Dot(moved, CutSide), -0.01f, $"Jammed, but not moved back over its stump, {name}");
                first ??= standing;
                CollectionAssert.AreEqual(first, standing, $"What stands after each hit, {name}");
            }
            Assert.GreaterOrEqual(down, 3, "At most one of them may jam on its rubble, see TipOverTests");
        }

        private static string Describe(LiveChunks live) =>
            string.Join(" ", Enumerable.Range(0, live.Count).Select(i => live[i].Id)) + "\n" +
            string.Join(" ", live.Shapes.Corners.AsArray().Select(c => math.asuint(c).ToString()));
    }
}
