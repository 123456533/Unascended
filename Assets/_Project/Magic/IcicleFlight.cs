using System;
using Unity.Mathematics;

namespace Unascended.Magic
{
    /// <summary>
    /// One flying icicle's path (Step 2 slice 3b): a straight line with no drop, at a fixed speed,
    /// until its lifetime runs out (owner decisions: 40 m/s, 3 s, values in the Icicle data file).
    /// Pure code: the position is worked out from the time since firing, not by adding up frames,
    /// so it does not drift and the same time always gives the same place.
    /// Slice 4a adds <see cref="SweepFor"/>: the stretch of path the tip covered in one frame,
    /// which IcicleProjectiles checks for hits.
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

        /// <summary>
        /// How far back each frame's stretch starts before the previous frame's tip, in metres, so a
        /// surface lying exactly on the join between two frames' stretches is still found.
        /// </summary>
        public const float SweepOverlap = 0.001f;

        /// <summary>Tip position of an icicle of the given length, the given number of seconds after firing.</summary>
        public float3 TipAt(float seconds, float length) => PositionAt(seconds) + Direction * length;

        /// <summary>
        /// Seconds after firing when the tip of an icicle of the given length reaches a point on its
        /// path. 0 if the tip was already past it when it fired (it grew into a wall).
        /// </summary>
        public float AgeWhenTipReaches(float3 point, float length) =>
            math.max(0f, (math.dot(point - Origin, Direction) - length) / Speed);

        /// <summary>
        /// The stretch of the path to check for hits in one frame (slice 4a): from where the tip was
        /// at <paramref name="fromSeconds"/> to where it is at <paramref name="toSeconds"/>, so the
        /// icicle cannot skip through a slab however long the frame or however small the icicle.
        ///
        /// The first frame (<paramref name="fromSeconds"/> 0) starts at the back end at firing, so a
        /// tip that grew into a wall before firing is still caught. Later frames start
        /// <see cref="SweepOverlap"/> before the previous tip. The end stops at the lifetime, so a
        /// frame that passes 3 s checks exactly up to 3 s and no further.
        /// Taken together the stretches cover the line from the back end to the tip at the lifetime
        /// with no gaps, whatever the frame lengths, so the first hit is the same at any frame rate.
        /// </summary>
        public void SweepFor(float fromSeconds, float toSeconds, float length, out float3 start, out float3 end)
        {
            float to = math.min(toSeconds, Lifetime);
            start = fromSeconds <= 0f
                ? Origin
                : TipAt(fromSeconds, length) - Direction * SweepOverlap;
            end = TipAt(to, length);
        }
    }
}
