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
        [Tooltip("Most physics chunks allowed to be live (falling or moving) at once in a scene. Enforced, never exceeded.")]
        [Min(1)]
        [SerializeField] private int maxLivePhysicsChunks = 300;

        [Tooltip("Smallest chunk allowed, in metres, measured as the longest side of the chunk's bounding box. Smaller debris dissolves.")]
        [Min(0.01f)]
        [SerializeField] private float minChunkSize = 0.25f;

        public int MaxLivePhysicsChunks => maxLivePhysicsChunks;
        public float MinChunkSize => minChunkSize;

        /// <summary>Pieces smaller than this stop breaking: twice the minimum (owner decision 2026-12-23).</summary>
        public float SmallestToBreak => 2f * minChunkSize;
    }
}
