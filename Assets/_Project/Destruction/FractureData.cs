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

        [Tooltip("When a break frees more bodies than this, they wait for a frame without other breaking work, so no frame gets too long.")]
        [Min(0)]
        [SerializeField] private int mostBodiesInBusyFrame = 20;

        [Header("Loose pieces")]
        [Tooltip("Friction of small loose pieces. Close to 0 is slippery, so they slide out of the wall and out from under what falls. Unity's normal value is 0.6.")]
        [Range(0f, 1f)]
        [SerializeField] private float looseFriction = 0.05f;

        [Tooltip("A loose piece stays slippery until it has moved this far, in metres, so it can get out of the wall.")]
        [Min(0f)]
        [SerializeField] private float gripAfterDistance = 0.5f;

        [Tooltip("Seconds after that until it gets normal friction, so it does not slide across the ground.")]
        [Min(0f)]
        [SerializeField] private float gripAfterSeconds = 0.5f;

        [Tooltip("A hit never makes a loose piece faster than this, in metres per second.")]
        [Min(0f)]
        [SerializeField] private float fastestShove = 6f;

        [Tooltip("A wedged loose piece that did not get out of the wall is tugged after this many seconds, and again after as many.")]
        [Min(0.02f)]
        [SerializeField] private float tugAfterSeconds = 0.5f;

        [Tooltip("Speed of a tug, in metres per second.")]
        [Min(0f)]
        [SerializeField] private float tugSpeed = 3f;

        [Tooltip("How often a wedged piece is tugged before it is left where it is.")]
        [Min(0)]
        [SerializeField] private int mostTugs = 8;

        [Tooltip("A hit throws a loose piece back toward the shooter when something solid is this close behind it, in metres.")]
        [Min(0f)]
        [SerializeField] private float blockedWithin = 1f;

        [Header("Load-bearing failure")]
        [Tooltip("The cracks at each spot where a pillar gives way, like those of a hit. How much a pillar carries is the material's load strength.")]
        [SerializeField] private FractureAmounts pillarCracks = new FractureAmounts(2.5f, 16, 1);

        [Tooltip("Most spots that crack because of one hit. Other overloaded pillars come loose in one piece. More spots take more time.")]
        [Min(0)]
        [SerializeField] private int mostPillarSpots = 6;

        [Tooltip("Heights at which balance is checked, this far apart in metres. A part above such a height whose center of mass is not over what holds it tips over.")]
        [Min(0.01f)]
        [SerializeField] private float balanceStep = 0.5f;

        [Tooltip("Parts smaller than this many cubic metres never tip over, so small ledges stay.")]
        [Min(0f)]
        [SerializeField] private float balanceLeastVolume = 8f;

        [Tooltip("What tips over is pushed gently toward that side while it is slower than this, in metres per second at its balance point. Without it, a heavy top sometimes stays up though nothing sound holds it. 0: no push.")]
        [Min(0f)]
        [SerializeField] private float tipPushSpeed = 0.5f;

        [Tooltip("Seconds from one such push to the next. The first one comes at once.")]
        [Min(0.02f)]
        [SerializeField] private float tipPushAfterSeconds = 0.5f;

        [Tooltip("Most pushes for one part. Meanwhile it is kept awake. 0: neither.")]
        [Min(0)]
        [SerializeField] private int mostTipPushes = 10;

        [Tooltip("Once its balance point has come down this many metres, it is on its way and left alone.")]
        [Min(0f)]
        [SerializeField] private float tipDoneDrop = 1f;

        [Header("Landing")]
        [Tooltip("Seconds after a break in which landing cannot break the parts again, so they do not shatter in an endless chain.")]
        [Min(0f)]
        [SerializeField] private float landingPauseSeconds = 0.25f;

        [Tooltip("A body smaller than this many cubic metres never breaks by landing, however far it falls. Spells still break it. 0: every size breaks.")]
        [Min(0f)]
        [SerializeField] private float landingLeastVolume = 1f;

        [Tooltip("A body of at least this many cubic metres splits along large cracks when it lands too hard. Smaller ones only break where they touch.")]
        [Min(0.001f)]
        [SerializeField] private float splitLeastVolume = 8f;

        [Tooltip("Most parts one landing splits a body into.")]
        [Min(1)]
        [SerializeField] private int mostSplitParts = 5;

        [Tooltip("Something fallen that moves slower than this counts as ground for what lands on it, in metres per second.")]
        [Min(0f)]
        [SerializeField] private float lyingStillSpeed = 0.5f;

        [Header("Drawing")]
        [Tooltip("Seconds after something fallen or a section of what stands last broke or was hit until all its chunks are drawn as one mesh, which saves draw calls. It looks the same.")]
        [Min(0f)]
        [SerializeField] private float mergeAfterSeconds = 0.5f;

        [Tooltip("Height of the sections in which what stands is drawn as one mesh each, in metres. A hit switches only the sections it changes back to single chunks. Counts from the next time the tower is built or loaded.")]
        [Min(0.1f)]
        [SerializeField] private float mergeSectionHeight = 2f;

        [Header("Removed debris (Step 5 slice 5d). What spells dissolve has its look in the spell's file.")]
        [Tooltip("Material of the small particles that removed debris breaks into. None: it just disappears.")]
        [SerializeField] private Material dissolveMaterial;

        [Tooltip("Particles per removed piece.")]
        [Min(1)]
        [SerializeField] private int dissolveParticles = 10;

        [Tooltip("Seconds in which the particles shrink and fade to nothing.")]
        [Min(0.01f)]
        [SerializeField] private float dissolveSeconds = 0.4f;

        [Tooltip("Speed at which the particles drift apart, in metres per second. The speed of the piece is added.")]
        [Min(0f)]
        [SerializeField] private float dissolveDrift = 0.5f;

        [Tooltip("Removed chunks longer than this split into parts before they dissolve, in metres. Smaller ones dissolve right away.")]
        [Min(0.01f)]
        [SerializeField] private float dissolveWholeSize = 2f;

        [Tooltip("Parts a large chunk splits into each time.")]
        [Min(2)]
        [SerializeField] private int dissolveSplitPieces = 4;

        [Tooltip("How often a large chunk and its parts can split. Then what is left dissolves whatever its size. 0: never.")]
        [Range(0, 5)]
        [SerializeField] private int dissolveSplitRounds = 3;

        [Tooltip("Seconds from one split to the next.")]
        [Min(0.01f)]
        [SerializeField] private float dissolveRoundSeconds = 0.15f;

        [Tooltip("Most splitting pieces drawn at once. Above that, large chunks dissolve right away.")]
        [Min(0)]
        [SerializeField] private int mostSplittingPieces = 200;

        /// <summary>How removed debris looks while it dissolves.</summary>
        public DissolveLook DissolveLook => new DissolveLook(dissolveMaterial, dissolveParticles, dissolveSeconds, dissolveDrift,
            new DissolveSplit(dissolveWholeSize, dissolveSplitPieces, dissolveSplitRounds, dissolveRoundSeconds, mostSplittingPieces));

        public int DepthCount => depths.Length;
        public float PieceDrawnScale => pieceDrawnScale;
        public float GrazeDepth => grazeDepth;
        public float BuildMillisecondsPerFrame => buildMillisecondsPerFrame;
        public int MostBodiesInBusyFrame => mostBodiesInBusyFrame;
        public float LooseFriction => looseFriction;
        public float BlockedWithin => blockedWithin;
        public float FastestShove => fastestShove;
        public float TugAfterSeconds => tugAfterSeconds;
        public float TugSpeed => tugSpeed;
        public int MostTugs => mostTugs;
        public float GripAfterDistance => gripAfterDistance;
        public float GripAfterSeconds => gripAfterSeconds;
        public FractureAmounts PillarCracks => pillarCracks;
        public int MostPillarSpots => mostPillarSpots;
        public float BalanceStep => balanceStep;
        public float BalanceLeastVolume => balanceLeastVolume;
        public float TipPushSpeed => tipPushSpeed;
        public float TipPushAfterSeconds => tipPushAfterSeconds;
        public int MostTipPushes => mostTipPushes;
        public float TipDoneDrop => tipDoneDrop;
        public float LandingPauseSeconds => landingPauseSeconds;
        public float LyingStillSpeed => lyingStillSpeed;
        public float MergeAfterSeconds => mergeAfterSeconds;
        public float MergeSectionHeight => mergeSectionHeight;
        public float LandingLeastVolume => landingLeastVolume;
        public float SplitLeastVolume => splitLeastVolume;
        public int MostSplitParts => mostSplitParts;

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
