using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks icicle impacts (Step 2 slice 4a) against the real tower and the real Icicle data,
    /// without Play mode: an icicle stops at the tower's surface at the expected point and on the
    /// expected frame, the same hit is found at 30, 60 and 144 frames per second, a power 0 icicle
    /// cannot slip through a slab, floor hits are labelled as floor, and misses still vanish at 3 s.
    ///
    /// The tower is 12-sided; side 0's flat outer face is the plane x = 3 (TowerSpawnerTests), so a
    /// shot along -X at height 5 hits it at x = 3.
    /// </summary>
    public class IcicleImpactTests
    {
        private const string TowerPath = "Assets/_Project/Data/Towers/BaselineTower.asset";
        private const string IciclePath = "Assets/_Project/Data/Spells/Icicle.asset";
        private const string MaterialPath = "Assets/_Project/Art/Materials/IcicleIce.mat";

        private GameObject host;
        private TowerSpawner spawner;
        private GameObject icicleParent;
        private IcicleProjectiles icicles;
        private IcicleSpellData spell;

        [SetUp]
        public void SetUp()
        {
            spell = AssetDatabase.LoadAssetAtPath<IcicleSpellData>(IciclePath);
            var tower = AssetDatabase.LoadAssetAtPath<TowerData>(TowerPath);
            Assert.IsNotNull(spell, IciclePath);
            Assert.IsNotNull(tower, TowerPath);

            host = new GameObject("IcicleImpactTests tower");
            spawner = host.AddComponent<TowerSpawner>();
            var so = new SerializedObject(spawner);
            so.FindProperty("tower").objectReferenceValue = tower;
            so.ApplyModifiedPropertiesWithoutUndo();
            spawner.Spawn(); // materials left empty: the spawner warns, which does not fail tests

            icicleParent = new GameObject("IcicleImpactTests icicles");
            icicles = new IcicleProjectiles(spell, AssetDatabase.LoadAssetAtPath<Material>(MaterialPath),
                icicleParent.transform);
        }

        [TearDown]
        public void TearDown()
        {
            icicles.Dispose();
            Object.DestroyImmediate(icicleParent);
            spawner.Clear();
            Object.DestroyImmediate(host);
        }

        /// <summary>
        /// Fires one icicle and ticks at a steady frame rate until it hits or 3 s pass.
        /// Returns true with the hit, and the number of frames it took.
        /// </summary>
        private bool FlyUntilHit(Ray aim, float length, float fps, out IcicleImpact impact, out int frames)
        {
            icicles.Fire(aim, length, 0f);
            int maxFrames = Mathf.CeilToInt(spell.LifetimeSeconds * fps) + 2;
            for (frames = 1; frames <= maxFrames; frames++)
            {
                icicles.Tick(1f / fps);
                if (icicles.Impacts.Count > 0)
                {
                    Assert.AreEqual(1, icicles.Impacts.Count, "Only one icicle was fired");
                    impact = icicles.Impacts[0];
                    return true;
                }
                if (icicles.FlyingCount == 0) break;
            }
            impact = default;
            return false;
        }

        /// <summary>Slab number of the slab containing the point, or -2 if none does.</summary>
        private int SlabContaining(Vector3 point)
        {
            foreach (Transform slab in spawner.TowerRoot)
            {
                var c = slab.GetComponent<Collider>();
                if (Vector3.Distance(c.ClosestPoint(point), point) < 1e-4f)
                    return slab.GetComponent<ImpactTarget>().SlabId;
            }
            return -2;
        }

        private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance, string message)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(tolerance),
                $"{message}: expected {expected}, got {actual}");
        }

        private static readonly Ray StraightShot = new Ray(new Vector3(30f, 5f, 0.25f), Vector3.left);

        [Test]
        public void FiredIcicleStopsAtTheTowerSurfaceAtTheExpectedPointAndFrame()
        {
            float length = spell.LengthForPower(0.5f);
            Assert.IsTrue(FlyUntilHit(StraightShot, length, 60f, out IcicleImpact hit, out int frames), "No hit");

            AssertNear(new Vector3(3f, 5f, 0.25f), hit.Point, 1e-3f, "Hit point on the outer face");
            AssertNear(Vector3.right, hit.Normal, 1e-3f, "Face points back toward the shooter");
            AssertNear(Vector3.left, hit.Direction, 1e-5f, "Direction of travel");
            Assert.IsNotNull(hit.Target, "Hit collider has an ImpactTarget");
            Assert.IsFalse(hit.IsFloor);
            Assert.AreEqual(SlabContaining(hit.Point + Vector3.left * 0.01f), hit.Target.SlabId,
                "Reports the slab the point is on");

            // Back end starts 2 m along the aim (x = 28), so the tip starts at 28 - length and
            // reaches x = 3 after (25 - length) / 40 s. It must stop on the first frame that gets there.
            float seconds = (30f - spell.SpawnDistance - length - 3f) / spell.FlightSpeed;
            Assert.AreEqual(Mathf.CeilToInt(seconds * 60f), frames, "Stops on the frame the tip reaches the wall");

            Assert.AreEqual(0, icicles.FlyingCount, "The icicle disappears on impact");
            foreach (Transform child in icicleParent.transform)
                Assert.IsFalse(child.gameObject.activeSelf, child.name + " is still shown");

            icicles.Tick(1f / 60f);
            Assert.AreEqual(0, icicles.Impacts.Count, "The hit is only listed on its own frame");
        }

        [Test]
        public void TipThatGrewIntoTheWallBeforeFiringStillHitsTheOuterFace()
        {
            // Back end lands at x = 4, 1 m outside the wall; a 10 m tip already reaches x = -6.
            var aim = new Ray(new Vector3(6f, 5f, 0.25f), Vector3.left);
            Assert.IsTrue(FlyUntilHit(aim, spell.LengthForPower(1f), 60f, out IcicleImpact hit, out int frames));
            AssertNear(new Vector3(3f, 5f, 0.25f), hit.Point, 1e-3f, "Outer face, not further in");
            Assert.AreEqual(1, frames, "Found on the first frame");
        }

        [TestCase(30f, 5f, 0.25f, -1f, 0f, 0f)]        // straight at side 0's flat face
        [TestCase(25f, 14f, -18f, -25f, -5f, 18f)]     // slanted, toward the middle of the tower
        [TestCase(-12f, 2f, 9f, 1f, 0.3f, -0.8f)]      // from another side, slightly upward
        public void SameHitAt30And60And144FramesPerSecond(float ox, float oy, float oz, float dx, float dy, float dz)
        {
            var aim = new Ray(new Vector3(ox, oy, oz), new Vector3(dx, dy, dz));
            float length = spell.LengthForPower(0.25f);

            Assert.IsTrue(FlyUntilHit(aim, length, 60f, out IcicleImpact reference, out _), "No hit at 60 fps");
            Assert.IsNotNull(reference.Target);
            Assert.IsFalse(reference.IsFloor, "This shot should hit the tower");

            foreach (float fps in new[] { 30f, 144f })
            {
                Assert.IsTrue(FlyUntilHit(aim, length, fps, out IcicleImpact hit, out _), $"No hit at {fps} fps");
                Assert.AreEqual(reference.Target.SlabId, hit.Target.SlabId, $"Same slab at {fps} fps");
                AssertNear(reference.Point, hit.Point, 1e-4f, $"Same point at {fps} fps");
            }

            // Uneven frames (a stutter) give the same hit too.
            icicles.Fire(aim, length, 0f);
            IcicleImpact uneven = default;
            for (int i = 0; i < 400 && icicles.FlyingCount > 0; i++)
            {
                icicles.Tick(i % 2 == 0 ? 1f / 20f : 1f / 200f);
                if (icicles.Impacts.Count > 0) uneven = icicles.Impacts[0];
            }
            Assert.IsNotNull(uneven.Target, "No hit with uneven frames");
            Assert.AreEqual(reference.Target.SlabId, uneven.Target.SlabId, "Same slab with uneven frames");
            AssertNear(reference.Point, uneven.Point, 1e-4f, "Same point with uneven frames");
        }

        [TestCase(30f)]
        [TestCase(144f)]
        [TestCase(2f)]   // half-second frames: 20 m per frame, far more than the 1 m wall
        public void PowerZeroIcicleDoesNotSlipThroughASlab(float fps)
        {
            float length = spell.LengthForPower(0f);
            Assert.That(length, Is.LessThan(0.25f), "Power 0 is the hand-sized icicle");
            Assert.That(spell.FlightSpeed / fps, Is.GreaterThan(length),
                "Each frame moves further than the icicle is long, so sampling only the tip could skip");

            Assert.IsTrue(FlyUntilHit(StraightShot, length, fps, out IcicleImpact hit, out _),
                $"Power 0 icicle went through the tower at {fps} fps");
            AssertNear(new Vector3(3f, 5f, 0.25f), hit.Point, 1e-3f, "Stopped at the outer face");
            Assert.IsFalse(hit.IsFloor);
        }

        [Test]
        public void FloorHitIsLabelledAsFloor()
        {
            var aim = new Ray(new Vector3(10f, 10f, -10f), Vector3.down);
            Assert.IsTrue(FlyUntilHit(aim, spell.LengthForPower(0f), 60f, out IcicleImpact hit, out _), "No floor hit");
            AssertNear(new Vector3(10f, 0f, -10f), hit.Point, 1e-3f, "Top of the floor");
            Assert.IsTrue(hit.IsFloor);
            Assert.AreEqual(ImpactTarget.FloorId, hit.Target.SlabId);
            Assert.AreEqual(0, icicles.FlyingCount, "The icicle disappears on a floor hit too");
        }

        /// <summary>
        /// Fires a fixed set of shots at once (slab hits, one floor hit, far ones first so firing
        /// order is not hit order), flies them with the given frame lengths, and records the hits.
        /// </summary>
        private HitLog RecordShots(System.Func<int, float> frameSeconds)
        {
            icicles.Fire(new Ray(new Vector3(20f, 5f, 0.25f), Vector3.left), 0.2f, 0.3f);
            icicles.Fire(new Ray(new Vector3(12f, 9f, 0.25f), Vector3.left), 0.2f, 0.8f);
            icicles.Fire(new Ray(new Vector3(10f, 5f, -10f), Vector3.down), 0.2f, 1f);
            icicles.Fire(new Ray(new Vector3(8f, 13f, 0.25f), Vector3.left), 0.2f, 0.6f);
            icicles.Fire(new Ray(new Vector3(16f, 3f, 0.25f), Vector3.left), 0.2f, 0.1f);

            var tiers = AssetDatabase.LoadAssetAtPath<PowerTierTable>("Assets/_Project/Data/Tiers/PowerTiers.asset");
            var log = new HitLog(12345u);
            for (int i = 0; i < 2000 && icicles.FlyingCount > 0; i++)
            {
                icicles.Tick(frameSeconds(i));
                foreach (IcicleImpact hit in icicles.Impacts)
                    log.TryRecord(hit.Target, hit.Power, tiers.TierForPower(hit.Power), hit.Point, hit.Direction, out _);
            }
            Assert.AreEqual(0, icicles.FlyingCount, "All shots finished");
            return log;
        }

        [Test]
        public void HitRecordsAndSeedsAreTheSameAtAnyFrameRate()
        {
            HitLog reference = RecordShots(_ => 1f / 144f);
            Assert.AreEqual(4, reference.Hits.Count, "Four slab hits; the floor hit is not recorded");
            // Nearest shot lands first. Each keeps the power it was fired with.
            float[] powers = { 0.6f, 0.8f, 0.1f, 0.3f };
            int[] tiers = { 3, 4, 1, 2 };
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(powers[i], reference.Hits[i].Power, $"Power of hit {i}");
                Assert.AreEqual(tiers[i], reference.Hits[i].Tier, $"Tier of hit {i}");
            }

            // At 2 frames per second every shot lands in the same frame.
            var others = new System.Func<int, float>[]
                { _ => 1f / 30f, _ => 1f / 60f, _ => 1f / 2f, i => i % 2 == 0 ? 1f / 20f : 1f / 200f };
            for (int run = 0; run < others.Length; run++)
            {
                HitLog log = RecordShots(others[run]);
                Assert.AreEqual(reference.Hits.Count, log.Hits.Count, $"Hit count, run {run}");
                for (int i = 0; i < log.Hits.Count; i++)
                {
                    HitRecord a = reference.Hits[i], b = log.Hits[i];
                    string which = $"hit {i}, run {run}";
                    Assert.AreEqual(a.Number, b.Number, which);
                    Assert.AreEqual(a.Seed, b.Seed, which);
                    Assert.AreEqual(a.SlabId, b.SlabId, which);
                    Assert.AreEqual(a.Power, b.Power, which);
                    AssertNear(a.LocalPosition, b.LocalPosition, 1e-4f, which);
                }
            }
        }

        [Test]
        public void IcicleThatMissesStillDisappearsAfterThreeSeconds()
        {
            // Flies away from the tower, level, above the floor: nothing to hit.
            var aim = new Ray(new Vector3(30f, 5f, 0f), Vector3.right);
            icicles.Fire(aim, spell.LengthForPower(0f), 0f);
            int impacts = 0;
            for (int i = 0; i < 179; i++)
            {
                icicles.Tick(1f / 60f);
                impacts += icicles.Impacts.Count;
            }
            Assert.AreEqual(1, icicles.FlyingCount, "Still flying just before 3 s");
            icicles.Tick(2f / 60f);
            impacts += icicles.Impacts.Count;
            Assert.AreEqual(0, icicles.FlyingCount, "Gone at 3 s");
            Assert.AreEqual(0, impacts, "A miss reports no hit");
        }
    }
}
