using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// Limits that keep destruction affordable (docs/design/destruction.md, "Budgets").
    /// The baseline test uses one file. Per-stage minimum sizes are still open in the design.
    /// </summary>
    [CreateAssetMenu(fileName = "Budgets", menuName = "Unascended/Destruction Budgets")]
    public sealed class DestructionBudgets : ScriptableObject
    {
        [Tooltip("Most bodies (objects that Unity's physics moves) at once, resting ones included. Enforced, never exceeded. Per structure for now.")]
        [Min(1)]
        [SerializeField] private int maxLivePhysicsChunks = 300;

        [Tooltip("Bodies of at least this many cubic metres are the last to go when there are too many.")]
        [Min(0.001f)]
        [SerializeField] private float removeLastVolume = 8f;

        [Tooltip("Smallest chunk allowed, in metres, measured as the longest side of the chunk's bounding box. Smaller debris dissolves.")]
        [Min(0.01f)]
        [SerializeField] private float minChunkSize = 0.25f;

        [Tooltip("What fell is removed once it is this far below the foot of its structure, in metres: it went over the edge of the floor.")]
        [Min(0.01f)]
        [SerializeField] private float removeBelowDepth = 20f;

        public float RemoveBelowDepth => removeBelowDepth;
        public int MaxLivePhysicsChunks => maxLivePhysicsChunks;
        public float RemoveLastVolume => removeLastVolume;
        public float MinChunkSize => minChunkSize;

        /// <summary>Pieces smaller than this stop breaking: twice the minimum (owner decision 2026-12-23).</summary>
        public float SmallestToBreak => 2f * minChunkSize;
    }
}
