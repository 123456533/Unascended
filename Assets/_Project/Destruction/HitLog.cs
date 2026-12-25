using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// The list of recorded hits, in memory only (Step 2 slice 4b). Numbers hits
    /// 0, 1, 2 and so on, gives each its seed, and works out its place relative to the structure hit.
    /// Floor hits are not recorded and do not use up a number (owner decision).
    /// A save keeps only <see cref="SaveSeed"/> and <see cref="NextNumber"/> (Step 6 slice 6b), so after loading the hits
    /// go on with the same seeds. The hits themselves are a debug tool (slice 6c): only the most recent ones are kept, and
    /// those from before loading are only there if <see cref="HitFile"/> had them.
    /// </summary>
    public sealed class HitLog
    {
        private readonly int mostHits;
        private readonly List<HitRecord> hits = new List<HitRecord>();

        /// <param name="nextNumber">Number of the next hit. Above 0 after loading a save.</param>
        /// <param name="mostHits">The list never holds more than this: the oldest are dropped. Numbers and seeds go on.</param>
        /// <param name="earlier">Hits from before, oldest first, if they are known. The last one comes right before the next number.</param>
        public HitLog(uint saveSeed, int nextNumber = 0, int mostHits = int.MaxValue, IReadOnlyList<HitRecord> earlier = null)
        {
            if (nextNumber < 0) throw new ArgumentOutOfRangeException(nameof(nextNumber), nextNumber, "Must be 0 or more.");
            if (mostHits < 1) throw new ArgumentOutOfRangeException(nameof(mostHits), mostHits, "Must be 1 or more.");
            SaveSeed = saveSeed;
            NextNumber = nextNumber;
            this.mostHits = mostHits;
            if (earlier == null || earlier.Count == 0) return;
            if (earlier[earlier.Count - 1].Number != nextNumber - 1)
                throw new ArgumentException($"The last hit must have number {nextNumber - 1}.", nameof(earlier));
            for (int i = Math.Max(0, earlier.Count - mostHits); i < earlier.Count; i++) hits.Add(earlier[i]);
        }

        /// <summary>Mixed into the seed of every hit. See <see cref="HitSeed"/>.</summary>
        public uint SaveSeed { get; }

        /// <summary>The number the next hit will get. Numbers are never reused.</summary>
        public int NextNumber { get; private set; }

        /// <summary>The most recent hits, oldest first. Not the number of hits ever made: that is <see cref="NextNumber"/>.</summary>
        public IReadOnlyList<HitRecord> Hits => hits;

        /// <summary>
        /// Records a hit on a slab and returns true. Returns false and records nothing for the floor
        /// or for something with no label (null).
        /// </summary>
        /// <param name="pose">For a chunk that fell: where the structure would be now if it had moved along with the chunk.
        /// Leave out for one that stands.</param>
        public bool TryRecord(ImpactTarget target, float power, int tier, Vector3 worldPoint,
            Vector3 worldDirection, out HitRecord record, Pose? pose = null, Evaporation evaporation = default)
        {
            record = default;
            if (target == null || target.IsFloor) return false;

            Transform structure = target.Structure;
            if (structure == null)
                throw new InvalidOperationException($"Slab {target.SlabId} does not say which structure it belongs to.");

            Vector3 direction = worldDirection.normalized;
            int number = NextNumber;
            Vector3 localPoint, localDirection;
            if (pose is Pose moved)
            {
                Quaternion back = Quaternion.Inverse(moved.rotation);
                localPoint = back * (worldPoint - moved.position);
                localDirection = back * direction;
            }
            else
            {
                localPoint = structure.InverseTransformPoint(worldPoint);
                localDirection = structure.InverseTransformDirection(direction);
            }
            record = new HitRecord(number, target.SlabId, power, tier, HitSeed.For(SaveSeed, number),
                worldPoint, direction, localPoint, localDirection, evaporation);
            if (hits.Count == mostHits) hits.RemoveAt(0);
            hits.Add(record);
            NextNumber = number + 1;
            return true;
        }
    }
}
