using System;
using Unity.Mathematics;

namespace Unascended.Magic
{
    /// <summary>
    /// One flying icicle's path (Step 2 slice 3b): a straight line with no drop, at a fixed speed,
    /// until its lifetime runs out (owner decisions: 40 m/s, 3 s, values in the Icicle data file).
    /// Pure code: the position is worked out from the time since firing, not by adding up frames,
    /// so it does not drift and the same time always gives the same place.
    /// No impact detection yet (slice 4): the icicle passes through everything.
    /// </summary>
    public readonly struct IcicleFlight
    {
        /// <summary>Where the icicle's back end was when it fired.</summary>
        public readonly float3 Origin;

        /// <summary>Direction of travel, always length 1. The tip points this way.</summary>
        public readonly float3 Direction;

        /// <summary>Metres per second.</summary>
        public readonly float Speed;

        /// <summary>Seconds after firing when it disappears.</summary>
        public readonly float Lifetime;

        public IcicleFlight(float3 origin, float3 direction, float speed, float lifetime)
        {
            if (!math.all(math.isfinite(origin)))
                throw new ArgumentException($"Origin {origin} is not finite.", nameof(origin));
            float lengthSq = math.lengthsq(direction);
            if (!(lengthSq > 1e-12f) || float.IsInfinity(lengthSq))
                throw new ArgumentException($"Direction {direction} has no usable length.", nameof(direction));
            if (!(speed > 0f) || float.IsInfinity(speed))
                throw new ArgumentException($"Speed {speed} must be above 0 and finite.", nameof(speed));
            if (!(lifetime > 0f) || float.IsInfinity(lifetime))
                throw new ArgumentException($"Lifetime {lifetime} must be above 0 and finite.", nameof(lifetime));

            Origin = origin;
            Direction = direction * math.rsqrt(lengthSq);
            Speed = speed;
            Lifetime = lifetime;
        }

        /// <summary>Back end position the given number of seconds after firing.</summary>
        public float3 PositionAt(float seconds) => Origin + Direction * (Speed * seconds);

        /// <summary>True once the lifetime has run out (at exactly the lifetime it is gone).</summary>
        public bool IsExpired(float seconds) => seconds >= Lifetime;
    }
}
