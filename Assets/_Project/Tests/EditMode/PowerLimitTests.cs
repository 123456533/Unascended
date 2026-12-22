using System;
using NUnit.Framework;
using Unascended.Magic;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks PowerLimit (Step 2 slice 2a): the power cap is the lower of the mastery limit
    /// (cap = mastery) and the flux limit (highest power whose cost fits in the bar's capacity).
    /// Uses the real data files for the owner's worked examples: with a full bar of 100,
    /// power 2.55 (cost 98.9) is the highest reachable and 2.60 (cost 100.8) is not.
    /// </summary>
    public class PowerLimitTests
    {
        private const string CasterPath = "Assets/_Project/Data/Caster/BaselineCaster.asset";
        private const string IciclePath = "Assets/_Project/Data/Spells/Icicle.asset";
        private const float Tolerance = 0.0001f;

        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, $"Could not load {typeof(T).Name} at {path}");
            return asset;
        }

        /// <summary>Selector, flux limit and pool built from the real data files.</summary>
        private static (PowerSelector selector, float fluxLimit, FluxPool pool, IcicleSpellData icicle) MakeFromRealData()
        {
            var caster = Load<BaselineCasterData>(CasterPath);
            var icicle = Load<IcicleSpellData>(IciclePath);
            var selector = new PowerSelector(caster.PowerStepPerNotch, caster.ScrollUnitsPerNotch);
            float fluxLimit = PowerLimit.FromFlux(icicle, caster.FluxCapacity, selector.NotchesPerUnit);
            return (selector, fluxLimit, new FluxPool(caster.FluxCapacity, caster.FluxRefillPerSecond), icicle);
        }

        // ---- The owner's worked examples ----

        [Test]
        public void FluxLimitWithTheRealDataIs2Point55()
        {
            var (_, fluxLimit, _, icicle) = MakeFromRealData();
            Assert.AreEqual(2.55f, fluxLimit, 1e-6f);
            Assert.AreEqual(98.9f, icicle.FluxCostForPower(2.55f), Tolerance, "cost at 2.55");
            Assert.AreEqual(25.19f, icicle.LengthForPower(2.55f), Tolerance, "length at 2.55");
            Assert.AreEqual(0.8875f, icicle.CastTimeForPower(2.55f), Tolerance, "cast time at 2.55");
            Assert.AreEqual(100.8f, icicle.FluxCostForPower(2.6f), Tolerance, "cost at 2.60");
        }

        [Test]
        public void WithHighMasteryScrollingStopsAt2Point55NotAt2Point60()
        {
            var (selector, fluxLimit, _, _) = MakeFromRealData();
            selector.SetCap(PowerLimit.Combined(PowerLimit.FromMastery(10f), fluxLimit));
            selector.AddScroll(100f);
            Assert.AreEqual(2.55f, selector.Power, 1e-6f, "2.55 is the highest reachable");
            Assert.AreEqual(51, selector.Notch);
            Assert.AreEqual(0, selector.AddScroll(1f), "2.60 is not reachable");
        }

        [Test]
        public void FullBarCanPayFor2Point55ButNotTwiceInARow()
        {
            var (_, _, pool, icicle) = MakeFromRealData();
            float cost = icicle.FluxCostForPower(2.55f);
            Assert.IsTrue(pool.TrySpend(cost));
            Assert.AreEqual(1.1f, pool.Current, Tolerance);
            Assert.IsFalse(pool.TrySpend(cost), "Second cast at once: too little flux, nothing happens");
            Assert.AreEqual(1.1f, pool.Current, Tolerance);
        }

        [Test]
        public void FullBarCanNotPayFor2Point60()
        {
            var (_, _, pool, icicle) = MakeFromRealData();
            Assert.IsFalse(pool.CanAfford(icicle.FluxCostForPower(2.6f)));
        }

        // ---- Mastery limit ----

        [Test]
        public void StartingMasteryOfOneAllowsPowerOne()
        {
            var (selector, fluxLimit, _, _) = MakeFromRealData();
            float mastery = Load<BaselineCasterData>(CasterPath).StartingMastery;
            selector.SetCap(PowerLimit.Combined(PowerLimit.FromMastery(mastery), fluxLimit));
            selector.AddScroll(100f);
            Assert.AreEqual(1f, selector.Power, "Mastery limit (1) is lower than the flux limit (2.55)");
        }

        [Test]
        public void MasteryTwoAllowsPowerTwo()
        {
            var (selector, fluxLimit, _, _) = MakeFromRealData();
            selector.SetCap(PowerLimit.Combined(PowerLimit.FromMastery(2f), fluxLimit));
            selector.AddScroll(100f);
            Assert.AreEqual(2f, selector.Power, 0f);
        }

        [Test]
        public void LoweringMasteryPullsPowerDown()
        {
            var (selector, fluxLimit, _, _) = MakeFromRealData();
            selector.SetCap(PowerLimit.Combined(PowerLimit.FromMastery(2f), fluxLimit));
            selector.AddScroll(100f);
            selector.SetCap(PowerLimit.Combined(PowerLimit.FromMastery(1.25f), fluxLimit));
            Assert.AreEqual(1.25f, selector.Power, 0f);
        }

        [TestCase(1f, 1, 1.25f)]
        [TestCase(1f, -1, 0.75f)]
        [TestCase(0.25f, -3, 0f)]   // cannot go below 0
        [TestCase(0f, -1, 0f)]
        [TestCase(1f, 1000, 251f)]  // no upper limit
        public void MasteryStepsByAQuarterAndStopsAtZero(float mastery, int steps, float expected)
        {
            Assert.AreEqual(expected, PowerLimit.StepMastery(mastery, steps, 0.25f), Tolerance);
        }

        [Test]
        public void NegativeMasteryGivesALimitOfZero()
        {
            Assert.AreEqual(0f, PowerLimit.FromMastery(-1f));
        }

        // ---- Flux limit edge cases ----

        [Test]
        public void CostExactlyEqualToCapacityIsAllowed()
        {
            // Cost 2 at power 0, 40 at power 1: power 2 costs exactly 78.
            Assert.AreEqual(2f, PowerLimit.FromFlux(2f, 40f, 78f, 20), 1e-6f);
        }

        [Test]
        public void CapacityJustUnderANotchCostRoundsDown()
        {
            Assert.AreEqual(2.55f, PowerLimit.FromFlux(2f, 40f, 100.79f, 20), 1e-6f);
            // 100.7999 is so close to 100.8 that the first guess lands on 2.60; the cost check must catch it.
            Assert.AreEqual(2.55f, PowerLimit.FromFlux(2f, 40f, 100.7999f, 20), 1e-6f);
        }

        [Test]
        public void FluxLimitNeverCostsMoreThanTheCapacity()
        {
            // Many capacities, including ones just below a notch's cost.
            for (int i = 0; i <= 2000; i++)
            {
                float capacity = 2f + i * 0.0499f;
                float limit = PowerLimit.FromFlux(2f, 40f, capacity, 20);
                Assert.LessOrEqual(IcicleSpellData.Blend(2f, 40f, limit), capacity, $"capacity {capacity}");
                float nextNotch = ((int)Math.Round(limit * 20f) + 1) / 20f;
                Assert.Greater(IcicleSpellData.Blend(2f, 40f, nextNotch), capacity,
                    $"capacity {capacity}: the next notch up should not fit");
            }
        }

        [Test]
        public void CostThatDoesNotRiseNeverLimitsPower()
        {
            Assert.AreEqual(float.PositiveInfinity, PowerLimit.FromFlux(5f, 5f, 100f, 20));
        }

        [Test]
        public void CapacityBelowTheCheapestCastGivesZero()
        {
            Assert.AreEqual(0f, PowerLimit.FromFlux(2f, 40f, 1f, 20));
        }

        [Test]
        public void CombinedIsTheLowerLimit()
        {
            Assert.AreEqual(1f, PowerLimit.Combined(1f, 2.55f));
            Assert.AreEqual(2.55f, PowerLimit.Combined(3f, 2.55f));
            Assert.AreEqual(3f, PowerLimit.Combined(3f, float.PositiveInfinity));
        }

        [Test]
        public void BadInputThrows()
        {
            Assert.Throws<ArgumentException>(() => PowerLimit.FromMastery(float.NaN));
            Assert.Throws<ArgumentException>(() => PowerLimit.StepMastery(1f, 1, 0f));
            Assert.Throws<ArgumentException>(() => PowerLimit.StepMastery(float.NaN, 1, 0.25f));
            Assert.Throws<ArgumentException>(() => PowerLimit.FromFlux(2f, 40f, float.NaN, 20));
            Assert.Throws<ArgumentException>(() => PowerLimit.FromFlux(2f, 40f, 100f, 0));
            Assert.Throws<ArgumentNullException>(() => PowerLimit.FromFlux(null, 100f, 20));
            Assert.Throws<ArgumentException>(() => PowerLimit.Combined(float.NaN, 1f));
        }
    }
}
