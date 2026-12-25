using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>
    /// Everything fracture needs to know about one spell hit (Step 2 slice 4b). Plain numbers only.
    /// Used for fracture variety, debugging and the determinism test; saves do not depend on it
    /// (docs/design/destruction.md, "Persistence").
    /// </summary>
    public readonly struct HitRecord
    {
        /// <summary>Which recorded hit this is, counting from 0. Not its place in the list, which drops old hits.</summary>
        public readonly int Number;

        /// <summary>The slab or piece that was hit (its chunk number, <see cref="LiveChunk.Id"/>).</summary>
        public readonly int SlabId;

        /// <summary>Spell power, fixed at the click that started the cast.</summary>
        public readonly float Power;

        /// <summary>Power tier for <see cref="Power"/>, counting from 1.</summary>
        public readonly int Tier;

        /// <summary>Random seed for this hit (HitSeed), stored so nothing has to work it out again.</summary>
        public readonly uint Seed;

        /// <summary>Hit point in world coordinates, metres.</summary>
        public readonly float3 WorldPosition;

        /// <summary>Direction of travel in world coordinates, length 1.</summary>
        public readonly float3 WorldDirection;

        /// <summary>
        /// Hit point relative to the tower, so it holds wherever the tower stands or faces. On something that fell (Step 4
        /// slice 4b): the same spot on the chunk, but where it was before it fell. So the record still says exactly which
        /// spot was hit, wherever the physics had taken it.
        /// </summary>
        public readonly float3 LocalPosition;

        /// <summary>Direction of travel relative to the tower, length 1. Turned back in the same way for something that fell.</summary>
        public readonly float3 LocalDirection;

        /// <summary>What dissolves (Step 4 slice 4e). Stored because it decides which chunks are left.</summary>
        public readonly Evaporation Evaporation;

        public HitRecord(int number, int slabId, float power, int tier, uint seed, float3 worldPosition, float3 worldDirection,
            float3 localPosition, float3 localDirection, Evaporation evaporation = default)
        {
            Evaporation = evaporation;
            Number = number;
            SlabId = slabId;
            Power = power;
            Tier = tier;
            Seed = seed;
            WorldPosition = worldPosition;
            WorldDirection = worldDirection;
            LocalPosition = localPosition;
            LocalDirection = localDirection;
        }
    }
}
