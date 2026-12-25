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
    /// The part of <see cref="FallingTests"/> about hits on what fell (Step 4 slice 4b): they land on the right chunk
    /// however the body moved and turned, bodies split without gaining or losing stone or speed, the standing tower is left
    /// alone, and what goes over the edge of the floor is removed.
    /// </summary>
    public partial class FallingTests
    {
        private const float Density = 2500f;

        /// <summary>Every fallen chunk has one object on the right body, in the right place, and every body its weight.</summary>
        private void AssertBodiesMatchTheList()
        {
            Assert.IsFalse(tower.IsBuilding);
            int labels = host.GetComponentsInChildren<ImpactTarget>().Count(t => !t.IsFloor);
            Assert.AreEqual(tower.Live.Count + tower.Fallen.Count, labels, "One object for each chunk");
            Assert.AreEqual(tower.Bodies.Count, host.GetComponentsInChildren<Rigidbody>().Length, "No empty bodies left behind");
            var index = Enumerable.Range(0, tower.Fallen.Count).ToDictionary(i => tower.Fallen[i].Id);
            int seen = 0;
            foreach (Rigidbody body in tower.Bodies)
            {
                ImpactTarget[] chunks = ChunksIn(body);
                Assert.Greater(chunks.Length, 0);
                seen += chunks.Length;
                int number = tower.Fallen[index[chunks[0].SlabId]].Body;
                Assert.AreEqual(chunks.Length, index.Values.Count(i => tower.Fallen[i].Body == number), "All of one body together");
                double volume = 0.0;
                Vector3 shift = Vector3.zero;
                for (int c = 0; c < chunks.Length; c++)
                {
                    int i = index[chunks[c].SlabId];
                    Assert.AreEqual(number, tower.Fallen[i].Body);
                    Assert.AreSame(chunks[c].gameObject, tower.ObjectFor(chunks[c].SlabId));
                    volume += tower.Fallen.VolumeOf(i);
                    // All shapes moved together, so the shift between list and scene is the same for all of them.
                    ConvexPiece info = tower.Fallen.Shapes.Pieces[i];
                    float3 centre = float3.zero;
                    for (int k = 0; k < info.CornerCount; k++) centre += tower.Fallen.Shapes.Corners[info.CornerStart + k] / info.CornerCount;
                    Vector3 here = body.transform.InverseTransformPoint(chunks[c].transform.position) - (Vector3)centre;
                    if (c == 0) shift = here;
                    Assert.Less(Vector3.Distance(shift, here), 1e-3f, chunks[c].name);
                }
                Assert.AreEqual(volume * Density, body.mass, volume * Density * 1e-4 + 1e-6, body.name);
            }
            Assert.AreEqual(tower.Fallen.Count, seen);
        }

        private static float3[] CornersOf(LiveChunks list) => list.Shapes.Corners.AsArray().ToArray();

        private bool IsLoose(Rigidbody body) => tower.Fallen[tower.Fallen.IndexOf(ChunksIn(body)[0].SlabId)].Loose;

        private double FallenVolume() => Enumerable.Range(0, tower.Fallen.Count).Sum(i => tower.Fallen.VolumeOf(i));

        /// <summary>Cuts the top off and puts it far from everything, turned. Physics stands still from here on.</summary>
        private Rigidbody MovedTop()
        {
            Rigidbody top = Cut(60, out _);
            top.transform.SetPositionAndRotation(new Vector3(200f, 50f, -100f), Quaternion.Euler(40f, 110f, -65f));
            Physics.SyncTransforms();
            Physics.Simulate(1e-4f);   // the physics takes over the new place
            return top;
        }

        /// <summary>A hit on a body, aimed in the body's own directions at a spot relative to its balance point.</summary>
        private bool HitBody(Rigidbody body, Vector3 spot, Vector3 direction, int tier, out RaycastHit hit, out HitRecord record,
            out BreakResult result, float power = -1f)
        {
            record = default;
            result = default;
            Quaternion turn = body.rotation;
            direction = turn * direction.normalized;
            Vector3 from = body.worldCenterOfMass + turn * spot - direction * 40f;
            if (!Physics.Raycast(from, direction, out hit, 80f) || hit.rigidbody != body) return false;
            return DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, tier, hit.point, direction,
                out record, out result, power < 0f ? 0f : Icicle.MassForPower(power), Icicle.FlightSpeed);
        }

        [Test]
        public void AHitOnAMovedAndTurnedBodyLandsOnTheRightChunk()
        {
            Rigidbody top = MovedTop();
            int hits = 0;
            var chunks = new HashSet<int>();
            for (int n = 0; n < 60; n++)
            {
                // Tier 0 is recorded but breaks nothing.
                Vector3 direction = Quaternion.Euler(n * 17f % 80f - 40f, n * 47f, 0f) * Vector3.forward;
                var spot = new Vector3(0f, n * 0.37f % 10f - 5f, 0f);
                if (!HitBody(top, spot, direction, 0, out RaycastHit hit, out HitRecord record, out _)) continue;
                hits++;
                chunks.Add(record.SlabId);
                Assert.AreEqual(hit.collider.GetComponent<ImpactTarget>().SlabId, record.SlabId);
                // The recorded spot is on the surface of that very chunk, in the chunk list's own coordinates.
                double outside = SpreadFracture.Outside(tower.Fallen.Shapes, tower.Fallen.IndexOf(record.SlabId), record.LocalPosition);
                Assert.AreEqual(0.0, outside, 5e-3, $"Hit {n}");
                Assert.Less(math.distance(record.LocalDirection, (float3)direction.normalized), 1e-3f, "Turned back with the body");
            }
            Assert.Greater(hits, 40);
            Assert.Greater(chunks.Count, 20);
        }

        [Test]
        public void SplittingConservesVolumeAndKeepsSpeedAndLeavesTheTowerAlone()
        {
            Rigidbody top = MovedTop();
            float3[] standing = CornersOf(tower.Live);
            int nextNumber = tower.Live.NextId;
            double volume = FallenVolume() + tower.Dissolved.Volume;
            float mass = tower.Bodies.Sum(b => b.mass);
            var before = new HashSet<Rigidbody>(tower.Bodies);
            top.linearVelocity = new Vector3(3f, -12f, 1f);
            top.angularVelocity = new Vector3(0.4f, -0.7f, 0.9f);
            Vector3 centre = top.worldCenterOfMass;

            Assert.IsTrue(HitBody(top, Vector3.zero, Vector3.right, 4, out RaycastHit hit, out HitRecord record, out BreakResult result));
            Assert.Greater(result.PieceCount, 10);
            Assert.Greater(result.BodiesNow, 10);
            Assert.AreEqual(0, result.FallenCount, "Nothing came off the tower");
            tower.FinishBuilding();
            TestContext.WriteLine(BaselineCaster.DescribeLastBreak(tower.LastBreak));

            AssertBodiesMatchTheList();
            Assert.Less(tower.Fallen.IndexOf(record.SlabId), 0, "The chunk that was hit broke");
            Assert.AreEqual(volume, FallenVolume() + tower.Dissolved.Volume, volume * 1e-5);
            Assert.AreEqual(mass, tower.Bodies.Sum(b => b.mass), mass * 1e-5);
            Rigidbody[] parts = tower.Bodies.Where(b => b == top || !before.Contains(b)).ToArray();
            Assert.AreEqual(result.BodiesNow, parts.Length);
            Vector3 momentum = Vector3.zero;
            foreach (Rigidbody part in parts)
            {
                Vector3 expected = new Vector3(3f, -12f, 1f) +
                    Vector3.Cross(new Vector3(0.4f, -0.7f, 0.9f), part.worldCenterOfMass - centre);
                Assert.Less(Vector3.Distance(expected, part.linearVelocity), 0.02f, part.name);
                Assert.Less(Vector3.Distance(new Vector3(0.4f, -0.7f, 0.9f), part.angularVelocity), 1e-3f, part.name);
                if (IsLoose(part)) Assert.Less(Vector3.Distance(part.worldCenterOfMass, hit.point), 3f, "It broke where it was hit");
                momentum += part.mass * part.linearVelocity;
            }
            Assert.Less(Vector3.Distance(momentum / parts.Sum(p => p.mass), new Vector3(3f, -12f, 1f)), 0.02f);

            CollectionAssert.AreEqual(standing, CornersOf(tower.Live), "The standing tower");
            Assert.AreEqual(nextNumber, tower.Live.NextId, "No numbers of the tower used up");
        }

        [Test]
        public void CuttingABodyAllAroundSplitsItInTwo()
        {
            tower.MostBodies = 10000;   // it compares or adds up all debris, more than the cap of 300
            Rigidbody top = MovedTop();
            double volume = FallenVolume() + tower.Dissolved.Volume;
            float whole = top.mass;
            for (int n = 0; n < 36 && top.mass > 0.75f * whole; n++)
            {
                // Shots at one height, all around. The loose pieces they make are moved out of the way.
                Vector3 direction = Quaternion.Euler(0f, n * 30f + n / 12 * 10f, 0f) * Vector3.forward;
                HitBody(top, Vector3.zero, direction, 4, out _, out _, out _);
                tower.FinishBuilding();
                foreach (Rigidbody b in tower.Bodies.Where(b => b != top && b.mass < 0.1f * whole)) b.transform.position += Vector3.right * 500f;
                Physics.SyncTransforms();
            }
            AssertBodiesMatchTheList();
            float[] heaviest = tower.Bodies.Select(b => b.mass).OrderByDescending(m => m).ToArray();
            TestContext.WriteLine($"{whole / 1000f:0} t became {heaviest[0] / 1000f:0} t and {heaviest[1] / 1000f:0} t");
            Assert.Greater(heaviest[1], 0.1f * whole, "Two big parts");
            Assert.AreEqual(volume, FallenVolume() + tower.Dissolved.Volume, volume * 1e-5);
        }

        [Test]
        public void HitsWhileItFallsAndWhilePiecesWaitForTheirObjects()
        {
            tower.MostBodies = 10000;   // it compares or adds up all debris, more than the cap of 300
            Cut(60, out _);
            float3[] standing = CornersOf(tower.Live);
            double volume = FallenVolume() + tower.Dissolved.Volume;
            int broke = 0;
            for (int step = 0; step < 100; step++)
            {
                Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
                // Several shots before any object is made: some meet the old object of a chunk that broke already.
                if (step % 10 < 3 && HitBody(top, Vector3.up * (step % 10) * 0.7f, Quaternion.Euler(0f, step * 3f, 0f) * Vector3.forward, 4,
                        out _, out HitRecord record, out BreakResult result, 1f) && result.PieceCount > 0)
                {
                    broke++;
                    Assert.GreaterOrEqual(record.SlabId, 0);
                }
                if (step % 10 > 2) tower.ContinueBuilding(Time.frameCount + step + 1);
                StepPhysics();
            }
            tower.FinishBuilding();
            Assert.Greater(broke, 10);
            AssertBodiesMatchTheList();
            AssertNoBodyIsTooSmall();
            TestContext.WriteLine($"{tower.Dissolved.Chunks} too small, {tower.Dissolved.Volume:0.0000} m3");
            Assert.AreEqual(volume, FallenVolume() + tower.Dissolved.Volume, volume * 1e-5);
            CollectionAssert.AreEqual(standing, CornersOf(tower.Live), "The standing tower");
        }

        [Test]
        public void TheRecordsAloneGiveTheSameChunksWhateverThePhysicsDid()
        {
            tower.MostBodies = 10000;   // it compares or adds up all debris, more than the cap of 300
            Cut(60, out _);
            for (int n = 0; n < 8; n++)
            {
                for (int i = 0; i < 15; i++) StepPhysics();
                Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
                HitBody(top, Vector3.up * (n % 5 - 2), Quaternion.Euler(0f, n * 70f, 0f) * Vector3.forward, 1 + n % 4, out _, out _, out _, 0.5f);
                tower.FinishBuilding();
            }
            float3[] standing = CornersOf(tower.Live), fell = CornersOf(tower.Fallen);
            HitRecord[] records = log.Hits.ToArray();

            Respawn(1u);
            foreach (HitRecord r in records) tower.TryBreak(r.SlabId, r.LocalPosition, r.Tier, r.Seed, out _);
            CollectionAssert.AreEqual(standing, CornersOf(tower.Live));
            CollectionAssert.AreEqual(fell, CornersOf(tower.Fallen));
        }

        [Test]
        public void ALoosePieceBreaksIntoLoosePiecesAndTheOldBodyIsGone()
        {
            Hit(Front, Vector3.left, 1);
            tower.FinishBuilding();
            Rigidbody piece = tower.Bodies.Where(b => b.TryGetComponent(out Collider _)).OrderByDescending(b => b.mass).First();
            float mass = piece.mass;
            double dissolved = tower.Dissolved.Volume;
            int bodies = tower.Bodies.Count, id = ChunksIn(piece)[0].SlabId;
            piece.GetComponent<Collider>().sharedMaterial = null;   // it got away and grips again
            piece.transform.position = new Vector3(100f, 5f, 0f);
            Physics.SyncTransforms();
            piece.linearVelocity = Vector3.up;
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, tower.ObjectFor(id).GetComponent<ImpactTarget>(), 1f, 4, piece.worldCenterOfMass,
                Vector3.left, out _, out BreakResult result));
            Assert.Greater(result.PieceCount, 1);
            tower.FinishBuilding();
            AssertBodiesMatchTheList();
            Assert.IsTrue(piece == null);
            Assert.AreEqual(result.PieceCount - result.TooSmallCount, result.BodiesNow);
            Assert.AreEqual(bodies - 1 + result.BodiesNow, tower.Bodies.Count);
            Rigidbody[] parts = tower.Bodies.Where(b => b.position.x > 90f).ToArray();
            Assert.AreEqual(result.BodiesNow, parts.Length);
            Assert.AreEqual(mass, parts.Sum(b => b.mass) + (tower.Dissolved.Volume - dissolved) * Density, mass * 1e-4);
            Assert.IsTrue(parts.All(b => Vector3.Distance(b.linearVelocity, Vector3.up) < 1e-3f));
            Assert.IsTrue(parts.All(b => b.GetComponent<Collider>().sharedMaterial == null), "Nothing to slide out of, so not slippery");
            for (int i = 0; i < 20; i++) StepPhysics();
        }

        [Test]
        public void BodiesFarBelowTheFloorAreRemovedAndNothingElse()
        {
            Hit(Front, Vector3.left, 4);
            tower.FinishBuilding();
            float3[] standing = CornersOf(tower.Live);
            Rigidbody lost = tower.Bodies[0], falling = tower.Bodies[1];
            int bodies = tower.Bodies.Count, chunks = tower.Fallen.Count, gone = ChunksIn(lost).Length;
            Mesh drawn = lost.GetComponentInChildren<MeshFilter>().sharedMesh, exact = lost.GetComponentInChildren<MeshCollider>().sharedMesh;
            lost.transform.position = new Vector3(30f, -25f, 0f);
            falling.transform.position = new Vector3(30f, -15f, 0f);
            Physics.SyncTransforms();
            for (int i = 0; i < 5; i++) tower.RemoveLostBody();
            Assert.IsTrue(lost == null && drawn == null && exact == null, "The body and its meshes are freed");
            Assert.IsFalse(falling == null, "Not deep enough yet");
            Assert.AreEqual(bodies - 1, tower.Bodies.Count);
            Assert.AreEqual(chunks - gone, tower.Fallen.Count);
            AssertBodiesMatchTheList();
            CollectionAssert.AreEqual(standing, CornersOf(tower.Live));
            for (int i = 0; i < 20; i++) StepPhysics();
        }

        [Test]
        public void TheDebrisCountFollowsHitsSplitsRemovalsAndANewTower()
        {
            void AssertCount(string when)
            {
                DebrisCount count = tower.CountDebris();
                Assert.AreEqual(host.GetComponentsInChildren<Rigidbody>().Length, count.Bodies, when);
                Assert.AreEqual(tower.Fallen.Count, count.Chunks, when);
                Assert.AreEqual(tower.Bodies.Count(b => !b.IsSleeping()), count.Moving, when);
            }
            Assert.AreEqual(default(DebrisCount), tower.CountDebris(), "Nothing fell yet");
            Assert.AreEqual(300, tower.MostBodies);

            Rigidbody top = MovedTop();
            AssertCount("After the cut");
            DebrisCount before = tower.CountDebris();
            Assert.Greater(before.Bodies, 1);
            Assert.Greater(before.Chunks, before.Bodies, "The top is one body with many chunks");

            foreach (Rigidbody body in tower.Bodies) body.Sleep();
            Assert.AreEqual(0, tower.CountDebris().Moving);
            Assert.AreEqual(before.Bodies, tower.CountDebris().Bodies, "Resting ones count too");
            tower.Bodies[0].WakeUp();
            Assert.AreEqual(1, tower.CountDebris().Moving);

            Assert.IsTrue(HitBody(top, Vector3.zero, Vector3.right, 4, out _, out _, out BreakResult result));
            tower.FinishBuilding();
            AssertCount("After a split");
            Assert.AreEqual(before.Bodies - 1 + result.BodiesNow, tower.CountDebris().Bodies);

            int bodies = tower.CountDebris().Bodies;
            tower.Bodies[0].transform.position = new Vector3(30f, -25f, 0f);
            Physics.SyncTransforms();
            tower.RemoveLostBody();
            AssertCount("After a removal");
            Assert.AreEqual(bodies - 1, tower.CountDebris().Bodies);
            Assert.AreEqual(0, tower.BodiesFromLandings, "All of this came from hits");

            Respawn(1u);
            Assert.AreEqual(default(DebrisCount), tower.CountDebris(), "A new tower has no debris");
        }

        [Test]
        public void ReadoutShowsTheDebris()
        {
            var debris = new DebrisCount { Bodies = 128, Moving = 40, Chunks = 210 };
            Assert.AreEqual("Debris 128 / 300 bodies   (40 moving, 210 chunks)", BaselineCaster.DescribeDebris(debris, 300));
            Assert.AreEqual("Debris 1 / 300 bodies   (0 moving, 1 chunk)",
                BaselineCaster.DescribeDebris(new DebrisCount { Bodies = 1, Chunks = 1 }, 300));
        }

        [Test]
        public void ReadoutTellsHitsOnFallenPiecesApart()
        {
            var b = new BreakResult { PieceCount = 40, BrokenCount = 6, ChunksNow = 296, BodiesNow = 9, Milliseconds = 12.34, Frames = 3, LongestFrame = 7.89 };
            Assert.AreEqual("Last break: 40 pieces from 6 chunks   (now 9 bodies)\n   12.3 ms over 3 frames, longest 7.9 ms",
                BaselineCaster.DescribeLastBreak(b));
            b.LandingDepth = 2;
            Assert.AreEqual("Last landing (depth 2): 40 pieces from 6 chunks   (now 9 bodies)\n   12.3 ms over 3 frames, longest 7.9 ms",
                BaselineCaster.DescribeLastBreak(b));
            b.EvaporatedCount = 3;
            b.TooSmallCount = 2;   // shown together
            StringAssert.EndsWith("longest 7.9 ms   5 dissolved", BaselineCaster.DescribeLastBreak(b));
            b.EvaporatedCount = b.TooSmallCount = 0;
            b.LargeParts = 3;
            StringAssert.StartsWith("Last landing (depth 2, split in 3): 40 pieces", BaselineCaster.DescribeLastBreak(b));
        }
    }
}
