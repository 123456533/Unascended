using System;
using NUnit.Framework;
using Unascended.Magic;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks FluxPool (Step 2 slice 2a): the placeholder flux bar starts full, spends,
    /// refuses a spend it cannot pay in full without spending anything, and refills per second
    /// up to its capacity. Owner-approved placeholders: capacity 100, refill 10 per second.
    /// </summary>
    public class FluxPoolTests
    {
        private const string CasterPath = "Assets/_Project/Data/Caster/BaselineCaster.asset";
        private const float Tolerance = 0.0001f;

        private static FluxPool MakePool() => new FluxPool(100f, 10f);

        [Test]
        public void StartsFull()
        {
            var pool = MakePool();
            Assert.AreEqual(100f, pool.Capacity);
            Assert.AreEqual(100f, pool.Current);
            Assert.AreEqual(1f, pool.Fraction);
        }

        [Test]
        public void PoolFromTheRealDataFileStartsFullAt100()
        {
            var caster = AssetDatabase.LoadAssetAtPath<BaselineCasterData>(CasterPath);
            Assert.IsNotNull(caster, "Could not load " + CasterPath);
            var pool = new FluxPool(caster.FluxCapacity, caster.FluxRefillPerSecond);
            Assert.AreEqual(100f, pool.Current);
            Assert.AreEqual(10f, pool.RefillPerSecond);
        }

        [Test]
        public void SpendingTakesFluxAway()
        {
            var pool = MakePool();
            Assert.IsTrue(pool.TrySpend(78f));
            Assert.AreEqual(22f, pool.Current, Tolerance);
            Assert.AreEqual(0.22f, pool.Fraction, Tolerance);
        }

        // Owner decision 2026-12-21: a click with less flux left than the cost does nothing.
        [Test]
        public void SpendThatIsTooBigIsRefusedAndSpendsNothing()
        {
            var pool = MakePool();
            pool.TrySpend(78f);
            Assert.IsFalse(pool.CanAfford(30f));
            Assert.IsFalse(pool.TrySpend(30f));
            Assert.AreEqual(22f, pool.Current, Tolerance, "A refused spend must not take any flux");
        }

        [Test]
        public void SpendingExactlyEverythingIsAllowed()
        {
            var pool = MakePool();
            Assert.IsTrue(pool.TrySpend(100f));
            Assert.AreEqual(0f, pool.Current);
            Assert.IsTrue(pool.TrySpend(0f), "A free cast is always affordable");
            Assert.IsFalse(pool.TrySpend(0.01f));
        }

        [Test]
        public void RefillsTenPerSecond()
        {
            var pool = MakePool();
            pool.TrySpend(78f);
            pool.Refill(1f);
            Assert.AreEqual(32f, pool.Current, Tolerance);
            pool.Refill(0.5f);
            Assert.AreEqual(37f, pool.Current, Tolerance);
        }

        [Test]
        public void RefillOverManyFramesAddsUp()
        {
            var pool = MakePool();
            pool.TrySpend(50f);
            for (int i = 0; i < 60; i++) pool.Refill(1f / 60f);
            Assert.AreEqual(60f, pool.Current, 0.001f, "One second of 60 frames should add about 10");
        }

        [Test]
        public void RefillStopsAtCapacity()
        {
            var pool = MakePool();
            pool.TrySpend(5f);
            pool.Refill(10f);
            Assert.AreEqual(100f, pool.Current);
        }

        [Test]
        public void EmptyBarTakesTenSecondsToFill()
        {
            var pool = MakePool();
            pool.TrySpend(100f);
            pool.Refill(9.9f);
            Assert.Less(pool.Current, 100f);
            pool.Refill(0.1f);
            Assert.AreEqual(100f, pool.Current, Tolerance);
        }

        [Test]
        public void RefillToFullFillsAtOnce()
        {
            var pool = MakePool();
            pool.TrySpend(98.9f);
            pool.RefillToFull();
            Assert.AreEqual(100f, pool.Current);
        }

        [Test]
        public void ZeroRefillRateNeverRefills()
        {
            var pool = new FluxPool(100f, 0f);
            pool.TrySpend(40f);
            pool.Refill(100f);
            Assert.AreEqual(60f, pool.Current, Tolerance);
        }

        [Test]
        public void BadInputThrows()
        {
            Assert.Throws<ArgumentException>(() => new FluxPool(0f, 10f));
            Assert.Throws<ArgumentException>(() => new FluxPool(float.NaN, 10f));
            Assert.Throws<ArgumentException>(() => new FluxPool(float.PositiveInfinity, 10f));
            Assert.Throws<ArgumentException>(() => new FluxPool(100f, -1f));
            Assert.Throws<ArgumentException>(() => new FluxPool(100f, float.NaN));

            var pool = MakePool();
            Assert.Throws<ArgumentException>(() => pool.TrySpend(-1f));
            Assert.Throws<ArgumentException>(() => pool.TrySpend(float.NaN));
            Assert.Throws<ArgumentException>(() => pool.TrySpend(float.PositiveInfinity));
            Assert.Throws<ArgumentException>(() => pool.Refill(-0.1f));
            Assert.Throws<ArgumentException>(() => pool.Refill(float.NaN));
            Assert.AreEqual(100f, pool.Current, "Bad input must not change the bar");
        }
    }
}
