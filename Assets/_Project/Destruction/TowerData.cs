using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// Shape of a hollow tower made of top-level slabs (docs/design/baseline-test.md, "The tower").
    /// The tower is a ring with a flat number of sides (12 in the baseline, never a true circle),
    /// stacked in layers. Each layer is split into slabs along each side; even and odd layers can
    /// use different splits so the vertical seams stagger like brickwork. A slab never wraps a
    /// corner, so every slab stays convex. Layer 0 is the bottom layer.
    /// </summary>
    [CreateAssetMenu(fileName = "Tower", menuName = "Unascended/Tower")]
    public sealed class TowerData : ScriptableObject
    {
        [Tooltip("What the tower's slabs are made of.")]
        [SerializeField] private DestructibleMaterial material;

        [Tooltip("Total height in metres.")]
        [Min(0.01f)]
        [SerializeField] private float height = 20f;

        [Tooltip("Outer width in metres, measured across two opposite flat sides (not corner to corner).")]
        [Min(0.01f)]
        [SerializeField] private float outerWidth = 6f;

        [Tooltip("Number of flat sides of the ring. 3 or more.")]
        [Min(3)]
        [SerializeField] private int sides = 12;

        [Tooltip("Wall thickness in metres. Must be less than half the outer width so the tower stays hollow.")]
        [Min(0.01f)]
        [SerializeField] private float wallThickness = 1f;

        [Tooltip("Number of stacked layers. Each layer is height / layers tall.")]
        [Min(1)]
        [SerializeField] private int layers = 10;

        [Tooltip("Slabs along each side on even layers (0, 2, 4, ...).")]
        [Min(1)]
        [SerializeField] private int slabsPerSideEvenLayers = 1;

        [Tooltip("Slabs along each side on odd layers (1, 3, 5, ...).")]
        [Min(1)]
        [SerializeField] private int slabsPerSideOddLayers = 2;

        public DestructibleMaterial Material => material;
        public float Height => height;
        public float OuterWidth => outerWidth;
        public int Sides => sides;
        public float WallThickness => wallThickness;
        public int Layers => layers;
        public int SlabsPerSideEvenLayers => slabsPerSideEvenLayers;
        public int SlabsPerSideOddLayers => slabsPerSideOddLayers;

        /// <summary>Height of one layer in metres.</summary>
        public float LayerHeight => height / layers;

        /// <summary>Slabs along each side for the given layer (0 = bottom).</summary>
        public int SlabsPerSide(int layer) => (layer % 2 == 0) ? slabsPerSideEvenLayers : slabsPerSideOddLayers;

        /// <summary>Total number of top-level slabs in the tower.</summary>
        public int TotalSlabCount
        {
            get
            {
                int total = 0;
                for (int layer = 0; layer < layers; layer++) total += sides * SlabsPerSide(layer);
                return total;
            }
        }
    }
}
