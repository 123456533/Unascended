using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// The part of <see cref="FallingTests"/> about pieces that dissolve (Step 4 slice 4e): the right ones go, no other
    /// stone is lost, and records still give the same chunks.
    /// </summary>
    public partial class FallingTests
    {
        private static double Volume(LiveChunks list) => Enumerable.Range(0, list.Count).Sum(i => list.VolumeOf(i));

        private BreakResult HitFront(Evaporation evaporation, out HitRecord record, float force = 0f)
        {
            Assert.IsTrue(tower.RaycastStanding(Front, Vector3.left, 100f, out RaycastHit hit));
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, 4, hit.point,
                Vector3.left, out record, out BreakResult result, force, force > 0f ? 40f : 0f, evaporation));
            return result;
        }

        private static double Distance(LiveChunks list, int i, float3 hit) =>
            math.distance(SpreadFracture.ClosestPoint(list.Shapes, i, hit), (double3)hit);

        [Test]
        public void PiecesHitDirectlyDissolveAndNothingElseIsLost()
        {
            double before = Volume(tower.Live);
            BreakResult result = HitFront(new Evaporation(1f, 0.6f), out HitRecord record);
            tower.FinishBuilding();
            TestContext.WriteLine($"{result.EvaporatedCount} of {result.PieceCount} pieces dissolved, {result.EvaporatedVolume:0.00} m3");
            Assert.Greater(result.EvaporatedCount, 1);
            Assert.Less(result.EvaporatedCount, result.PieceCount);
            Assert.AreEqual(result.EvaporatedCount, tower.Evaporated.Count);
            Assert.AreEqual(before, Volume(tower.Live) + Volume(tower.Fallen) + result.EvaporatedVolume, before * 1e-5);
            for (int i = 0; i < tower.Evaporated.Count; i++)
                Assert.LessOrEqual(math.distance(SpreadFracture.ClosestPoint(tower.Evaporated, i, record.LocalPosition),
                    (double3)record.LocalPosition), 0.6);
            for (int i = 0; i < tower.Fallen.Count; i++)
                if (tower.Fallen[i].Loose) Assert.Greater(Distance(tower.Fallen, i, record.LocalPosition), 0.6, "Still there though hit directly");
            AssertBodiesMatchTheList();
        }

        [Test]
        public void WithoutEvaporationNothingChanges()
        {
            HitFront(default, out _);
            float3[] standing = CornersOf(tower.Live), fell = CornersOf(tower.Fallen);
            Respawn(12345u);
            Assert.AreEqual(0, HitFront(new Evaporation(0f, 5f), out _).EvaporatedCount);
            CollectionAssert.AreEqual(standing, CornersOf(tower.Live));
            CollectionAssert.AreEqual(fell, CornersOf(tower.Fallen));
        }

        [Test]
        public void ASmallerShareDissolvesTheNearestPiecesFirstAndTheNearestAlways()
        {
            BreakResult all = HitFront(new Evaporation(1f, 1.5f), out _);
            Respawn(12345u);
            BreakResult half = HitFront(new Evaporation(0.5f, 1.5f), out HitRecord record);
            Assert.Greater(half.EvaporatedCount, 0);
            Assert.Less(half.EvaporatedCount, all.EvaporatedCount);
            Assert.GreaterOrEqual(half.EvaporatedVolume, 0.5 * all.EvaporatedVolume - 1e-9);
            double furthest = Enumerable.Range(0, tower.Evaporated.Count).Max(i => math.distance(
                SpreadFracture.ClosestPoint(tower.Evaporated, i, record.LocalPosition), (double3)record.LocalPosition));
            for (int i = 0; i < tower.Fallen.Count; i++)
                if (tower.Fallen[i].Loose) Assert.GreaterOrEqual(Distance(tower.Fallen, i, record.LocalPosition), furthest);
            Respawn(12345u);
            Assert.AreEqual(1, HitFront(new Evaporation(1f, 0f), out _).EvaporatedCount, "The piece at the impact point");
        }

        [Test]
        public void DissolvingWorksTheSameOnAMovedBody()
        {
            Rigidbody top = MovedTop();
            double before = FallenVolume() + tower.Dissolved.Volume;
            Vector3 from = top.worldCenterOfMass - top.rotation * Vector3.right * 40f;
            Assert.IsTrue(Physics.Raycast(from, top.rotation * Vector3.right, out RaycastHit hit, 80f));
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, 4, hit.point,
                top.rotation * Vector3.right, out _, out BreakResult result, 0f, 0f, new Evaporation(1f, 0.6f)));
            Assert.Greater(result.EvaporatedCount, 0);
            for (int i = 0; i < tower.Evaporated.Count; i++)
            {
                Vector3 corner = tower.Evaporated.Corners[tower.Evaporated.Pieces[i].CornerStart];
                Vector3 there = tower.EvaporatedPose.position + tower.EvaporatedPose.rotation * corner;
                Assert.Less(Vector3.Distance(there, hit.point), 4f, "Drawn where the body is now");
            }
            tower.FinishBuilding();
            AssertBodiesMatchTheList();
            Assert.AreEqual(before, FallenVolume() + tower.Dissolved.Volume + result.EvaporatedVolume, before * 1e-5);
        }

        [Test]
        public void ABodyThatDissolvesCompletelyLeavesNothingBehind()
        {
            Hit(Front, Vector3.left, 4);
            tower.FinishBuilding();
            Rigidbody piece = tower.Bodies.Where(IsLoose).OrderByDescending(b => b.mass).First();
            int bodies = tower.Bodies.Count, chunks = tower.Fallen.Count;
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, ChunksIn(piece)[0], 1f, 4, piece.worldCenterOfMass, Vector3.left,
                out _, out BreakResult result, 3000f, 40f, new Evaporation(1f, 100f)));
            Assert.AreEqual(result.PieceCount, result.EvaporatedCount);
            tower.FinishBuilding();
            Assert.IsTrue(piece == null);
            Assert.AreEqual(bodies - 1, tower.Bodies.Count);
            Assert.AreEqual(chunks - 1, tower.Fallen.Count);
            AssertBodiesMatchTheList();
            for (int i = 0; i < 20; i++) StepPhysics();
        }

        [Test]
        public void DissolvedPiecesTakeTheirShareOfTheForceWithThem()
        {
            float Fastest()
            {
                tower.FinishBuilding();
                return tower.Bodies.Max(b => b.linearVelocity.magnitude);
            }
            HitFront(default, out _, 300f);
            float without = Fastest();
            Respawn(12345u);
            HitFront(new Evaporation(1f, 0.6f), out _, 300f);
            Assert.LessOrEqual(Fastest(), without * 1.001f, "Nothing flies faster than before");
        }

        [Test]
        public void RecordsWithDissolvingGiveTheSameChunks()
        {
            tower.MostBodies = 10000;   // it compares or adds up all debris, more than the cap of 300
            HitFront(new Evaporation(1f, 0.6f), out _);   // the wall, before it falls
            tower.FinishBuilding();
            Cut(60, out _);
            int before = log.Hits.Count;
            for (int n = 0; n < 4; n++)
            {
                for (int i = 0; i < 15; i++) StepPhysics();
                Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
                Vector3 direction = Quaternion.Euler(0f, n * 70f, 0f) * Vector3.forward;
                if (Physics.Raycast(top.worldCenterOfMass - direction * 40f, direction, out RaycastHit hit, 80f))
                    DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, 4, hit.point, direction,
                        out _, out _, 0f, 0f, new Evaporation(1f - 0.2f * n, 0.6f));
                tower.FinishBuilding();
            }
            Assert.Greater(log.Hits.Count, before + 1);
            float3[] standing = CornersOf(tower.Live), fell = CornersOf(tower.Fallen);
            HitRecord[] records = log.Hits.ToArray();
            Respawn(1u);
            foreach (HitRecord r in records) tower.TryBreak(r.SlabId, r.LocalPosition, r.Tier, r.Seed, out _, r.Evaporation);
            CollectionAssert.AreEqual(standing, CornersOf(tower.Live));
            CollectionAssert.AreEqual(fell, CornersOf(tower.Fallen));
        }
    }
}
