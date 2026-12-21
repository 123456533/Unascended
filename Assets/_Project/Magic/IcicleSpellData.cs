using System;
using UnityEngine;

namespace Unascended.Magic
{
    /// <summary>
    /// Data for the baseline test's placeholder Icicle spell (docs/design/baseline-test.md).
    /// Each value is given at power 0 and at power 1, and is blended in a straight line between.
    /// Test-only placeholder: not a general spell system and not final design.
    /// </summary>
    [CreateAssetMenu(fileName = "Icicle", menuName = "Unascended/Icicle Spell (baseline test)")]
    public sealed class IcicleSpellData : ScriptableObject
    {
        [Tooltip("Icicle length in metres at power 0 (hand-sized).")]
        [Min(0.01f)]
        [SerializeField] private float lengthAtMinPower = 0.2f;

        [Tooltip("Icicle length in metres at power 1 (house-sized).")]
        [Min(0.01f)]
        [SerializeField] private float lengthAtMaxPower = 10f;

        [Tooltip("Flux used by one cast at power 0. Placeholder bar holds 100.")]
        [Min(0f)]
        [SerializeField] private float fluxCostAtMinPower = 2f;

        [Tooltip("Flux used by one cast at power 1. Placeholder bar holds 100.")]
        [Min(0f)]
        [SerializeField] private float fluxCostAtMaxPower = 40f;

        [Tooltip("Seconds from pressing cast to the icicle firing, at power 0.")]
        [Min(0f)]
        [SerializeField] private float castTimeAtMinPower = 0.25f;

        [Tooltip("Seconds from pressing cast to the icicle firing, at power 1.")]
        [Min(0f)]
        [SerializeField] private float castTimeAtMaxPower = 0.5f;

        public float LengthForPower(float power) => Blend(lengthAtMinPower, lengthAtMaxPower, power);
        public float FluxCostForPower(float power) => Blend(fluxCostAtMinPower, fluxCostAtMaxPower, power);
        public float CastTimeForPower(float power) => Blend(castTimeAtMinPower, castTimeAtMaxPower, power);

        /// <summary>
        /// Straight-line blend from the power-0 value to the power-1 value.
        /// Power outside 0-1 is clamped. NaN is a bug in the caller and throws
        /// (same rule as the power tier table, see docs/decisions.md).
        /// </summary>
        public static float Blend(float atMinPower, float atMaxPower, float power)
        {
            if (float.IsNaN(power))
                throw new ArgumentException("Power is NaN.", nameof(power));
            return Mathf.Lerp(atMinPower, atMaxPower, Mathf.Clamp01(power));
        }
    }
}
