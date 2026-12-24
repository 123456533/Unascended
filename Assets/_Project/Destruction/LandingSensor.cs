using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>One landing hard enough to break something. The point is among the shapes in the chunk list.</summary>
    public struct Landing
    {
        public int Chunk;
        public Vector3 Point;

        /// <summary>Joules, and the speed into the surface in metres per second.</summary>
        public double Energy;
        public float Speed;
    }

    /// <summary>
    /// Sits on every body that fell (Step 4 slice 4c). Unity tells it when the body touches something new, and it passes
    /// that on to its <see cref="DestructibleStructure"/>. Unity only says so after the bounce, so it remembers how
    /// the body was moving just before.
    /// </summary>
    public sealed class LandingSensor : MonoBehaviour
    {
        internal DestructibleStructure Structure;
        internal Rigidbody Body;

        /// <summary>Where the body's origin is among the shapes in the chunk list.</summary>
        internal Vector3 Centre;

        /// <summary>Seconds until landing can break this body. See <see cref="FractureData.LandingPauseSeconds"/>.</summary>
        internal float Pause;

        /// <summary>The hardest landing that still waits to be carried out.</summary>
        internal bool HasLanding;
        internal Landing Hardest;

        private Vector3 velocity, turning, balancePoint, position;
        private Quaternion rotation = Quaternion.identity;

        /// <summary>Call just before every physics step.</summary>
        internal void Remember(float seconds)
        {
            Pause -= seconds;
            velocity = Body.linearVelocity;
            turning = Body.angularVelocity;
            balancePoint = Body.worldCenterOfMass;
            position = Body.position;
            rotation = Body.rotation;
        }

        /// <summary>How fast a spot on the body was moving before the bounce. Far ends of a tipping body are the fastest.</summary>
        internal Vector3 VelocityAt(Vector3 point) => velocity + Vector3.Cross(turning, point - balancePoint);

        /// <summary>Turns a spot in the world into where it is among the shapes in the chunk list.</summary>
        internal Vector3 AmongShapes(Vector3 point) => Quaternion.Inverse(rotation) * (point - position) + Centre;

        private void OnCollisionEnter(Collision collision)
        {
            if (Structure != null) Structure.Touched(this, collision);
        }
    }
}
