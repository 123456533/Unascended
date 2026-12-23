using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// Label on every object a spell can hit (Step 2 slice 4a): says which slab or piece a collider belongs
    /// to, or that it is the indestructible floor. TowerSpawner adds one next to each collider, so
    /// a hit found by a raycast can be traced back to its slab number.
    /// </summary>
    public sealed class ImpactTarget : MonoBehaviour
    {
        /// <summary><see cref="SlabId"/> value for the floor.</summary>
        public const int FloorId = -1;

        [Tooltip("Slab or piece number, or -1 for the floor. Set when the object is made.")]
        [SerializeField] private int slabId = FloorId;

        [Tooltip("The structure this slab belongs to (the Tower object). Empty for the floor. Set by TowerSpawner.")]
        [SerializeField] private Transform structure;

        /// <summary>The structure this slab belongs to; hit positions are stored relative to it. Null for the floor.</summary>
        public Transform Structure => structure;

        /// <summary>The slab or piece number (pieces carry on after the slabs), or <see cref="FloorId"/> for the floor.</summary>
        public int SlabId => slabId;

        /// <summary>True for the indestructible floor (no hit record is made for it).</summary>
        public bool IsFloor => slabId == FloorId;

        /// <summary>Adds a label to <paramref name="go"/>. Use <see cref="FloorId"/> and no structure for the floor.</summary>
        public static ImpactTarget AddTo(GameObject go, int slabId, Transform structure)
        {
            var target = go.AddComponent<ImpactTarget>();
            target.slabId = slabId < 0 ? FloorId : slabId;
            target.structure = structure;
            return target;
        }
    }
}
