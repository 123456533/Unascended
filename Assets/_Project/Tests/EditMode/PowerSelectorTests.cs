using System;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks PowerSelector (Step 2, slices 1 and 2a): scroll notches move power in exact steps,
    /// stop at 0 and at the cap (1 at the start, higher caps allowed), and land on the right tier.
    /// </summary>
    public class PowerSelectorTests
    {
        private const string CasterPath = "Assets/_Project/Data/Caster/BaselineCaster.asset";
        private const string TiersPath = "Assets/_Project/Data/Tiers/PowerTiers.asset";

        private static PowerSelector MakeSelector() => new PowerSelector(0.05f, 1f);

        [Test]
        public void StartsAtZero()
        {
            var selector = MakeSelector();
            Assert.AreEqual(0f, selector.Power);
            Assert.AreEqual(0, selector.Notch);
            Assert.AreEqual(1f, selector.Cap);
            Assert.AreEqual(20, selector.NotchesPerUnit);
        }

        [Test]
        public void OneNotchUpIsOneStep()
        {
            var selector = MakeSelector();
            Assert.AreEqual(1, selector.AddScroll(1f));
            Assert.AreEqual(0.05f, selector.Power);
        }

        // Tier boundaries must be hit exactly, or 0.25 could land in tier 1 by rounding error.
        [TestCase(5, 0.25f)]
        [TestCase(10, 0.5f)]
        [TestCase(15, 0.75f)]
        [TestCase(20, 1f)]
        public void NotchesLandExactlyOnTierBoundaries(int notches, float expectedPower)
        {
            var selector = MakeSelector();
            for (int i = 0; i < notches; i++) selector.AddScroll(1f);
            Assert.AreEqual(expectedPower, selector.Power, 0f, "Must be exact, not just close");
        }

        [Test]
        public void EveryNotchGetsTheRightTierFromTheRealTable()
        {
            var tiers = AssetDatabase.LoadAssetAtPath<PowerTierTable>(TiersPath);
            Assert.IsNotNull(tiers);
            var selector = MakeSelector();
            for (int n = 0; n <= 20; n++)
            {
                // Notches 0-4 tier 1, 5-9 tier 2, 10-14 tier 3, 15-20 tier 4 (boundary goes to the higher tier).
                int expected = n < 5 ? 1 : n < 10 ? 2 : n < 15 ? 3 : 4;
                Assert.AreEqual(expected, tiers.TierForPower(selector.Power), $"Notch {n}, power {selector.Power}");
                selector.AddScroll(1f);
            }
        }

        [Test]
        public void StopsAtTheStartingCapOfOne()
        {
            var selector = MakeSelector();
            for (int i = 0; i < 25; i++) selector.AddScroll(1f);
            Assert.AreEqual(1f, selector.Power);
            Assert.AreEqual(0, selector.AddScroll(1f), "Scrolling past the cap moves nothing");
        }

        // Owner decision 2026-12-21: power can go above 1, limited only by the cap.
        [Test]
        public void CapAboveOneLetsPowerGoPastOneAndStopsAtTheCap()
        {
            var selector = MakeSelector();
            selector.SetCap(2f);
            Assert.AreEqual(2f, selector.Cap);
            Assert.AreEqual(40, selector.AddScroll(45f), "Only 40 notches fit under a cap of 2");
            Assert.AreEqual(2f, selector.Power, 0f, "Must be exact, not just close");
            Assert.AreEqual(0, selector.AddScroll(1f), "Scrolling past the cap moves nothing");
        }

        [Test]
        public void PowerAboveOneIsStillTierFour()
        {
            var tiers = AssetDatabase.LoadAssetAtPath<PowerTierTable>(TiersPath);
            Assert.IsNotNull(tiers);
            var selector = MakeSelector();
            selector.SetCap(3f);
            selector.AddScroll(51f); // power 2.55
            Assert.AreEqual(2.55f, selector.Power, 1e-6f);
            Assert.AreEqual(4, tiers.TierForPower(selector.Power));
        }

        [Test]
        public void HugeOrInfiniteCapDoesNotOverflow()
        {
            var selector = MakeSelector();
            selector.SetCap(float.PositiveInfinity);
            Assert.AreEqual((float)PowerSelector.MaxNotches / 20, selector.Cap);
            selector.SetCap(float.MaxValue);
            Assert.AreEqual((float)PowerSelector.MaxNotches / 20, selector.Cap);
            Assert.AreEqual(PowerSelector.MaxNotches, selector.StepNotches(int.MaxValue), "Huge step stops at the cap");
        }

        [Test]
        public void NegativeCapCountsAsZero()
        {
            var selector = MakeSelector();
            selector.AddScroll(3f);
            selector.SetCap(-1f);
            Assert.AreEqual(0f, selector.Cap);
            Assert.AreEqual(0f, selector.Power);
        }

        [Test]
        public void StopsAtZero()
        {
            var selector = MakeSelector();
            selector.AddScroll(1f);
            Assert.AreEqual(-1, selector.AddScroll(-3f), "Only one notch was available to go down");
            Assert.AreEqual(0f, selector.Power);
        }

        [Test]
        public void ScrollingDownLowersPower()
        {
            var selector = MakeSelector();
            selector.AddScroll(4f);
            selector.AddScroll(-1f);
            Assert.AreEqual(0.15f, selector.Power, 1e-6f);
        }

        [Test]
        public void SeveralNotchesInOneFrameAllCount()
        {
            var selector = MakeSelector();
            Assert.AreEqual(3, selector.AddScroll(3f));
            Assert.AreEqual(3, selector.Notch);
        }

        [Test]
        public void PartialScrollAddsUpToANotch()
        {
            var selector = MakeSelector();
            Assert.AreEqual(0, selector.AddScroll(0.4f));
            Assert.AreEqual(0, selector.AddScroll(0.4f));
            Assert.AreEqual(1, selector.AddScroll(0.4f));
            Assert.AreEqual(1, selector.Notch);
        }

        [Test]
        public void ScrollJustUnderOneNotchStillCounts()
        {
            var selector = MakeSelector();
            Assert.AreEqual(1, selector.AddScroll(0.995f));
        }

        [Test]
        public void ScrollUnitsPerNotchScalesInput()
        {
            // As if the platform reported 120 per wheel click (Windows raw range).
            var selector = new PowerSelector(0.05f, 120f);
            Assert.AreEqual(0, selector.AddScroll(60f));
            Assert.AreEqual(1, selector.AddScroll(60f));
            Assert.AreEqual(2, selector.AddScroll(240f));
        }

        [Test]
        public void CapLimitsPowerAndPullsItDown()
        {
            var selector = MakeSelector();
            selector.AddScroll(20f);
            selector.SetCap(0.5f);
            Assert.AreEqual(0.5f, selector.Power, "Power above the new cap drops to it");
            selector.AddScroll(5f);
            Assert.AreEqual(0.5f, selector.Power, "Cannot scroll past the cap");
            selector.SetCap(1f);
            selector.AddScroll(1f);
            Assert.AreEqual(0.55f, selector.Power, 1e-6f, "Raising the cap lets power go higher again");
        }

        [Test]
        public void CapBetweenNotchesRoundsDown()
        {
            var selector = MakeSelector();
            selector.SetCap(0.33f);
            Assert.AreEqual(0.3f, selector.Cap, 1e-6f);
        }

        [Test]
        public void BadScrollInputThrows()
        {
            var selector = MakeSelector();
            Assert.Throws<ArgumentException>(() => selector.AddScroll(float.NaN));
            Assert.Throws<ArgumentException>(() => selector.AddScroll(float.PositiveInfinity));
            Assert.Throws<ArgumentException>(() => selector.SetCap(float.NaN));
        }

        [TestCase(0.3f)]
        [TestCase(0f)]
        [TestCase(-0.05f)]
        [TestCase(1.5f)]
        [TestCase(float.NaN)]
        public void StepThatDoesNotDivideOneIsRejected(float step)
        {
            Assert.IsFalse(PowerSelector.TryGetNotchesPerUnit(step, out _));
            Assert.Throws<ArgumentException>(() => new PowerSelector(step, 1f));
        }

        [TestCase(0.05f, 20)]
        [TestCase(0.1f, 10)]
        [TestCase(0.25f, 4)]
        [TestCase(1f, 1)]
        public void StepThatDividesOneIsAccepted(float step, int expectedNotches)
        {
            Assert.IsTrue(PowerSelector.TryGetNotchesPerUnit(step, out int notches));
            Assert.AreEqual(expectedNotches, notches);
        }

        [Test]
        public void RealCasterDataHasTheAgreedValues()
        {
            var caster = AssetDatabase.LoadAssetAtPath<BaselineCasterData>(CasterPath);
            Assert.IsNotNull(caster, "Could not load " + CasterPath);
            Assert.AreEqual(0.05f, caster.PowerStepPerNotch, "Owner decision: 0.05 per notch");
            Assert.AreEqual(1f, caster.ScrollUnitsPerNotch);
            // Slice 2 placeholders approved by the owner (2026-12-21).
            Assert.AreEqual(100f, caster.FluxCapacity);
            Assert.AreEqual(10f, caster.FluxRefillPerSecond);
            Assert.AreEqual(1f, caster.StartingMastery);
            Assert.AreEqual(0.25f, caster.MasteryStep);
        }

        [Test]
        public void ReadoutTextUsesAPointAndShowsTheTier()
        {
            Assert.AreEqual("Power 0.25  (tier 2 of 4)", BaselineCaster.Describe(0.25f, 2, 4));
        }
    }
}
