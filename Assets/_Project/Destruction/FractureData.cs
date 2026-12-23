using System;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>How much one hit breaks at one depth. Plain numbers, so fracture needs to know nothing else.</summary>
    [Serializable]
    public struct FractureAmounts
    {
        [Tooltip("How far from the impact the small pieces are spread, in metres.")]
        public float reach;

        [Tooltip("Pieces inside the reach, smallest near the impact.")]
        public int nearPieces;

        [Tooltip("Most large pieces that the rest of the chunk, outside the reach, breaks into.")]
        public int largePieces;

        public FractureAmounts(float reach, int nearPieces, int largePieces)
        {
            this.reach = reach;
            this.nearPieces = nearPieces;
            this.largePieces = largePieces;
        }
    }

    /// <summary>
    /// How strongly hits break things (Step 3 slice 3c). "Depth" is how much stronger the hit is than
    /// the material: power tier - hardness tier + 1. Depth 0 or less does nothing. One entry per depth.
    /// </summary>
    [CreateAssetMenu(fileName = "Fracture", menuName = "Unascended/Fracture Amounts")]
    public sealed class FractureData : ScriptableObject
    {
        [Tooltip("Amounts for depth 1, 2, 3 and so on. One entry per power tier.")]
        [SerializeField] private FractureAmounts[] depths =
        {
            new FractureAmounts(0.4f, 6, 3),
            new FractureAmounts(0.8f, 8, 3),
            new FractureAmounts(1.5f, 10, 0),
            new FractureAmounts(2.5f, 30, 0),
        };

        [Tooltip("Size pieces are drawn at, so cracks show. 0.98 is 2% smaller. Colliders keep the exact shape.")]
        [Range(0.5f, 1f)]
        [SerializeField] private float pieceDrawnScale = 0.98f;

        public int DepthCount => depths.Length;
        public float PieceDrawnScale => pieceDrawnScale;

        /// <summary>Amounts for a depth, counting from 1. Deeper than the list goes means the last entry.</summary>
        public FractureAmounts AmountsFor(int depth)
        {
            if (depth < 1) throw new ArgumentOutOfRangeException(nameof(depth), depth, "Depth starts at 1.");
            return depths[Math.Min(depth, depths.Length) - 1];
        }

        /// <summary>
        /// Depth of a hit: 0 when it does nothing. The one place that decides how strong a hit is, so an
        /// energy rule (penetration) can replace it later.
        /// </summary>
        public static int DepthFor(int powerTier, int hardnessTier, bool indestructible) =>
            indestructible ? 0 : Math.Max(0, powerTier - hardnessTier + 1);
    }
}
