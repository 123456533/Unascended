using System;

namespace Unascended.Magic
{
    /// <summary>
    /// The baseline caster's rules for one scene run (docs/design/baseline-test.md, Step 2 slice 2b),
    /// as plain C# so they can be tested without Play mode. Holds the power selector, the flux bar
    /// and the debug mastery value, and keeps the selector's cap equal to the lower of the mastery
    /// limit and the flux limit (PowerLimit.Combined).
    /// - A cast spends the Icicle's flux cost at the current power. If there is not enough flux,
    ///   nothing happens and no flux is spent (owner decision 2026-12-21). No projectile yet.
    /// - Flux refills by time (Tick); RefillToFull is the debug R key.
    /// - StepMastery is the debug [ and ] keys.
    /// Test-only placeholder: not the final spellbook or flux system.
    /// </summary>
    public sealed class BaselineCasterState
    {
        private readonly IcicleSpellData spell;
        private readonly float masteryStep;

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

        /// <summary>Current power (0 to the cap).</summary>
        public float Power => Selector.Power;

        /// <summary>Highest power the wheel can reach now: the lower of mastery and the flux limit.</summary>
        public float Cap => Selector.Cap;

        /// <summary>Flux one cast at the current power would cost.</summary>
        public float CurrentCost => spell.FluxCostForPower(Selector.Power);

        /// <summary>Refills flux for one frame. Call once per frame with the frame time in seconds.</summary>
        public void Tick(float deltaSeconds) => Flux.Refill(deltaSeconds);

        /// <summary>
        /// One left click: spends the cost at the current power and returns true, or, if there is
        /// not enough flux, spends nothing and returns false.
        /// </summary>
        public bool TryCast() => Flux.TrySpend(CurrentCost);

        /// <summary>
        /// Raises (steps above 0) or lowers (below 0) mastery by whole steps, then updates the cap.
        /// Power above the new cap drops to it. Returns true if mastery changed.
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
    }
}
