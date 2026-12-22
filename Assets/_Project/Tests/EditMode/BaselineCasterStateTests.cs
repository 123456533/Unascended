using System;
using NUnit.Framework;
using Unascended.Magic;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks BaselineCasterState (Step 2 slices 2b and 3a): the rules the scene's caster runs each
    /// frame, built from the real data files (capacity 100, refill 10/s, mastery 1 stepping by 0.25,
    /// Icicle cost 2 / cast 0.25 s at power 0 and cost 40 / cast 0.5 s at power 1).
    /// Slice 3a: a click starts a cast only if the whole cost fits and no cast is growing; flux
    /// drains in a straight line over the cast time; no refill while casting; power is fixed at the
    /// click; the readout shows "Casting N%".
    /// Frame times 0.125 / 0.25 / 0.5 are used where exact sums matter, because floats store them exactly.
    /// </summary>
    public class BaselineCasterStateTests
    {
        private const string CasterPath = "Assets/_Project/Data/Caster/BaselineCaster.asset";
        private const string IciclePath = "Assets/_Project/Data/Spells/Icicle.asset";
        private const float Tolerance = 0.0001f;
        private const float Frame = 1f / 60f;

        private static BaselineCasterState Make()
        {
            var caster = AssetDatabase.LoadAssetAtPath<BaselineCasterData>(CasterPath);
            var icicle = AssetDatabase.LoadAssetAtPath<IcicleSpellData>(IciclePath);
            Assert.IsNotNull(caster, "Could not load " + CasterPath);
            Assert.IsNotNull(icicle, "Could not load " + IciclePath);
            return new BaselineCasterState(caster, icicle);
        }

        /// <summary>Ticks 60 fps frames until the cast finishes. Returns the number of frames.</summary>
        private static int FinishCast(BaselineCasterState s)
        {
            for (int frames = 1; frames <= 100000; frames++)
            {
                if (s.Tick(Frame)) return frames;
            }
            Assert.Fail("Cast never finished");
            return -1;
        }

        /// <summary>One click and a whole cast at 60 fps.</summary>
        private static void CastFully(BaselineCasterState s)
        {
            Assert.IsTrue(s.TryStartCast(), "Cast should start");
            FinishCast(s);
        }

        private static BaselineCasterState MakeAtPower2Point55()
        {
            var s = Make();
            for (int i = 0; i < 12; i++) s.StepMastery(+1);   // mastery 4, cap is the flux limit 2.55
            s.Selector.StepNotches(1000);
            Assert.AreEqual(2.55f, s.Power, Tolerance);
            return s;
        }

        // ---- Starting state, refill and mastery (slice 2b rules, still true) ----

        [Test]
        public void StartsFullAtPowerZeroWithMasteryOneAndCapOne()
        {
            var s = Make();
            Assert.AreEqual(100f, s.Flux.Current, Tolerance);
            Assert.AreEqual(0f, s.Power, Tolerance);
            Assert.AreEqual(1f, s.Mastery, Tolerance);
            Assert.AreEqual(1f, s.Cap, Tolerance);
            Assert.AreEqual(2.55f, s.FluxLimit, Tolerance);
            Assert.IsFalse(s.IsCasting);
            Assert.AreEqual(0f, s.CastProgress, Tolerance);
        }

        [Test]
        public void RefillsTenPerSecondUpToCapacityWhenNotCasting()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            CastFully(s);                            // 60 left
            for (int i = 0; i < 60; i++) s.Tick(Frame);
            Assert.AreEqual(70f, s.Flux.Current, 0.001f, "One second of frames adds 10");
            s.Tick(10f);
            Assert.AreEqual(100f, s.Flux.Current, Tolerance, "Stops at capacity");
        }

        [Test]
        public void RefillToFullFillsAtOnce()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            CastFully(s);
            CastFully(s);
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
            var s = MakeAtPower2Point55();
            Assert.AreEqual(4f, s.Mastery, Tolerance);
            Assert.AreEqual(2.55f, s.Cap, Tolerance, "Flux limit wins over mastery 4");
            Assert.AreEqual(98.9f, s.CurrentCost, 0.001f);
            CastFully(s);
            Assert.AreEqual(1.1f, s.Flux.Current, 0.001f, "A full bar pays for power 2.55 once");
            Assert.IsFalse(s.TryStartCast(), "but not twice in a row");
        }

        // ---- Slice 3a: starting a cast ----

        [Test]
        public void ClickStartsACastAndSpendsNothingAtTheClick()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            Assert.IsTrue(s.TryStartCast());
            Assert.IsTrue(s.IsCasting);
            Assert.AreEqual(1f, s.CastPower, Tolerance);
            Assert.AreEqual(100f, s.Flux.Current, Tolerance, "Flux is drained over the cast time, not at the click");
            Assert.AreEqual(0f, s.CastProgress, Tolerance);
        }

        [Test]
        public void ClickWithLessThanTheWholeCostDoesNothing()
        {
            var s = Make();
            s.Selector.StepNotches(20);              // cost 40
            CastFully(s);                            // 60 left
            CastFully(s);                            // 20 left
            Assert.IsFalse(s.TryStartCast(), "Third click at power 1 should be refused with 20 left");
            Assert.IsFalse(s.IsCasting);
            Assert.AreEqual(20f, s.Flux.Current, Tolerance, "A refused click spends nothing");
        }

        [Test]
        public void ClickWithExactlyTheWholeCostStartsAndEmptiesTheBar()
        {
            var s = Make();
            s.Selector.StepNotches(20);              // cost 40, cast 0.5 s
            // Whole-cast frames so the bar holds exactly 40 (60 fps frames leave float dust, ~0.00001).
            Assert.IsTrue(s.TryStartCast());
            Assert.IsTrue(s.Tick(0.5f));             // 60 left
            Assert.IsTrue(s.TryStartCast());
            Assert.IsTrue(s.Tick(0.5f));             // 20 left
            s.Tick(2f);                              // +20 = 40 left
            Assert.AreEqual(40f, s.Flux.Current, Tolerance);
            Assert.IsTrue(s.TryStartCast(), "40 left pays for a cost of exactly 40");
            Assert.IsTrue(s.Tick(0.5f));
            Assert.AreEqual(0f, s.Flux.Current, Tolerance);
        }

        [Test]
        public void ClickDuringACastIsIgnored()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            Assert.IsTrue(s.TryStartCast());
            s.Tick(0.125f);                          // a quarter of 0.5 s: 10 drained
            Assert.AreEqual(90f, s.Flux.Current, Tolerance);

            Assert.IsFalse(s.TryStartCast(), "No new cast while one is growing");
            Assert.AreEqual(90f, s.Flux.Current, Tolerance, "The ignored click spends nothing");
            Assert.AreEqual(0.25f, s.CastProgress, Tolerance, "The ignored click does not restart the cast");

            Assert.IsTrue(s.Tick(0.375f));
            Assert.AreEqual(60f, s.Flux.Current, Tolerance, "Only one cast's cost was drained");
        }

        // ---- Slice 3a: draining over the cast time ----

        [Test]
        public void CastAtPowerOneDrainsFortyEvenlyOverHalfASecond()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            Assert.IsTrue(s.TryStartCast());

            Assert.IsFalse(s.Tick(0.125f));
            Assert.AreEqual(90f, s.Flux.Current, Tolerance, "A quarter of the time, a quarter of the cost");
            Assert.IsFalse(s.Tick(0.125f));
            Assert.AreEqual(80f, s.Flux.Current, Tolerance, "Half the time, half the cost");
            Assert.AreEqual(0.5f, s.CastProgress, Tolerance);
            Assert.IsFalse(s.Tick(0.125f));
            Assert.AreEqual(70f, s.Flux.Current, Tolerance);
            Assert.IsTrue(s.Tick(0.125f), "Finishes at 0.5 s");
            Assert.AreEqual(60f, s.Flux.Current, Tolerance);
            Assert.IsFalse(s.IsCasting);
        }

        [Test]
        public void CastAtPowerZeroTakesAQuarterSecondAndCostsTwo()
        {
            var s = Make();
            Assert.IsTrue(s.TryStartCast());
            Assert.IsFalse(s.Tick(0.125f));
            Assert.AreEqual(99f, s.Flux.Current, Tolerance);
            Assert.IsTrue(s.Tick(0.125f), "Finishes at 0.25 s");
            Assert.AreEqual(98f, s.Flux.Current, Tolerance);
        }

        [Test]
        public void DrainFollowsAStraightLineEveryFrameAtPower2Point55()
        {
            var s = MakeAtPower2Point55();           // cost 98.9, cast 0.8875 s
            Assert.IsTrue(s.TryStartCast());
            float elapsed = 0f, previous = s.Flux.Current;
            int frames = 0;
            bool finished = false;
            while (!finished)
            {
                finished = s.Tick(Frame);
                elapsed += Frame;
                frames++;
                float expected = 100f - 98.9f * Math.Min(1f, elapsed / 0.8875f);
                if (finished) expected = 100f - 98.9f;
                Assert.AreEqual(expected, s.Flux.Current, 0.002f, $"Frame {frames}");
                Assert.LessOrEqual(s.Flux.Current, previous, $"Flux must never rise during a cast (frame {frames})");
                previous = s.Flux.Current;
                Assert.Less(frames, 1000, "Cast never finished");
            }
            Assert.That(frames, Is.InRange(53, 54), "0.8875 s at 60 fps is about 53 frames");
        }

        [Test]
        public void BarDoesNotRefillDuringACast()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            Assert.IsTrue(s.TryStartCast());
            FinishCast(s);
            // With refill running, half a second would have added 5 (ending at 65).
            Assert.AreEqual(60f, s.Flux.Current, 0.001f, "A cast drains exactly its cost");
        }

        [Test]
        public void RefillResumesAfterTheCastFinishes()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            Assert.IsTrue(s.TryStartCast());
            Assert.IsTrue(s.Tick(0.5f));
            Assert.AreEqual(60f, s.Flux.Current, Tolerance);
            Assert.IsFalse(s.Tick(1f), "Tick returns true only on the frame the cast finishes");
            Assert.AreEqual(70f, s.Flux.Current, Tolerance);
        }

        [Test]
        public void OneLongFrameFinishesTheCastWithExactlyItsCost()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            Assert.IsTrue(s.TryStartCast());
            Assert.IsTrue(s.Tick(2f), "A 2 s frame is longer than the 0.5 s cast");
            Assert.AreEqual(60f, s.Flux.Current, Tolerance, "No extra drain and no refill in that frame");
        }

        [Test]
        public void ZeroLengthFrameChangesNothing()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            Assert.IsTrue(s.TryStartCast());
            Assert.IsFalse(s.Tick(0f));
            Assert.AreEqual(100f, s.Flux.Current, Tolerance);
            Assert.IsTrue(s.IsCasting);
        }

        [Test]
        public void RefillKeyDuringACastFillsTheBarAndTheCastDrainsTheRest()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            Assert.IsTrue(s.TryStartCast());
            s.Tick(0.25f);                           // 80 left
            s.RefillToFull();                        // debug R: 100
            Assert.IsTrue(s.Tick(0.25f));
            Assert.AreEqual(80f, s.Flux.Current, Tolerance, "The second half of the cost (20) is still drained");
        }

        [Test]
        public void BadFrameTimeThrows()
        {
            var s = Make();
            Assert.Throws<ArgumentException>(() => s.Tick(-0.1f));
            Assert.Throws<ArgumentException>(() => s.Tick(float.NaN));
            Assert.Throws<ArgumentException>(() => s.Tick(float.PositiveInfinity));
        }

        // ---- Slice 3a: power fixed at the click ----

        [Test]
        public void ScrollingDuringACastChangesTheNextCastOnly()
        {
            var s = Make();
            s.Selector.StepNotches(20);              // power 1
            Assert.IsTrue(s.TryStartCast());
            s.Tick(0.125f);
            s.Selector.StepNotches(-20);             // wheel back to power 0 mid-cast
            Assert.AreEqual(0f, s.Power, Tolerance, "The wheel still moves");
            Assert.AreEqual(1f, s.CastPower, Tolerance, "The growing cast keeps power 1");
            Assert.AreEqual(0.25f, s.CastProgress, Tolerance, "Cast time is still 0.5 s");
            Assert.IsTrue(s.Tick(0.375f));
            Assert.AreEqual(60f, s.Flux.Current, Tolerance, "Cost is still 40");

            Assert.IsTrue(s.TryStartCast(), "The next cast uses the new power");
            Assert.AreEqual(0f, s.CastPower, Tolerance);
            Assert.IsTrue(s.Tick(0.25f));
            Assert.AreEqual(58f, s.Flux.Current, Tolerance, "Power 0 costs 2");
        }

        [Test]
        public void LoweringMasteryDuringACastKeepsTheCastsPower()
        {
            var s = Make();
            s.Selector.StepNotches(20);
            Assert.IsTrue(s.TryStartCast());
            s.StepMastery(-4);                       // cap 0 pulls the wheel to 0
            Assert.AreEqual(0f, s.Power, Tolerance);
            Assert.AreEqual(1f, s.CastPower, Tolerance);
            Assert.IsFalse(s.Tick(0.25f), "Still 0.5 s long");
            Assert.IsTrue(s.Tick(0.25f));
            Assert.AreEqual(60f, s.Flux.Current, Tolerance);
        }

        // ---- Slice 3a: readout ----

        [Test]
        public void CastReadoutShowsReadyThenWholePercent()
        {
            Assert.AreEqual("Ready", BaselineCaster.DescribeCast(-1));
            Assert.AreEqual("Casting 0%", BaselineCaster.DescribeCast(0));
            Assert.AreEqual("Casting 45%", BaselineCaster.DescribeCast(45));
            Assert.AreEqual("Casting 100%", BaselineCaster.DescribeCast(100));
        }

        [Test]
        public void CastPercentFollowsTheCast()
        {
            var s = Make();
            s.Selector.StepNotches(20);              // 0.5 s cast
            Assert.AreEqual(-1, BaselineCaster.CastPercent(s), "Not casting");
            Assert.IsTrue(s.TryStartCast());
            Assert.AreEqual(0, BaselineCaster.CastPercent(s));
            s.Tick(0.125f);
            Assert.AreEqual(25, BaselineCaster.CastPercent(s));
            s.Tick(0.2475f);                         // 0.3725 s of 0.5 s = 74.5%, shown as 74
            Assert.AreEqual(74, BaselineCaster.CastPercent(s), "Rounds down");
            s.Tick(0.5f);
            Assert.AreEqual(-1, BaselineCaster.CastPercent(s), "Finished: back to Ready");
        }
    }
}
