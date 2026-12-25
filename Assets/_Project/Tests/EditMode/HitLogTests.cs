using System;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the list of recorded hits (Step 2 slice 4b): numbering, floor hits left out, and
    /// tower-relative values when the tower is moved and turned.
    /// </summary>
    public class HitLogTests
    {
        private GameObject tower;
        private ImpactTarget slab;
        private ImpactTarget floor;
        private HitLog log;

        [SetUp]
        public void SetUp()
        {
            tower = new GameObject("HitLogTests tower");
            var slabObject = new GameObject("slab");
            slabObject.transform.SetParent(tower.transform, false);
            slabObject.transform.localPosition = new Vector3(2f, 5f, 1f); // must not affect the result
            slab = ImpactTarget.AddTo(slabObject, 87, tower.transform);

            var floorObject = new GameObject("floor");
            floorObject.transform.SetParent(tower.transform, false);
            floor = ImpactTarget.AddTo(floorObject, ImpactTarget.FloorId, null);
            log = new HitLog(12345u);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(tower);

        private static void AssertNear(Vector3 expected, Vector3 actual, string what)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(1e-4f),
                $"{what}: expected {expected}, got {actual}");
        }

        [Test]
        public void RecordHoldsEverythingItWasGiven()
        {
            Assert.IsTrue(log.TryRecord(slab, 0.6f, 3, new Vector3(3f, 5f, 0.25f), Vector3.left, out HitRecord hit));
            Assert.AreEqual(0, hit.Number);
            Assert.AreEqual(87, hit.SlabId);
            Assert.AreEqual(0.6f, hit.Power);
            Assert.AreEqual(3, hit.Tier);
            Assert.AreEqual(1667532479u, hit.Seed, "Pinned seed for save seed 12345, hit 0");
            AssertNear(new Vector3(3f, 5f, 0.25f), hit.WorldPosition, "World position");
            AssertNear(Vector3.left, hit.WorldDirection, "World direction");
            // The tower stands at the origin unturned, so tower-relative equals world.
            AssertNear(new Vector3(3f, 5f, 0.25f), hit.LocalPosition, "Tower-relative position");
            AssertNear(Vector3.left, hit.LocalDirection, "Tower-relative direction");
        }

        [Test]
        public void TowerRelativeValuesAreRightWhenTheTowerIsMovedAndTurned()
        {
            // Turned 90 degrees about up: the tower's own +X points along world -Z, its +Z along world +X.
            tower.transform.SetPositionAndRotation(new Vector3(100f, 10f, -50f), Quaternion.Euler(0f, 90f, 0f));

            // 3 m along the tower's +X, 5 m up, 0.25 m along its +Z, flying along the tower's -X.
            var world = new Vector3(100.25f, 15f, -53f);
            Assert.IsTrue(log.TryRecord(slab, 0f, 1, world, Vector3.forward, out HitRecord hit));

            AssertNear(new Vector3(3f, 5f, 0.25f), hit.LocalPosition, "Tower-relative position");
            AssertNear(Vector3.left, hit.LocalDirection, "Tower-relative direction");
            AssertNear(world, hit.WorldPosition, "World position");
            AssertNear(Vector3.forward, hit.WorldDirection, "World direction");
        }

        [Test]
        public void SameSpotOnATiltedTowerGivesTheSameTowerRelativeValues()
        {
            var spot = new Vector3(3f, 5f, 0.25f);
            Vector3 travel = new Vector3(-1f, -0.2f, 0.4f).normalized;
            tower.transform.SetPositionAndRotation(new Vector3(-20f, 3f, 7f), Quaternion.Euler(20f, 135f, -10f));

            log.TryRecord(slab, 0f, 1, tower.transform.TransformPoint(spot),
                tower.transform.TransformDirection(travel), out HitRecord hit);
            AssertNear(spot, hit.LocalPosition, "Tower-relative position");
            AssertNear(travel, hit.LocalDirection, "Tower-relative direction");
        }

        [Test]
        public void HitsAreNumberedFromZeroAndFloorHitsUseNoNumber()
        {
            for (int i = 0; i < 5; i++)
            {
                Assert.IsFalse(log.TryRecord(floor, 1f, 4, Vector3.zero, Vector3.down, out _), "Floor hit");
                Assert.IsFalse(log.TryRecord(null, 1f, 4, Vector3.zero, Vector3.down, out _), "Unlabelled object");
                Assert.IsTrue(log.TryRecord(slab, 1f, 4, Vector3.zero, Vector3.down, out HitRecord hit));
                Assert.AreEqual(i, hit.Number);
                Assert.AreEqual(HitSeed.For(12345u, i), hit.Seed);
            }
            Assert.AreEqual(5, log.Hits.Count);
            for (int i = 0; i < 5; i++) Assert.AreEqual(i, log.Hits[i].Number, "Order in the list");
        }

        [Test]
        public void SlabWithNoStructureIsAnError()
        {
            ImpactTarget lost = ImpactTarget.AddTo(new GameObject("lost slab"), 3, null);
            try
            {
                Assert.Throws<InvalidOperationException>(() =>
                    log.TryRecord(lost, 0f, 1, Vector3.zero, Vector3.down, out _));
                Assert.AreEqual(0, log.Hits.Count);
            }
            finally
            {
                Object.DestroyImmediate(lost.gameObject);
            }
        }

        [Test]
        public void ReadoutShowsNumberChunkTierSeedAndTowerPosition()
        {
            log.TryRecord(slab, 0.6f, 3, new Vector3(3f, 5f, 0.25f), Vector3.left, out _);
            Assert.AreEqual("Last hit #0   chunk 87   tier 3   seed 1667532479\n   on tower (3.00, 5.00, 0.25)",
                BaselineCaster.DescribeLastHit(log.Hits));
            Assert.AreEqual("Last hit: none yet\n", BaselineCaster.DescribeLastHit(new HitLog(1u).Hits));
        }

        [Test]
        public void AfterLoadingNumbersAndSeedsGoOn()
        {
            Assert.AreEqual(0, log.NextNumber);
            var loaded = new HitLog(12345u, 7);
            Assert.AreEqual(7, loaded.NextNumber);
            Assert.AreEqual(12345u, loaded.SaveSeed);
            for (int i = 0; i < 2; i++)
            {
                Assert.IsTrue(loaded.TryRecord(slab, 0.5f, 3, Vector3.zero, Vector3.forward, out HitRecord record));
                Assert.AreEqual(7 + i, record.Number);
                Assert.AreEqual(HitSeed.For(12345u, 7 + i), record.Seed);
            }
            Assert.AreEqual(9, loaded.NextNumber);
            Assert.AreEqual(2, loaded.Hits.Count);
        }

        [Test]
        public void TheOldestHitsAreDroppedAndNumbersAndSeedsGoOn()
        {
            var capped = new HitLog(12345u, 0, 5);
            for (int i = 0; i < 23; i++)
            {
                Assert.AreEqual(i, capped.NextNumber);
                Assert.IsTrue(capped.TryRecord(slab, 0.5f, 3, new Vector3(i, 0f, 0f), Vector3.forward, out HitRecord record));
                Assert.AreEqual(i, record.Number);
                Assert.AreEqual(HitSeed.For(12345u, i), record.Seed);
                int kept = Math.Min(i + 1, 5);
                Assert.AreEqual(kept, capped.Hits.Count);
                for (int k = 0; k < kept; k++) Assert.AreEqual(i + 1 - kept + k, capped.Hits[k].Number, "The most recent, oldest first");
            }
        }

        [Test]
        public void EarlierHitsAreTakenOverUpToTheCap()
        {
            for (int i = 0; i < 6; i++) log.TryRecord(slab, 0.5f, 3, new Vector3(i, 0f, 0f), Vector3.forward, out _);
            var next = new HitLog(12345u, 6, 4, log.Hits);
            Assert.AreEqual(6, next.NextNumber);
            Assert.AreEqual(4, next.Hits.Count);
            Assert.AreEqual(2, next.Hits[0].Number);
            next.TryRecord(slab, 0.5f, 3, Vector3.zero, Vector3.forward, out HitRecord record);
            Assert.AreEqual(6, record.Number);
            Assert.AreEqual(4, next.Hits.Count);
            Assert.Throws<ArgumentException>(() => new HitLog(12345u, 9, 4, log.Hits), "Hits 6 to 8 are missing");
        }
    }
}
