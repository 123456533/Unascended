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

        public DissolveLook(Material material, int particles, float seconds, float drift)
        {
            Material = material;
            Particles = particles;
            Seconds = seconds;
            Drift = drift;
        }
    }

    /// <summary>How a body moved when it dissolved, in world coordinates. The default is at rest.</summary>
    public readonly struct DissolveMotion
    {
        private readonly Vector3 velocity, turning, balancePoint;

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
