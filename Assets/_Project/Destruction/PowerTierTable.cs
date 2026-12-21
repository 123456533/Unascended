using System;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// The list of spell power tiers. Each entry is the upper boundary of one tier, in order.
    /// Tier numbers start at 1. A power exactly on a boundary belongs to the higher tier
    /// (with 0.25, 0.5, 0.75, 1: power 0.25 is tier 2). Power 1 is the top tier.
    /// </summary>
    [CreateAssetMenu(fileName = "PowerTiers", menuName = "Unascended/Power Tier Table")]
    public sealed class PowerTierTable : ScriptableObject
    {
        [Tooltip("Upper boundary of each tier, rising, last one 1. Tier 1 runs from 0 to the first value.")]
        [SerializeField] private float[] upperBounds = { 0.25f, 0.5f, 0.75f, 1f };

        public int TierCount => upperBounds.Length;

        /// <summary>Upper boundary of one tier. Index 0 is tier 1.</summary>
        public float UpperBound(int index) => upperBounds[index];

        /// <summary>Returns the tier (1 to TierCount) for a power from 0 to 1.</summary>
        public int TierForPower(float power) => TierFor(power, upperBounds);

        /// <summary>
        /// The mapping itself, kept separate so it can be tested without a data file.
        /// Power outside 0-1 is clamped. NaN is a bug in the caller and throws.
        /// </summary>
        public static int TierFor(float power, float[] upperBounds)
        {
            if (upperBounds == null || upperBounds.Length == 0)
                throw new ArgumentException("Power tier table has no tiers.", nameof(upperBounds));
            if (float.IsNaN(power))
                throw new ArgumentException("Power is NaN.", nameof(power));

            power = Mathf.Clamp01(power);
            int last = upperBounds.Length - 1;
            for (int i = 0; i < last; i++)
            {
                if (power < upperBounds[i])
                    return i + 1;
            }
            return last + 1;
        }
    }
}
