using System;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the baseline test's Icicle spell data and destruction budgets.
    /// Loads the real data files, so a broken or edited file fails here.
    /// </summary>
    public class SpellAndBudgetTests
    {
        private const string IciclePath = "Assets/_Project/Data/Spells/Icicle.asset";
        private const string BudgetsPath = "Assets/_Project/Data/Budgets/BaselineBudgets.asset";
        private const float Tolerance = 0.0001f;

        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, $"Could not load {typeof(T).Name} at {path}");
            return asset;
        }

        // baseline-test.md: about 0.2 m at power 0 to about 10 m at power 1.
        [TestCase(0f, 0.2f)]
        [TestCase(0.5f, 5.1f)]
        [TestCase(1f, 10f)]
        public void IcicleLengthFollowsPower(float power, float expectedLength)
        {
            Assert.AreEqual(expectedLength, Load<IcicleSpellData>(IciclePath).LengthForPower(power), Tolerance);
        }

        // baseline-test.md: higher power uses more flux and has a slightly longer cast time.
        [Test]
        public void HigherPowerCostsMoreFlux()
        {
            var icicle = Load<IcicleSpellData>(IciclePath);
            Assert.Greater(icicle.FluxCostForPower(1f), icicle.FluxCostForPower(0.5f));
            Assert.Greater(icicle.FluxCostForPower(0.5f), icicle.FluxCostForPower(0f));
            Assert.Greater(icicle.FluxCostForPower(0f), 0f, "A cast should never be free.");
        }

        [Test]
        public void WeightIsThePointedShapeTimesTheDensity()
        {
            // 10 m long, 6 sides, 1.25 m corner to corner: back end 1.0149 m2, volume 3.383 m3.
            Assert.AreEqual(3102f, Load<IcicleSpellData>(IciclePath).MassForPower(1f), 2f);
            Assert.AreEqual(0.0248f, Load<IcicleSpellData>(IciclePath).MassForPower(0f), 0.0001f);
        }

        [Test]
        public void HigherPowerCastsMoreSlowly()
        {
            var icicle = Load<IcicleSpellData>(IciclePath);
            Assert.Greater(icicle.CastTimeForPower(1f), icicle.CastTimeForPower(0.5f));
            Assert.Greater(icicle.CastTimeForPower(0.5f), icicle.CastTimeForPower(0f));
        }

        [Test]
        public void PowerBelowZeroCountsAsZero()
        {
            Assert.AreEqual(0.2f, Load<IcicleSpellData>(IciclePath).LengthForPower(-0.5f), Tolerance);
        }

        // Owner decision 2026-12-21: above power 1, size, cost and cast time keep the same straight line.
        [TestCase(1.5f, 14.9f)]
        [TestCase(2f, 19.8f)]
        [TestCase(2.55f, 25.19f)]
        public void IcicleKeepsGrowingAbovePowerOne(float power, float expectedLength)
        {
            Assert.AreEqual(expectedLength, Load<IcicleSpellData>(IciclePath).LengthForPower(power), Tolerance);
        }

        [Test]
        public void PowerTwoGivesTheWorkedExample()
        {
            var icicle = Load<IcicleSpellData>(IciclePath);
            Assert.AreEqual(19.8f, icicle.LengthForPower(2f), Tolerance, "length in metres");
            Assert.AreEqual(78f, icicle.FluxCostForPower(2f), Tolerance, "flux cost");
            Assert.AreEqual(0.75f, icicle.CastTimeForPower(2f), Tolerance, "cast time in seconds");
        }

        [Test]
        public void InfinitePowerThrows()
        {
            var icicle = Load<IcicleSpellData>(IciclePath);
            Assert.Throws<ArgumentException>(() => icicle.LengthForPower(float.PositiveInfinity));
        }

        [Test]
        public void NaNPowerThrows()
        {
            var icicle = Load<IcicleSpellData>(IciclePath);
            Assert.Throws<ArgumentException>(() => icicle.FluxCostForPower(float.NaN));
        }

        [Test]
        public void BudgetCapsLiveChunksAt300()
        {
            Assert.AreEqual(300, Load<DestructionBudgets>(BudgetsPath).MaxLivePhysicsChunks);
        }

        [Test]
        public void MinimumChunkSizeIsSensible()
        {
            // Not a design rule, a sanity check: the minimum must be positive, and well under
            // the 20 m tower, so that fracture has room to make shards before they dissolve.
            float min = Load<DestructionBudgets>(BudgetsPath).MinChunkSize;
            Assert.Greater(min, 0f);
            Assert.Less(min, 1f);
        }
    }
}
