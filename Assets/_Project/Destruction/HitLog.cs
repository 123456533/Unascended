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
    /// go on with the same seeds, but the hits from before are not in the list.
    /// </summary>
    public sealed class HitLog
    {
        private readonly int firstNumber;
        private readonly List<HitRecord> hits = new List<HitRecord>();

        /// <param name="firstNumber">Number of the first hit in this list. Above 0 after loading a save.</param>
        public HitLog(uint saveSeed, int firstNumber = 0)
        {
            if (firstNumber < 0) throw new ArgumentOutOfRangeException(nameof(firstNumber), firstNumber, "Must be 0 or more.");
            SaveSeed = saveSeed;
            this.firstNumber = firstNumber;
        }

        /// <summary>Mixed into the seed of every hit. See <see cref="HitSeed"/>.</summary>
        public uint SaveSeed { get; }

        /// <summary>The number the next hit will get. Numbers are never reused.</summary>
        public int NextNumber => firstNumber + hits.Count;

        /// <summary>The hits recorded in this list, oldest first.</summary>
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
            hits.Add(record);
            return true;
        }
    }
}
