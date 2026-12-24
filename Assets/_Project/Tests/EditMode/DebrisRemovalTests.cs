using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// The part of <see cref="FallingTests"/> about the cap on bodies (Step 5 slice 5b): never more than allowed, the right
    /// ones go, nothing of them is left behind, what rested on them falls, and the standing tower does not notice.
    /// The rule itself is checked in <see cref="DebrisCapTests"/>.
    /// </summary>
    public partial class FallingTests
    {
        /// <summary>Counts what is really in the scene, not what the tower's own list says.</summary>
        private int BodiesInScene => host.GetComponentsInChildren<Rigidbody>().Length;

        private static int PieceMeshes() => Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name.StartsWith("Piece "));

        /// <summary>Objects, chunks, weights and meshes all match the list, so nothing of what was removed is left.</summary>
        private void AssertNothingLeftBehind(int meshesOfOthers)
        {
            AssertBodiesMatchTheList();
            int pieces = host.GetComponentsInChildren<ImpactTarget>().Count(t => t.name.StartsWith("Piece "));
            Assert.AreEqual(2 * pieces, PieceMeshes() - meshesOfOthers, "Two meshes for each piece, and no others");
        }

        /// <summary>Volume of each group that fell, by its number.</summary>
        private Dictionary<int, double> FallenVolumes() => Enumerable.Range(0, tower.Fallen.Count)
            .GroupBy(i => tower.Fallen[i].Body).ToDictionary(g => g.Key, g => g.Sum(i => tower.Fallen.VolumeOf(i)));

        private int NumberOf(Rigidbody body) => tower.Fallen[tower.Fallen.IndexOf(ChunksIn(body)[0].SlabId)].Body;

        [Test]
        public void NeverMoreBodiesThanTheCapAtAnyPhysicsStepOfACollapseWithShots([Values(10, 40)] int cap)
        {
            int others = PieceMeshes();
            float3[] Collapse(int most, out int highest)
            {
                Respawn(1u);
                tower.MostBodies = most;
                highest = 0;
                double whole = Volume(tower.Live);
                var cut = new BaseCut(Load<BaselineCasterData>("Caster/BaselineCaster"));
                cut.Start(tower);
                int shots = 0, tooSmall = 0;
                for (int step = 0; cut.IsRunning || tower.IsBuilding || shots < 8; step++)
                {
                    Assert.Less(step, 10000);
                    if (cut.IsRunning)
                    {
                        if (cut.TryNextShot(Step, out RaycastHit hit, out Vector3 direction))
                        {
                            DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), BaseCut.Power, 4, hit.point,
                                direction, out _, out BreakResult result, Icicle.MassForPower(BaseCut.Power), Icicle.FlightSpeed);
                            cut.Report(result);
                            tooSmall += result.TooSmallCount;
                        }
                    }
                    else if (step % 10 == 0 && shots < 8)
                    {
                        Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
                        HitBody(top, Vector3.up * (shots % 4 - 2), Quaternion.Euler(0f, 50f * shots, 0f) * Vector3.forward, 4, out _, out _, out BreakResult result, 1f);
                        tooSmall += result.TooSmallCount;
                        shots++;
                    }
                    tower.ContinueBuilding(Time.frameCount + step + 1);
                    Assert.LessOrEqual(BodiesInScene, most, $"Step {step}");
                    highest = math.max(highest, BodiesInScene);
                    StepPhysics();
                }
                Assert.AreEqual(whole, Volume(tower.Live) + Volume(tower.Fallen) + tower.Dissolved.Volume, whole * 1e-5, "No stone is lost");
                if (most < 1000) Assert.Greater(tower.Dissolved.Chunks, tooSmall, "The cap removes more");
                else Assert.AreEqual(tooSmall, tower.Dissolved.Chunks, "Below the cap only what is too small goes");
                return CornersOf(tower.Live);
            }
            float3[] unlimited = Collapse(100000, out int without);
            Assert.Greater(without, cap, "Otherwise this checks nothing");
            float3[] limited = Collapse(cap, out int with);
            TestContext.WriteLine($"Most bodies {without} without a cap, {with} with a cap of {cap}");
            Assert.AreEqual(cap, with, "Room is made for what is needed, no more");
            CollectionAssert.AreEqual(unlimited, limited, "The standing tower");
            Assert.Greater(tower.Bodies.Max(b => b.mass), 8f * Density, "The top is still there");
            AssertNothingLeftBehind(others);
        }

        [Test]
        public void WhenOneBreakMakesMoreThanTheCapItsSmallestPiecesNeverBecomeBodies()
        {
            int others = PieceMeshes();
            tower.MostBodies = 5;
            BreakResult result = Hit(Front, Vector3.left, 4, 1f);
            Dictionary<int, double> volumes = FallenVolumes();
            Assert.Greater(volumes.Count, 10);
            float3[] standing = CornersOf(tower.Live);
            tower.FinishBuilding();
            Assert.AreEqual(5, BodiesInScene);
            CollectionAssert.AreEquivalent(volumes.OrderByDescending(v => v.Value).Take(5).Select(v => v.Key), tower.Bodies.Select(NumberOf));
            AssertNothingLeftBehind(others);
            CollectionAssert.AreEqual(standing, CornersOf(tower.Live));
            Assert.AreEqual(result.ChunksNow, tower.Live.Count);
            for (int i = 0; i < 20; i++) StepPhysics();
        }

        [Test]
        public void TheSmallestGoFirstOldOrNewAndOnlyAsManyAsNeeded()
        {
            int others = PieceMeshes();
            Hit(Front, Vector3.left, 2);
            tower.FinishBuilding();
            int[] old = tower.Bodies.Select(NumberOf).ToArray();
            Hit(Front + 4f * Vector3.up, Vector3.left, 2);
            Dictionary<int, double> all = FallenVolumes();
            int[] smallest = all.OrderBy(v => v.Value).Take(all.Count / 2).Select(v => v.Key).ToArray();
            Assert.IsTrue(smallest.Any(old.Contains) && !smallest.All(old.Contains), "Some old and some new, or this checks too little");
            tower.MostBodies = all.Count - smallest.Length;
            tower.FinishBuilding();
            CollectionAssert.AreEquivalent(all.Keys.Except(smallest), tower.Bodies.Select(NumberOf));
            AssertNothingLeftBehind(others);
        }

        [Test]
        public void WhatRestsOnARemovedBodyWakesAndFalls()
        {
            Hit(Front, Vector3.left, 4);
            tower.FinishBuilding();
            Rigidbody[] bySize = tower.Bodies.OrderBy(b => b.mass).ToArray();
            Rigidbody below = bySize[0], above = bySize.Last(b => ChunksIn(b).Length == 1);
            int belowNumber = NumberOf(below);
            // Far from everything, one on top of the other, asleep in the air.
            below.position = below.transform.position = new Vector3(60f, 5f, 0f);
            Physics.SyncTransforms();
            above.position = above.transform.position = new Vector3(60f, 20f, 0f);
            Physics.SyncTransforms();
            // Its underside is uneven, so look for the spot right above the small one.
            Assert.IsTrue(Physics.Raycast(below.worldCenterOfMass, Vector3.up, out RaycastHit underside, 30f) && underside.rigidbody == above);
            float gap = underside.point.y - below.GetComponent<Collider>().bounds.max.y;
            above.position = above.transform.position += (gap - 0.02f) * Vector3.down;
            Physics.SyncTransforms();
            foreach (Rigidbody b in tower.Bodies) b.Sleep();
            float height = above.position.y;

            Hit(Front + 5f * Vector3.up, Vector3.left, 1);
            Dictionary<int, double> volumes = FallenVolumes();
            tower.MostBodies = volumes.Count(v => v.Value > volumes[belowNumber]);
            tower.FinishBuilding();
            Assert.IsTrue(below == null, "It went");
            Assert.IsFalse(above.IsSleeping(), "Awake");
            for (int i = 0; i < 25; i++) StepPhysics();
            Assert.Less(above.position.y, height - 0.5f, "It fell");
        }
    }
}
