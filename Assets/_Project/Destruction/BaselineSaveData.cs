using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// Stand-in for a player's save (Step 2 slice 4b): only the save seed, which is mixed into every
    /// hit's seed. The save system (Step 6) will make one seed per save.
    /// </summary>
    [CreateAssetMenu(fileName = "BaselineSave", menuName = "Unascended/Baseline Save (baseline test)")]
    public sealed class BaselineSaveData : ScriptableObject
    {
        [Tooltip("Whole number mixed into every hit's random seed. 0 counts as 'not set'.")]
        [SerializeField] private uint saveSeed = 12345;

        public uint SaveSeed => saveSeed;
    }
}
