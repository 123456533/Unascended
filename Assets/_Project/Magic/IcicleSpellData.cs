using System;
using Unascended.Destruction;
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

        [Header("Shape (slice 3b, owner decision 2026-12-21, placeholder)")]
        [Tooltip("Number of flat sides around the icicle. 6 = hexagonal.")]
        [Min(3)]
        [SerializeField] private int sides = 6;

        [Tooltip("Width of the icicle's back end, measured corner to corner, as a fraction of its length. " +
                 "0.125 = one eighth. It tapers from there to a point at the tip.")]
        [Min(0.001f)]
        [SerializeField] private float baseWidthPerLength = 0.125f;

        [Header("Spawn and flight (slice 3b, owner decisions 2026-12-21, placeholders)")]
        [Tooltip("Metres in front of the camera, along the aim, where the icicle's back end sits while it grows.")]
        [Min(0f)]
        [SerializeField] private float spawnDistance = 2f;

        [Tooltip("Flight speed in metres per second. Straight line, no drop.")]
        [Min(0.01f)]
        [SerializeField] private float flightSpeed = 40f;

        [Tooltip("Seconds a flying icicle lasts before it disappears (if it hits nothing).")]
        [Min(0.01f)]
        [SerializeField] private float lifetimeSeconds = 3f;

        [Tooltip("Weight of the ice in kilograms per cubic metre. With the size and speed it decides how hard a hit shoves loose pieces.")]
        [Min(0.001f)]
        [SerializeField] private float density = 917f;

        [Header("Evaporation (slice 4e, owner decisions 2026-12-24, placeholders: every spell will differ)")]
        [Tooltip("Share of the directly hit stone that dissolves instead of becoming rubble. 0 = nothing, 1 = all of it.")]
        [Range(0f, 1f)]
        [SerializeField] private float evaporation = 1f;

        [Tooltip("Material of the small particles that dissolving pieces break into. None: the pieces just disappear.")]
        [SerializeField] private Material dissolveMaterial;

        [Tooltip("Particles per dissolving piece.")]
        [Min(1)]
        [SerializeField] private int dissolveParticles = 30;

        [Tooltip("Seconds in which the particles shrink and fade to nothing.")]
        [Min(0.01f)]
        [SerializeField] private float dissolveSeconds = 0.4f;

        [Tooltip("Speed at which the particles drift apart, in metres per second.")]
        [Min(0f)]
        [SerializeField] private float dissolveDrift = 0.5f;

        public Material DissolveMaterial => dissolveMaterial;
        public int DissolveParticles => dissolveParticles;
        public float DissolveSeconds => dissolveSeconds;
        public float DissolveDrift => dissolveDrift;

        /// <summary>What a hit of this power dissolves: pieces within half the icicle's width of the impact.</summary>
        public Evaporation EvaporationForPower(float power) =>
            new Evaporation(evaporation, 0.5f * baseWidthPerLength * LengthForPower(power));

        public int Sides => sides;
        public float Density => density;
        public float BaseWidthPerLength => baseWidthPerLength;
        public float SpawnDistance => spawnDistance;
        public float FlightSpeed => flightSpeed;
        public float LifetimeSeconds => lifetimeSeconds;

        public float LengthForPower(float power) => Blend(lengthAtMinPower, lengthAtMaxPower, power);

        /// <summary>Weight in kilograms of an icicle of this power: the volume of its pointed shape times the density.</summary>
        public float MassForPower(float power)
        {
            float length = LengthForPower(power), radius = length * baseWidthPerLength * 0.5f;
            float backEnd = 0.5f * sides * radius * radius * Mathf.Sin(2f * Mathf.PI / sides);
            return backEnd * length / 3f * density;
        }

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
