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

        [Tooltip("Small pieces for the whole hit, shared by all slabs within reach. Smallest near the impact.")]
        public int nearPieces;

        [Tooltip("Most large leftovers, outside the reach, in the slab that was hit. Each neighbour gets one, or none if this is 0.")]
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
            new FractureAmounts(0.4f, 6, 2),
            new FractureAmounts(0.8f, 8, 2),
            new FractureAmounts(1.5f, 16, 1),
            new FractureAmounts(2.5f, 30, 1),
        };

        [Tooltip("Size small pieces are drawn at, so cracks show. 0.98 is 2% smaller. Large leftovers are drawn at full size. Colliders keep the exact shape.")]
        [Range(0.5f, 1f)]
        [SerializeField] private float pieceDrawnScale = 0.98f;

        [Tooltip("A neighbouring slab stays whole when the reach goes less than this far into it, in metres.")]
        [Min(0f)]
        [SerializeField] private float grazeDepth = 0.05f;

        [Tooltip("Time per frame for making the pieces of a break, in milliseconds. The rest waits for the next frames.")]
        [Min(0f)]
        [SerializeField] private float buildMillisecondsPerFrame = 8f;

        [Tooltip("Speed that small pieces knocked loose get in the direction of the shot, in metres per second.")]
        [Min(0f)]
        [SerializeField] private float loosePushSpeed = 2f;

        [Header("Collapse")]
        [Tooltip("A falling group of at least this volume, in cubic metres, kicks the small loose pieces under it outward, so it does not jam on them.")]
        [Min(0.001f)]
        [SerializeField] private float collapseLeastVolume = 20f;

        [Tooltip("Speed of that kick, in metres per second. 0 turns it off.")]
        [Min(0f)]
        [SerializeField] private float collapseKickSpeed = 12f;

        [Tooltip("How far below the group's lowest point pieces are still kicked, in metres.")]
        [Min(0f)]
        [SerializeField] private float collapseKickDepth = 5f;

        public int DepthCount => depths.Length;
        public float PieceDrawnScale => pieceDrawnScale;
        public float GrazeDepth => grazeDepth;
        public float BuildMillisecondsPerFrame => buildMillisecondsPerFrame;
        public float LoosePushSpeed => loosePushSpeed;
        public float CollapseLeastVolume => collapseLeastVolume;
        public float CollapseKickSpeed => collapseKickSpeed;
        public float CollapseKickDepth => collapseKickDepth;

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
