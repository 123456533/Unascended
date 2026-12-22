using NUnit.Framework;
using Unascended.Magic;
using Unity.Mathematics;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the icicle's flight (Step 2 slice 3b): a straight line at the data file's speed
    /// (40 m/s), no drop, gone after the data file's lifetime (3 s).
    /// </summary>
    public class IcicleFlightTests
    {
        private const string IciclePath = "Assets/_Project/Data/Spells/Icicle.asset";
        private const float Tolerance = 1e-4f;

        private static IcicleFlight FromRealData(float3 origin, float3 direction)
        {
            var icicle = AssetDatabase.LoadAssetAtPath<IcicleSpellData>(IciclePath);
            Assert.IsNotNull(icicle, "Could not load " + IciclePath);
            return new IcicleFlight(origin, direction, icicle.FlightSpeed, icicle.LifetimeSeconds);
        }

        private static void AssertNear(float3 expected, float3 actual, string message)
        {
            Assert.That(math.distance(expected, actual), Is.LessThan(Tolerance),
                $"{message}: expected {expected}, got {actual}");
        }

        [Test]
        public void StartsAtTheOrigin()
        {
            IcicleFlight f = FromRealData(new float3(1f, 2f, 3f), new float3(0f, 0f, 1f));
            AssertNear(new float3(1f, 2f, 3f), f.PositionAt(0f), "At t = 0");
        }

        [TestCase(0.5f, 20f)]
        [TestCase(1f, 40f)]
        [TestCase(2.5f, 100f)]
        public void TravelsFortyMetresPerSecondInAStraightLine(float seconds, float metres)
        {
            var origin = new float3(0f, 12f, -28f);
            IcicleFlight f = FromRealData(origin, new float3(0f, 0f, 1f));
            AssertNear(origin + new float3(0f, 0f, metres), f.PositionAt(seconds), $"At t = {seconds}");
        }

        [Test]
        public void HasNoDrop()
        {
            // Fired level, it stays at the same height the whole time.
            IcicleFlight f = FromRealData(new float3(0f, 5f, 0f), new float3(1f, 0f, 0f));
            for (int i = 0; i <= 30; i++)
                Assert.AreEqual(5f, f.PositionAt(i * 0.1f).y, Tolerance, $"Height at t = {i * 0.1f}");
        }

        [Test]
        public void SlantedDirectionIsMadeLengthOneSoSpeedStaysForty()
        {
            // Direction given with length 6; it must still cover exactly 40 m in one second.
            IcicleFlight f = FromRealData(float3.zero, new float3(0f, 3.6f, 4.8f));
            AssertNear(new float3(0f, 0.6f, 0.8f), f.Direction, "Direction");
            Assert.AreEqual(40f, math.length(f.PositionAt(1f)), Tolerance, "Distance after 1 s");
            AssertNear(new float3(0f, 24f, 32f), f.PositionAt(1f), "Position after 1 s");
        }

        [Test]
        public void DisappearsAfterThreeSeconds()
        {
            IcicleFlight f = FromRealData(float3.zero, new float3(0f, 0f, 1f));
            Assert.IsFalse(f.IsExpired(0f));
            Assert.IsFalse(f.IsExpired(2.99f));
            Assert.IsTrue(f.IsExpired(3f), "Gone at exactly 3 s");
            Assert.IsTrue(f.IsExpired(3.5f));
            Assert.AreEqual(120f, math.length(f.PositionAt(f.Lifetime)), Tolerance, "Furthest it gets: 120 m");
        }

        [Test]
        public void ZeroDirectionThrows()
        {
            Assert.Throws<System.ArgumentException>(() => new IcicleFlight(float3.zero, float3.zero, 40f, 3f));
        }

        [TestCase(0f, 3f)]
        [TestCase(-40f, 3f)]
        [TestCase(float.NaN, 3f)]
        [TestCase(40f, 0f)]
        [TestCase(40f, float.PositiveInfinity)]
        public void BadSpeedOrLifetimeThrows(float speed, float lifetime)
        {
            Assert.Throws<System.ArgumentException>(
                () => new IcicleFlight(float3.zero, new float3(0f, 0f, 1f), speed, lifetime));
        }

        [Test]
        public void NonFiniteOriginThrows()
        {
            Assert.Throws<System.ArgumentException>(
                () => new IcicleFlight(new float3(float.NaN, 0f, 0f), new float3(0f, 0f, 1f), 40f, 3f));
        }

        // ---- Slice 4a: the stretch of path checked for hits each frame ----

        [Test]
        public void TipIsOneLengthAheadOfTheBackEnd()
        {
            IcicleFlight f = FromRealData(new float3(0f, 5f, 0f), new float3(1f, 0f, 0f));
            AssertNear(new float3(2f, 5f, 0f), f.TipAt(0f, 2f), "At firing");
            AssertNear(new float3(22f, 5f, 0f), f.TipAt(0.5f, 2f), "After 0.5 s (20 m)");
        }

        [Test]
        public void FirstStretchStartsAtTheBackEndSoAGrownTipIsCovered()
        {
            IcicleFlight f = FromRealData(new float3(0f, 0f, 0f), new float3(0f, 0f, 1f));
            f.SweepFor(0f, 1f / 60f, 5f, out float3 start, out float3 end);
            AssertNear(new float3(0f, 0f, 0f), start, "Starts at the back end, behind the 5 m tip");
            AssertNear(new float3(0f, 0f, 5f + 40f / 60f), end, "Ends at the tip after one frame");
        }

        [Test]
        public void LaterStretchStartsJustBehindTheLastTip()
        {
            IcicleFlight f = FromRealData(new float3(0f, 0f, 0f), new float3(0f, 0f, 1f));
            f.SweepFor(0.5f, 0.6f, 1f, out float3 start, out float3 end);
            AssertNear(new float3(0f, 0f, 21f - IcicleFlight.SweepOverlap), start, "Last tip, minus the small overlap");
            AssertNear(new float3(0f, 0f, 25f), end, "Tip now");
        }

        [Test]
        public void StretchStopsAtTheLifetime()
        {
            IcicleFlight f = FromRealData(new float3(0f, 0f, 0f), new float3(0f, 0f, 1f));
            f.SweepFor(2.9f, 3.5f, 1f, out _, out float3 end);
            AssertNear(new float3(0f, 0f, 121f), end, "Tip at exactly 3 s (120 m + 1 m length), not 3.5 s");
        }

        [TestCase(30f)]
        [TestCase(60f)]
        [TestCase(144f)]
        public void StretchesJoinWithNoGapsAtAnyFrameRate(float fps)
        {
            IcicleFlight f = FromRealData(new float3(0f, 0f, 0f), new float3(0f, 0f, 1f));
            float dt = 1f / fps;
            float previousEnd = 0f;
            float age = 0f;
            while (!f.IsExpired(age))
            {
                float before = age;
                age += dt;
                f.SweepFor(before, age, 0.2f, out float3 start, out float3 end);
                Assert.That(start.z, Is.LessThanOrEqualTo(previousEnd + 1e-5f), $"Gap before the stretch starting at {start.z}");
                Assert.That(end.z, Is.GreaterThan(start.z), "Stretch goes forward");
                previousEnd = end.z;
            }
            Assert.That(previousEnd, Is.EqualTo(120.2f).Within(1e-3f), "Last stretch ends at the tip at 3 s");
        }
    }
}
