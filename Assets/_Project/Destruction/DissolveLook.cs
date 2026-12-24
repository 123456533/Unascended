using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>How dissolving stone looks. Every spell has its own, and so has removed debris (Step 5 slice 5d).</summary>
    public readonly struct DissolveLook
    {
        /// <summary>Material of the particles. None: the pieces just disappear.</summary>
        public readonly Material Material;

        /// <summary>Particles for each piece.</summary>
        public readonly int Particles;

        /// <summary>Seconds in which they shrink and fade to nothing.</summary>
        public readonly float Seconds;

        /// <summary>Speed at which they drift apart, in metres per second.</summary>
        public readonly float Drift;

        /// <summary>How large chunks split before they dissolve. The default does not split.</summary>
        public readonly DissolveSplit Split;

        public DissolveLook(Material material, int particles, float seconds, float drift, DissolveSplit split = default)
        {
            Material = material;
            Particles = particles;
            Seconds = seconds;
            Drift = drift;
            Split = split;
        }
    }

    /// <summary>How chunks that are too large to dissolve in one go split first. See <see cref="DissolveSplitter"/>.</summary>
    public readonly struct DissolveSplit
    {
        /// <summary>Chunks up to this size dissolve right away. Longest side in metres.</summary>
        public readonly float WholeSize;

        /// <summary>Parts a chunk splits into each time.</summary>
        public readonly int Pieces;

        /// <summary>How often it can happen. Then what is left dissolves whatever its size. 0: chunks never split.</summary>
        public readonly int Rounds;

        /// <summary>Seconds from one split to the next.</summary>
        public readonly float RoundSeconds;

        /// <summary>Most splitting pieces at once. Above that, chunks dissolve right away.</summary>
        public readonly int MostPieces;

        public DissolveSplit(float wholeSize, int pieces, int rounds, float roundSeconds, int mostPieces)
        {
            WholeSize = wholeSize;
            Pieces = pieces;
            Rounds = rounds;
            RoundSeconds = roundSeconds;
            MostPieces = mostPieces;
        }
    }

    /// <summary>How a body moved when it dissolved, in world coordinates. The default is at rest.</summary>
    public readonly struct DissolveMotion
    {
        private readonly Vector3 velocity, turning, balancePoint;

        /// <summary>Spin, in radians per second around this axis.</summary>
        public Vector3 Turning => turning;

        public DissolveMotion(Vector3 velocity, Vector3 turning, Vector3 balancePoint)
        {
            this.velocity = velocity;
            this.turning = turning;
            this.balancePoint = balancePoint;
        }

        public DissolveMotion(Rigidbody body)
        {
            velocity = body.linearVelocity;
            turning = body.angularVelocity;
            balancePoint = body.worldCenterOfMass;
        }

        /// <summary>Speed of the spot of the body that is here: further from the balance point swings faster.</summary>
        public Vector3 At(Vector3 point) => velocity + Vector3.Cross(turning, point - balancePoint);
    }
}
