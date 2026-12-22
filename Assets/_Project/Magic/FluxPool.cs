using System;

namespace Unascended.Magic
{
    /// <summary>
    /// The baseline test's placeholder flux bar as plain logic (docs/design/baseline-test.md,
    /// Step 2 slice 2). Holds up to Capacity flux, starts full, refills at a fixed rate per second,
    /// and refuses a spend it cannot pay in full (a click with too little flux does nothing,
    /// owner decision 2026-12-21). Plain C#, no Unity objects, so it can be tested directly.
    /// Test-only placeholder: not the final flux system (no toggle-spell shading yet).
    /// </summary>
    public sealed class FluxPool
    {
        private float current;

        /// <param name="capacity">Most flux the bar can hold. Must be above 0.</param>
        /// <param name="refillPerSecond">Flux added per second of game time. Must not be negative.</param>
        public FluxPool(float capacity, float refillPerSecond)
        {
            if (!(capacity > 0f) || float.IsInfinity(capacity))
                throw new ArgumentException($"Flux capacity {capacity} must be above 0 and finite.", nameof(capacity));
            if (!(refillPerSecond >= 0f) || float.IsInfinity(refillPerSecond))
                throw new ArgumentException($"Flux refill {refillPerSecond} per second must be 0 or more and finite.",
                    nameof(refillPerSecond));

            Capacity = capacity;
            RefillPerSecond = refillPerSecond;
            current = capacity;
        }

        /// <summary>Most flux the bar can hold.</summary>
        public float Capacity { get; }

        /// <summary>Flux added per second by Refill.</summary>
        public float RefillPerSecond { get; }

        /// <summary>Flux available now, from 0 to Capacity.</summary>
        public float Current => current;

        /// <summary>How full the bar is, from 0 (empty) to 1 (full). For drawing the bar.</summary>
        public float Fraction => current / Capacity;

        /// <summary>True if Current is at least the cost.</summary>
        public bool CanAfford(float cost)
        {
            CheckCost(cost);
            return cost <= current;
        }

        /// <summary>
        /// Spends the cost if there is enough flux and returns true. If there is not enough,
        /// spends nothing and returns false. A negative, NaN or infinite cost is a bug and throws.
        /// </summary>
        public bool TrySpend(float cost)
        {
            if (!CanAfford(cost))
                return false;
            current -= cost;
            // Guard against a tiny negative left over from rounding.
            if (current < 0f) current = 0f;
            return true;
        }

        /// <summary>
        /// Adds RefillPerSecond x seconds, up to Capacity. Call once per frame with the frame time.
        /// Negative, NaN or infinite time is a bug and throws.
        /// </summary>
        public void Refill(float seconds)
        {
            if (!(seconds >= 0f) || float.IsInfinity(seconds))
                throw new ArgumentException($"Refill time {seconds} must be 0 or more and finite.", nameof(seconds));
            current = Math.Min(Capacity, current + RefillPerSecond * seconds);
        }

        /// <summary>Fills the bar at once (for the debug refill key in slice 2b).</summary>
        public void RefillToFull() => current = Capacity;

        private static void CheckCost(float cost)
        {
            if (!(cost >= 0f) || float.IsInfinity(cost))
                throw new ArgumentException($"Flux cost {cost} must be 0 or more and finite.", nameof(cost));
        }
    }
}
