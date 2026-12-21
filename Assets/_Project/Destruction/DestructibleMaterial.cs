using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// A material that destruction reads: how hard it is, and whether it can be broken at all.
    /// A hit affects the material when the hit's power tier is at least the hardness tier
    /// (see docs/design/destruction.md). Indestructible materials ignore every tier.
    /// </summary>
    [CreateAssetMenu(fileName = "NewMaterial", menuName = "Unascended/Destructible Material")]
    public sealed class DestructibleMaterial : ScriptableObject
    {
        [Tooltip("Lowest power tier that can affect this material. 1 = every tier affects it.")]
        [Min(1)]
        [SerializeField] private int hardnessTier = 1;

        [Tooltip("If on, nothing can break this material, whatever the tier. Hardness tier is ignored.")]
        [SerializeField] private bool indestructible;

        public int HardnessTier => hardnessTier;
        public bool Indestructible => indestructible;
    }
}
