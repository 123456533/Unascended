using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// The part of <see cref="FallingTests"/> about drawing a fallen body as one mesh (draw-call slice D3): when it is merged, that
    /// it switches back at once, that every chunk is always drawn exactly once, and that nothing but the drawing changes. Landings that
    /// break something only happen while the game runs, see the PlayMode test MergedDrawingPlayTests.
    /// </summary>
    public partial class FallingTests
    {
        private static int MergedMeshes() => Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name == "Merged drawing");

        private int BodiesOfSeveral => tower.Bodies.Count(b => ChunksIn(b).Length > 1);

        /// <summary>Merges everything that can be, as if enough frames and time went by.</summary>
        private void MergeAll()
        {
            for (int frame = Time.frameCount + 1000; tower.MergeNext(frame, float.MaxValue); frame++) Assert.Less(frame, Time.frameCount + 2000);
        }

        [Test]
        public void EveryBodyOfSeveralChunksIsDrawnAsOneMeshAndNothingElseChanges()
        {
            Cut(60, out _);
            Assert.AreEqual(0, tower.MergedNow);
            string saved = spawner.TakeSnapshot(log).ToJson();
            var chunks = tower.Bodies.SelectMany(ChunksIn).ToDictionary(c => c.SlabId, c => (go: c.gameObject,
                drawn: c.GetComponent<MeshFilter>().sharedMesh, exact: c.GetComponent<MeshCollider>().sharedMesh, at: c.transform.position));
            var bodies = tower.Bodies.Select(b => (b, b.mass, b.worldCenterOfMass, b.inertiaTensor, b.linearVelocity)).ToArray();
            DebrisCount debris = tower.CountDebris();
            var fell = CornersOf(tower.Fallen);

            MergeAll();
            Assert.Greater(tower.MergedNow, 0);
            Assert.AreEqual(BodiesOfSeveral, tower.MergedNow);
            Assert.AreEqual(tower.MergedNow, DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "Merged"));
            int drawn = host.GetComponentsInChildren<MeshRenderer>().Count(r => r.enabled);
            Assert.AreEqual(1 + tower.Live.Count + tower.Bodies.Count, drawn, "The floor, each standing chunk and each body");
            TestContext.WriteLine($"{tower.Fallen.Count} fallen chunks drawn as {tower.Bodies.Count} bodies, {tower.MergedNow} of them merged");

            AssertBodiesMatchTheList();
            foreach (var c in chunks)
            {
                GameObject go = tower.ObjectFor(c.Key);
                Assert.AreSame(c.Value.go, go);
                Assert.AreSame(c.Value.drawn, go.GetComponent<MeshFilter>().sharedMesh);
                Assert.AreSame(c.Value.exact, go.GetComponent<MeshCollider>().sharedMesh);
                Assert.IsTrue(go.GetComponent<MeshCollider>().enabled);
                Assert.AreEqual(c.Value.at, go.transform.position);
            }
            foreach (var before in bodies)
                Assert.AreEqual(before, (before.b, before.b.mass, before.b.worldCenterOfMass, before.b.inertiaTensor, before.b.linearVelocity));
            Assert.AreEqual(debris, tower.CountDebris());
            CollectionAssert.AreEqual(fell, CornersOf(tower.Fallen));
            Assert.AreEqual(saved, spawner.TakeSnapshot(log).ToJson(), "A save does not see it");
        }

        /// <summary>
        /// A cut and shots at the falling top, with the cap making room, checked after every hit and every step. Landings come in
        /// the PlayMode test.
        /// </summary>
        [Test]
        public void EveryChunkIsDrawnOnceThroughACollapseWithShots([Values(300, 25)] int cap)
        {
            tower.MostBodies = cap;
            int others = PieceMeshes();
            var compared = new HashSet<Mesh>();
            var cut = new BaseCut(Load<BaselineCasterData>("Caster/BaselineCaster"));
            cut.Start(tower);
            int shots = 0, mostMerged = 0, switchedBack = 0;
            for (int step = 0; step < 100 || cut.IsRunning || shots < 6 || switchedBack < 3; step++)   // how many hits meet a merged body is chance
            {
                Assert.Less(step, 2000, $"Only {switchedBack} of {shots} shots met a merged body");
                int before = tower.MergedNow;
                if (cut.IsRunning)
                {
                    if (cut.TryNextShot(Step, out RaycastHit hit, out Vector3 direction))
                        DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), BaseCut.Power, 4, hit.point,
                            direction, out _, out _, Icicle.MassForPower(BaseCut.Power), Icicle.FlightSpeed, Icicle.EvaporationForPower(BaseCut.Power));
                }
                else if (step % 40 == 0)
                {
                    Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
                    HitBody(top, Vector3.up * (shots % 3 - 1), Quaternion.Euler(0f, 50f * shots, 0f) * Vector3.forward, 4, out _, out _, out _, 1f);
                    shots++;
                }
                if (tower.MergedNow < before) switchedBack++;
                DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, $"right after the hits of step {step}");
                tower.ContinueBuilding(Time.frameCount + step + 1);
                tower.MergeNext(Time.frameCount + step + 1, Time.time + step * Step);
                mostMerged = Mathf.Max(mostMerged, DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, $"step {step}"));
                StepPhysics();
            }
            TestContext.WriteLine($"{tower.MergesSoFar} merges, most at once {mostMerged}, switched back in {switchedBack} steps");
            Assert.Greater(mostMerged, 0);
            Assert.Greater(switchedBack, 2, "Hits on merged bodies");
            tower.FinishBuilding();
            AssertNothingLeftBehind(others);
            Assert.AreEqual(tower.MergedNow, MergedMeshes(), "No merged mesh left behind");
        }

        [Test]
        public void AHitSwitchesOnlyThatBodyBackAtOnceEvenWhenItIsTooWeakToBreakIt()
        {
            Rigidbody top = MovedTop();
            MergeAll();
            int merged = tower.MergedNow;
            Assert.IsTrue(HitBody(top, Vector3.zero, Vector3.right, 0, out _, out _, out BreakResult result));
            Assert.AreEqual(0, result.PieceCount);
            Assert.AreEqual(merged - 1, tower.MergedNow);
            Assert.IsTrue(ChunksIn(top).All(c => c.GetComponent<MeshRenderer>().enabled));
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "After a weak hit");

            Assert.IsFalse(tower.MergeNext(Time.frameCount + 5000, Time.time), "Not right away again");
            MergeAll();
            Assert.AreEqual(merged, tower.MergedNow);

            // A strong hit: single chunks before any piece has its object, and nothing is merged until all of it is built.
            Assert.IsTrue(HitBody(top, Vector3.zero, Vector3.right, 4, out _, out _, out result));
            Assert.Greater(result.PieceCount, 10);
            Assert.AreEqual(merged - 1, tower.MergedNow);
            Assert.IsTrue(tower.IsBuilding);
            Assert.IsFalse(tower.MergeNext(Time.frameCount + 5000, float.MaxValue), "Not while a break is being built");
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "After a strong hit");
            tower.FinishBuilding();
            Assert.IsFalse(tower.MergeNext(Time.frameCount, float.MaxValue), "Not in the frame of the breaking work");
            MergeAll();
            Assert.AreEqual(BodiesOfSeveral, tower.MergedNow);
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "Merged again");
        }

        [Test]
        public void ARemovedBodyAndANewTowerLeaveNoMergedMeshes()
        {
            Rigidbody top = MovedTop();
            MergeAll();
            Assert.AreEqual(tower.MergedNow, MergedMeshes());
            int merged = tower.MergedNow, bodies = tower.Bodies.Count;
            top.transform.position = new Vector3(30f, -60f, 0f);
            Physics.SyncTransforms();
            tower.RemoveLostBody();
            Assert.AreEqual(bodies - 1, tower.Bodies.Count);
            Assert.AreEqual(merged - 1, tower.MergedNow);
            Assert.AreEqual(merged - 1, MergedMeshes());
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "After a removal");

            Respawn(1u);
            Cut(60, out _);
            MergeAll();
            Assert.Greater(MergedMeshes(), 0);
            Respawn(1u);
            Assert.AreEqual(0, MergedMeshes());
            Assert.AreEqual(0, tower.MergedNow);
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "A new tower");
        }

        [Test]
        public void WarmUpAlsoPractisesMergingAndSwitchingBack()
        {
            spawner.PractiseChecks(out _, out _);
            Assert.Greater(tower.MergesSoFar, 0);
            Assert.AreEqual(0, tower.MergedNow);
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "After the practice");
        }
    }
}
