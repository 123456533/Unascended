using NUnit.Framework;
using Unascended.Magic;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks BaselineCasterState (Step 2 slice 2b): the rules the scene's caster runs each frame,
    /// built from the real data files (capacity 100, refill 10/s, mastery 1 stepping by 0.25,
    /// Icicle cost 2 at power 0 and 40 at power 1). These are the same things the owner's
    /// Play check looks at: higher power drains more, a short click does nothing, the bar refills
    /// at 10 per second, and mastery limits how far power scrolls.
    /// </summary>
    public class BaselineCasterStateTests
    {
        private const string CasterPath = "Assets/_Project/Data/Caster/BaselineCaster.asset";
        private const string IciclePath = "Assets/_Project/Data/Spells/Icicle.asset";
        private const float Tolerance = 0.0001f;

        private static BaselineCasterState Make()
        {
            var caster = AssetDatabase.LoadAssetAtPath<BaselineCasterData>(CasterPath);
            var icicle = AssetDatabase.LoadAssetAtPath<IcicleSpellData>(IciclePath);
            Assert.IsNotNull(caster, "Could not load " + CasterPath);
            Assert.IsNotNull(icicle, "Could not load " + IciclePath);
            return new BaselineCasterState(caster, icicle);
        }

        [Test]
        public void StartsFullAtPowerZeroWithMasteryOneAndCapOne()
        {
            var s = Make();
            Assert.AreEqual(100f, s.Flux.Current, Tolerance);
            Assert.AreEqual(0f, s.Power, Tolerance);
            Assert.AreEqual(1f, s.Mastery, Tolerance);
            Assert.AreEqual(1f, s.Cap, Tolerance);
            Assert.AreEqual(2.55f, s.FluxLimit, Tolerance);
        }

        [Test]
        public void ClickAtPowerZeroSpendsTwo()
        {
            var s = Make();
            Assert.IsTrue(s.TryCast());
            Assert.AreEqual(98f, s.Flux.Current, Tolerance);
        }

        [Test]
        public void ClickAtPowerOneSpendsFortyMoreThanAtZero()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            Assert.AreEqual(1f, s.Power, Tolerance);
            Assert.AreEqual(40f, s.CurrentCost, Tolerance);
            Assert.IsTrue(s.TryCast());
            Assert.AreEqual(60f, s.Flux.Current, Tolerance);
        }

        [Test]
        public void ClickWithTooLittleFluxDoesNothing()
        {
            var s = Make();
            s.Selector.StepNotches(20);              // cost 40
            Assert.IsTrue(s.TryCast());              // 60 left
            Assert.IsTrue(s.TryCast());              // 20 left
            Assert.IsFalse(s.TryCast(), "Third click at power 1 should be refused with 20 left");
            Assert.AreEqual(20f, s.Flux.Current, Tolerance, "A refused click spends nothing");
        }

        [Test]
        public void RefillsTenPerSecondUpToCapacity()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            s.TryCast();                             // 60 left
            for (int i = 0; i < 60; i++) s.Tick(1f / 60f);
            Assert.AreEqual(70f, s.Flux.Current, 0.001f, "One second of frames adds 10");
            s.Tick(10f);
            Assert.AreEqual(100f, s.Flux.Current, Tolerance, "Stops at capacity");
        }

        [Test]
        public void RefillToFullFillsAtOnce()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            s.TryCast();
            s.TryCast();
            s.RefillToFull();
            Assert.AreEqual(100f, s.Flux.Current, Tolerance);
        }

        [Test]
        public void MasteryUpLetsPowerScrollFurther()
        {
            var s = Make();
            s.Selector.StepNotches(1000);
            Assert.AreEqual(1f, s.Power, Tolerance, "Mastery 1 stops power at 1");

            Assert.IsTrue(s.StepMastery(+1));
            Assert.AreEqual(1.25f, s.Mastery, Tolerance);
            Assert.AreEqual(1.25f, s.Cap, Tolerance);
            s.Selector.StepNotches(1000);
            Assert.AreEqual(1.25f, s.Power, Tolerance, "Mastery 1.25 stops power at 1.25");
        }

        [Test]
        public void MasteryDownPullsPowerDown()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            s.StepMastery(-1);
            Assert.AreEqual(0.75f, s.Cap, Tolerance);
            Assert.AreEqual(0.75f, s.Power, Tolerance, "Power above the new cap drops to it");
        }

        [Test]
        public void MasteryStopsAtZeroAndPowerWithIt()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            for (int i = 0; i < 4; i++) Assert.IsTrue(s.StepMastery(-1));
            Assert.AreEqual(0f, s.Mastery, Tolerance);
            Assert.IsFalse(s.StepMastery(-1), "Already at 0");
            Assert.AreEqual(0f, s.Mastery, Tolerance);
            Assert.AreEqual(0f, s.Power, Tolerance);
        }

        [Test]
        public void HighMasteryIsStillLimitedByFluxAt2Point55()
        {
            var s = Make();
            for (int i = 0; i < 12; i++) s.StepMastery(+1);   // mastery 4
            Assert.AreEqual(4f, s.Mastery, Tolerance);
            Assert.AreEqual(2.55f, s.Cap, Tolerance, "Flux limit wins over mastery 4");
            s.Selector.StepNotches(1000);
            Assert.AreEqual(2.55f, s.Power, Tolerance);
            Assert.AreEqual(98.9f, s.CurrentCost, 0.001f);
            Assert.IsTrue(s.TryCast(), "A full bar pays for power 2.55 once");
            Assert.IsFalse(s.TryCast(), "but not twice in a row");
        }
    }
}
