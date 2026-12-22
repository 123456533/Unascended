using System;

namespace Unascended.Magic
{
    /// <summary>
    /// The baseline caster's rules for one scene run (docs/design/baseline-test.md, Step 2),
    /// as plain C# so they can be tested without Play mode. Holds the power selector, the flux bar
    /// and the debug mastery value, and keeps the selector's cap equal to the lower of the mastery
    /// limit and the flux limit (PowerLimit.Combined).
    /// Casting takes time (slice 3a, owner decisions 2026-12-21):
    /// - A click starts a cast only if no cast is growing and the bar holds the whole cost at the
    ///   current power. Otherwise nothing happens and no flux is spent.
    /// - Power, cost and cast time are fixed at the click. Scrolling during a cast changes power
    ///   for the next cast only.
    /// - While a cast grows, flux drains in a straight line over the cast time, and the bar does
    ///   not refill. Refill resumes on the frames after the cast finishes.
    /// - Tick returns true on the frame the cast finishes (slice 3b fires the icicle then).
    /// - RefillToFull is the debug R key (it also works during a cast); StepMastery is [ and ].
    /// Test-only placeholder: not the final spellbook or flux system.
    /// </summary>
    public sealed class BaselineCasterState
    {
        private readonly IcicleSpellData spell;
        private readonly float masteryStep;

        private float castCost;
        private float castTime;
        private float castElapsed;
        private float castSpent;

        public BaselineCasterState(BaselineCasterData caster, IcicleSpellData spell)
        {
            if (caster == null) throw new ArgumentNullException(nameof(caster));
            this.spell = spell != null ? spell : throw new ArgumentNullException(nameof(spell));

            Selector = new PowerSelector(caster.PowerStepPerNotch, caster.ScrollUnitsPerNotch);
            Flux = new FluxPool(caster.FluxCapacity, caster.FluxRefillPerSecond);
            FluxLimit = PowerLimit.FromFlux(spell, caster.FluxCapacity, Selector.NotchesPerUnit);
            masteryStep = caster.MasteryStep;
            Mastery = PowerLimit.FromMastery(caster.StartingMastery);
            UpdateCap();
        }

        public PowerSelector Selector { get; }
        public FluxPool Flux { get; }

        /// <summary>Debug mastery. No upper limit, never below 0.</summary>
        public float Mastery { get; private set; }

        /// <summary>Highest power whose cast fits in a full flux bar. Fixed, because capacity is fixed.</summary>
        public float FluxLimit { get; }

        /// <summary>Current power on the wheel (0 to the cap). The next cast uses this.</summary>
        public float Power => Selector.Power;

        /// <summary>Highest power the wheel can reach now: the lower of mastery and the flux limit.</summary>
        public float Cap => Selector.Cap;

        /// <summary>Flux a cast at the current wheel power would cost.</summary>
        public float CurrentCost => spell.FluxCostForPower(Selector.Power);

        /// <summary>True while a cast is growing.</summary>
        public bool IsCasting { get; private set; }

        /// <summary>Power fixed at the click of the cast that is growing (or that last finished).</summary>
        public float CastPower { get; private set; }

        /// <summary>How far the growing cast is, from 0 (just clicked) to 1 (done). 0 when not casting.</summary>
        public float CastProgress => IsCasting ? Fraction(castElapsed, castTime) : 0f;

        /// <summary>
        /// Advances one frame by deltaSeconds. While casting: drains flux toward the cast's cost
        /// and does not refill. When not casting: refills. Returns true on the frame the cast
        /// finishes (by then the whole cost has been drained).
        /// </summary>
        public bool Tick(float deltaSeconds)
        {
            if (!(deltaSeconds >= 0f) || float.IsInfinity(deltaSeconds))
                throw new ArgumentException($"Frame time {deltaSeconds} must be 0 or more and finite.",
                    nameof(deltaSeconds));

            if (!IsCasting)
            {
                Flux.Refill(deltaSeconds);
                return false;
            }

            castElapsed += deltaSeconds;
            float progress = Fraction(castElapsed, castTime);
            // Exactly the cost at the end, so the sum of the frames' drains cannot drift.
            float target = progress >= 1f ? castCost : castCost * progress;
            Drain(target - castSpent);
            castSpent = target;

            if (progress < 1f) return false;
            IsCasting = false;
            return true;
        }

        /// <summary>
        /// One left click. Starts a cast at the current power and returns true, or returns false and
        /// changes nothing if a cast is already growing or the bar does not hold the whole cost.
        /// No flux is spent at the click; Tick drains it over the cast time.
        /// </summary>
        public bool TryStartCast()
        {
            if (IsCasting) return false;
            float cost = CurrentCost;
            if (!Flux.CanAfford(cost)) return false;

            IsCasting = true;
            CastPower = Selector.Power;
            castCost = cost;
            castTime = spell.CastTimeForPower(CastPower);
            castElapsed = 0f;
            castSpent = 0f;
            return true;
        }

        /// <summary>
        /// Raises (steps above 0) or lowers (below 0) mastery by whole steps, then updates the cap.
        /// Power above the new cap drops to it. A cast already growing keeps its power.
        /// Returns true if mastery changed.
        /// </summary>
        public bool StepMastery(int steps)
        {
            float before = Mastery;
            Mastery = PowerLimit.StepMastery(Mastery, steps, masteryStep);
            UpdateCap();
            return Mastery != before;
        }

        /// <summary>Debug R key: fills the flux bar at once.</summary>
        public void RefillToFull() => Flux.RefillToFull();

        private void UpdateCap() => Selector.SetCap(PowerLimit.Combined(PowerLimit.FromMastery(Mastery), FluxLimit));

        /// <summary>
        /// Takes up to the amount from the bar. The start check makes sure the whole cost is there;
        /// the Min only guards against the last few frames asking for a hair more than is left
        /// because of float rounding.
        /// </summary>
        private void Drain(float amount)
        {
            if (amount <= 0f) return;
            Flux.TrySpend(Math.Min(amount, Flux.Current));
        }

        /// <summary>elapsed / total, limited to 0-1. A cast time of 0 counts as already done.</summary>
        private static float Fraction(float elapsed, float total)
        {
            if (!(total > 0f)) return 1f;
            float f = elapsed / total;
            return f >= 1f ? 1f : f;
        }
    }
}
