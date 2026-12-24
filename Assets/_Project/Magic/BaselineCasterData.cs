using UnityEngine;

namespace Unascended.Magic
{
    /// <summary>
    /// Tunable numbers for the baseline test's player caster (docs/design/baseline-test.md).
    /// Scroll-to-power settings (slice 1), the placeholder flux bar and mastery numbers (slice 2),
    /// and the debug hit markers (slice 4a).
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

        [Header("Hit markers (debug placeholder)")]
        [Tooltip("Width in metres of the yellow cube shown where an icicle hits.")]
        [SerializeField] private float hitMarkerSize = 0.3f;

        [Tooltip("Most hit markers shown at once. When all are in use, the oldest moves to the new hit.")]
        [SerializeField] private int hitMarkerMaxCount = 50;

        [Header("Base cut (debug key B)")]
        [Tooltip("Height in metres at which B shoots at the tower.")]
        [SerializeField] private float baseCutHeight = 1.5f;

        [Tooltip("Shots for one round of the tower. The next round aims between them.")]
        [SerializeField] private int baseCutShotsPerRound = 12;

        [Tooltip("Most rounds before it gives up.")]
        [SerializeField] private int baseCutRounds = 3;

        [Tooltip("Time between two shots, in seconds.")]
        [SerializeField] private float baseCutSecondsPerShot = 0.1f;

        public float BaseCutHeight => baseCutHeight;
        public int BaseCutShotsPerRound => baseCutShotsPerRound;
        public int BaseCutRounds => baseCutRounds;
        public float BaseCutSecondsPerShot => baseCutSecondsPerShot;
        public float PowerStepPerNotch => powerStepPerNotch;
        public float HitMarkerSize => hitMarkerSize;
        public int HitMarkerMaxCount => hitMarkerMaxCount;
        public float ScrollUnitsPerNotch => scrollUnitsPerNotch;
        public float FluxCapacity => fluxCapacity;
        public float FluxRefillPerSecond => fluxRefillPerSecond;
        public float StartingMastery => startingMastery;
        public float MasteryStep => masteryStep;
    }
}
