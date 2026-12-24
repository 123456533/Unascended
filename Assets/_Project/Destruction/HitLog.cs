using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// The list of recorded hits, in memory only (Step 2 slice 4b; saving is Step 6). Numbers hits
    /// 0, 1, 2 and so on, gives each its seed, and works out its place relative to the structure hit.
    /// Floor hits are not recorded and do not use up a number (owner decision).
    /// </summary>
    public sealed class HitLog
    {
        private readonly uint saveSeed;
        private readonly List<HitRecord> hits = new List<HitRecord>();

        public HitLog(uint saveSeed) => this.saveSeed = saveSeed;

        /// <summary>All recorded hits. A hit's number is its place in this list.</summary>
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
            int number = hits.Count;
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
            record = new HitRecord(number, target.SlabId, power, tier, HitSeed.For(saveSeed, number),
                worldPoint, direction, localPoint, localDirection, evaporation);
            hits.Add(record);
            return true;
        }
    }
}
