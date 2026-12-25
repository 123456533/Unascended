using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>When the hit records are written to a file and read back (see <see cref="HitFile"/>).</summary>
    public enum HitFileUse
    {
        /// <summary>In the Unity Editor and in development builds, not in a shipped game.</summary>
        DevelopmentOnly = 0,
        Always = 1,
        Never = 2,
    }

    /// <summary>
    /// Stand-in for a player's save (Step 2 slice 4b): the save seed, which is mixed into every
    /// hit's seed, and the settings of the hit list, which is a debug tool (Step 6 slice 6c).
    /// </summary>
    [CreateAssetMenu(fileName = "BaselineSave", menuName = "Unascended/Baseline Save (baseline test)")]
    public sealed class BaselineSaveData : ScriptableObject
    {
        [Tooltip("Whole number mixed into every hit's random seed. 0 counts as 'not set'.")]
        [SerializeField] private uint saveSeed = 12345;

        [Tooltip("Debug: when the hit records are kept in a file beside the save. The save never needs that file.")]
        [SerializeField] private HitFileUse hitFile = HitFileUse.DevelopmentOnly;

        [Tooltip("The list of hits in memory holds at most this many. The oldest are dropped first.")]
        [SerializeField] private int mostHits = 4000;

        public uint SaveSeed => saveSeed;
        public int MostHits => mostHits;

        /// <summary>Whether this running game uses the hit file.</summary>
        public bool UsesHitFile => Uses(hitFile, Debug.isDebugBuild);   // true in the Editor and in development builds

        public static bool Uses(HitFileUse setting, bool development) =>
            setting == HitFileUse.Always || (setting == HitFileUse.DevelopmentOnly && development);
    }
}
