using UnityEngine;

namespace Unascended.Magic
{
    /// <summary>
    /// Tunable numbers for the baseline test's player caster (docs/design/baseline-test.md).
    /// Slice 1 holds the scroll-to-power settings. Slice 2 adds the placeholder flux bar and mastery.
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

        public float PowerStepPerNotch => powerStepPerNotch;
        public float ScrollUnitsPerNotch => scrollUnitsPerNotch;
    }
}
