using UnityEngine;

namespace Unascended.Magic
{
    /// <summary>
    /// Tunable numbers for the baseline test's player caster (docs/design/baseline-test.md).
    /// Scroll-to-power settings (slice 1), and the placeholder flux bar and mastery numbers (slice 2).
    /// All values are owner-approved placeholders to tune (docs/decisions.md, 2026-12-21).
    /// Test-only placeholder: not the final flux or spellbook system.
    /// </summary>
    [CreateAssetMenu(fileName = "BaselineCaster", menuName = "Unascended/Baseline Caster (baseline test)")]
    public sealed class BaselineCasterData : ScriptableObject
    {
        [Tooltip("Power change for one scroll wheel notch. Must divide 1 evenly (0.05 gives 20 notches from 0 to 1).")]
        [SerializeField] private float powerStepPerNotch = 0.05f;

        [Tooltip("Raw scroll input that counts as one notch. 1 matches the Input System's default " +
                 "(uniform) scroll setting. Raise it if one wheel click moves power more than one step.")]
        [SerializeField] private float scrollUnitsPerNotch = 1f;

        [Header("Flux bar (placeholder)")]
        [Tooltip("Most flux the bar can hold. The bar starts full. Power cannot be set higher than the " +
                 "power whose cast would cost more than this.")]
        [SerializeField] private float fluxCapacity = 100f;

        [Tooltip("Flux added back per second.")]
        [SerializeField] private float fluxRefillPerSecond = 10f;

        [Header("Mastery (debug placeholder)")]
        [Tooltip("Mastery when the scene starts. Power cannot go above mastery (mastery 1 allows power 1).")]
        [SerializeField] private float startingMastery = 1f;

        [Tooltip("How much one debug key press raises or lowers mastery. Mastery has no upper limit and cannot go below 0.")]
        [SerializeField] private float masteryStep = 0.25f;

        public float PowerStepPerNotch => powerStepPerNotch;
        public float ScrollUnitsPerNotch => scrollUnitsPerNotch;
        public float FluxCapacity => fluxCapacity;
        public float FluxRefillPerSecond => fluxRefillPerSecond;
        public float StartingMastery => startingMastery;
        public float MasteryStep => masteryStep;
    }
}
