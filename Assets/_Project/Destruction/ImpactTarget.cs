using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// Label on every object a spell can hit (Step 2 slice 4a): says which slab a collider belongs
    /// to, or that it is the indestructible floor. TowerSpawner adds one next to each collider, so
    /// a hit found by a raycast can be traced back to its slab number.
    /// </summary>
    public sealed class ImpactTarget : MonoBehaviour
    {
        /// <summary><see cref="SlabId"/> value for the floor.</summary>
        public const int FloorId = -1;

        [Tooltip("Slab number (Chunk.Id), or -1 for the floor. Set by TowerSpawner.")]
        [SerializeField] private int slabId = FloorId;

        /// <summary>The slab's Chunk.Id, or <see cref="FloorId"/> for the floor.</summary>
        public int SlabId => slabId;

        /// <summary>True for the indestructible floor (no hit record is made for it).</summary>
        public bool IsFloor => slabId == FloorId;

        /// <summary>Adds a label to <paramref name="go"/>. Use <see cref="FloorId"/> for the floor.</summary>
        public static ImpactTarget AddTo(GameObject go, int slabId)
        {
            var target = go.AddComponent<ImpactTarget>();
            target.slabId = slabId < 0 ? FloorId : slabId;
            return target;
        }
    }
}
