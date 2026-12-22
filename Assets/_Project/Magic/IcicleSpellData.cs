using System;
using UnityEngine;

namespace Unascended.Magic
{
    /// <summary>
    /// Data for the baseline test's placeholder Icicle spell (docs/design/baseline-test.md).
    /// Each value is given at power 0 and at power 1 and follows the straight line through them.
    /// Above power 1 the line keeps going at the same rate (owner decision 2026-12-21): power 2
    /// gives a 19.8 m icicle that costs 78 flux and takes 0.75 s to cast.
    /// Test-only placeholder: not a general spell system and not final design.
    /// </summary>
    [CreateAssetMenu(fileName = "Icicle", menuName = "Unascended/Icicle Spell (baseline test)")]
    public sealed class IcicleSpellData : ScriptableObject
    {
        [Tooltip("Icicle length in metres at power 0 (hand-sized).")]
        [Min(0.01f)]
        [SerializeField] private float lengthAtMinPower = 0.2f;

        [Tooltip("Icicle length in metres at power 1 (house-sized). Above power 1 it keeps growing at the same rate.")]
        [Min(0.01f)]
        [SerializeField] private float lengthAtMaxPower = 10f;

        [Tooltip("Flux used by one cast at power 0. Placeholder bar holds 100.")]
        [Min(0f)]
        [SerializeField] private float fluxCostAtMinPower = 2f;

        [Tooltip("Flux used by one cast at power 1. Placeholder bar holds 100. Above power 1 it keeps growing at the same rate.")]
        [Min(0f)]
        [SerializeField] private float fluxCostAtMaxPower = 40f;

        [Tooltip("Seconds from pressing cast to the icicle firing, at power 0.")]
        [Min(0f)]
        [SerializeField] private float castTimeAtMinPower = 0.25f;

        [Tooltip("Seconds from pressing cast to the icicle firing, at power 1. Above power 1 it keeps growing at the same rate.")]
        [Min(0f)]
        [SerializeField] private float castTimeAtMaxPower = 0.5f;

        public float LengthForPower(float power) => Blend(lengthAtMinPower, lengthAtMaxPower, power);
        public float FluxCostForPower(float power) => Blend(fluxCostAtMinPower, fluxCostAtMaxPower, power);
        public float CastTimeForPower(float power) => Blend(castTimeAtMinPower, castTimeAtMaxPower, power);

        /// <summary>
        /// Straight line through the power-0 value and the power-1 value. Above power 1 the line
        /// keeps going at the same rate (no top limit here: mastery and flux limit power, see
        /// PowerLimit). Power below 0 is treated as 0. NaN or infinity is a bug in the caller and
        /// throws (same rule as the power tier table, see docs/decisions.md).
        /// </summary>
        public static float Blend(float atMinPower, float atMaxPower, float power)
        {
            if (float.IsNaN(power) || float.IsInfinity(power))
                throw new ArgumentException($"Power {power} is not a finite number.", nameof(power));
            return Mathf.LerpUnclamped(atMinPower, atMaxPower, Mathf.Max(0f, power));
        }
    }
}
