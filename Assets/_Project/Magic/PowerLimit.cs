using System;

namespace Unascended.Magic
{
    /// <summary>
    /// How high the scroll wheel may set power (docs/design/baseline-test.md, Step 2 slice 2).
    /// Two limits, and the lower one wins (owner decisions 2026-12-21):
    /// - the mastery limit: power cannot go above mastery (placeholder: mastery 1 allows power 1,
    ///   mastery 2 allows power 2). Mastery has no upper limit and cannot go below 0.
    /// - the flux limit: power cannot go above the highest power whose cast would cost no more
    ///   than the flux bar's capacity (its maximum, not the flux currently left).
    /// With the placeholder numbers (cost 2 at power 0, 40 at power 1, capacity 100) the flux
    /// limit is power 2.55 (cost 98.9); 2.60 would cost 100.8.
    /// Plain C#, no Unity objects, so it can be tested directly. Test-only placeholder.
    /// </summary>
    public static class PowerLimit
    {
        /// <summary>The power limit from mastery: equal to mastery, never below 0. NaN throws.</summary>
        public static float FromMastery(float mastery)
        {
            if (float.IsNaN(mastery))
                throw new ArgumentException("Mastery is NaN.", nameof(mastery));
            return Math.Max(0f, mastery);
        }

        /// <summary>
        /// Raises (steps above 0) or lowers (steps below 0) mastery by whole steps, never below 0
        /// and with no upper limit. For the debug keys in slice 2b. NaN, infinite or non-positive
        /// step size throws.
        /// </summary>
        public static float StepMastery(float mastery, int steps, float stepSize)
        {
            if (float.IsNaN(mastery) || float.IsInfinity(mastery))
                throw new ArgumentException($"Mastery {mastery} is not a finite number.", nameof(mastery));
            if (!(stepSize > 0f) || float.IsInfinity(stepSize))
                throw new ArgumentException($"Mastery step {stepSize} must be above 0 and finite.", nameof(stepSize));
            return Math.Max(0f, mastery + steps * stepSize);
        }

        /// <summary>The flux limit for the Icicle, using its cost at power 0 and power 1.</summary>
        public static float FromFlux(IcicleSpellData spell, float capacity, int notchesPerUnit)
        {
            if (spell == null)
                throw new ArgumentNullException(nameof(spell));
            return FromFlux(spell.FluxCostForPower(0f), spell.FluxCostForPower(1f), capacity, notchesPerUnit);
        }

        /// <summary>
        /// The highest power on the scroll wheel's notch grid (notch / notchesPerUnit) whose flux
        /// cost is no more than the capacity. Cost follows the straight line through the power-0
        /// and power-1 costs (IcicleSpellData.Blend).
        /// - If cost does not rise with power, flux never limits power: returns infinity.
        /// - If even power 0 costs more than the capacity, returns 0 (every cast will be refused).
        /// </summary>
        public static float FromFlux(float costAtPower0, float costAtPower1, float capacity, int notchesPerUnit)
        {
            if (float.IsNaN(costAtPower0) || float.IsNaN(costAtPower1) || float.IsNaN(capacity))
                throw new ArgumentException("A flux cost or the capacity is NaN.");
            if (notchesPerUnit < 1)
                throw new ArgumentException($"Notches per unit {notchesPerUnit} must be at least 1.", nameof(notchesPerUnit));

            double slope = (double)costAtPower1 - costAtPower0;
            if (!(slope > 0.0))
                return float.PositiveInfinity;

            // First guess from the straight line, rounded down to a whole notch (in double, so a
            // huge capacity cannot overflow), then the real cost is checked so the result can
            // never cost more than the capacity, even by a rounding error.
            double exactPower = (capacity - (double)costAtPower0) / slope;
            double guess = Math.Floor(exactPower * notchesPerUnit + PowerSelector.WholeNumberTolerance);
            int notch = (int)Math.Max(0.0, Math.Min(PowerSelector.MaxNotches, guess));
            while (notch > 0 && IcicleSpellData.Blend(costAtPower0, costAtPower1, (float)notch / notchesPerUnit) > capacity)
                notch--;
            return (float)notch / notchesPerUnit;
        }

        /// <summary>The power cap to give the PowerSelector: the lower of the two limits. NaN throws.</summary>
        public static float Combined(float masteryLimit, float fluxLimit)
        {
            if (float.IsNaN(masteryLimit) || float.IsNaN(fluxLimit))
                throw new ArgumentException("A power limit is NaN.");
            return Math.Min(masteryLimit, fluxLimit);
        }
    }
}
