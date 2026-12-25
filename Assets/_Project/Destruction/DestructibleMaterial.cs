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

        [Tooltip("Two chunks hold on to each other when they touch over at least this area, in square metres.")]
        [Min(0.0001f)]
        [SerializeField] private float leastHoldingArea = 0.05f;

        [Tooltip("Weight in kilograms per cubic metre. Decides how heavy falling chunks are.")]
        [Min(0.001f)]
        [SerializeField] private float density = 2500f;

        [Tooltip("Energy a falling body takes unharmed when it lands, in joules per cubic metre of the body. 50,000 is a drop of about 2 m for stone.")]
        [Min(0.001f)]
        [SerializeField] private float strength = 50000f;

        [Tooltip("Weight a connection between chunks carries before it gives way, in newtons per square metre (N/m2). Below this share of its base a straight wall falls: height x density x 9.81 / this value. 1,230,000 is 40% for the 20 m stone tower; higher holds longer. Can be changed during Play, it counts from the next hit.")]
        [Min(0.001f)]
        [SerializeField] private float loadStrength = 1230000f;

        public int HardnessTier => hardnessTier;
        public bool Indestructible => indestructible;
        public float LeastHoldingArea => leastHoldingArea;
        public float Density => density;

        /// <summary>Energy per cubic metre taken unharmed. For landing, later also penetration. Not for weight: see <see cref="LoadStrength"/>.</summary>
        public float Strength => strength;

        /// <summary>Weight per square metre of contact that a connection carries. See <see cref="LoadCheck"/>.</summary>
        public float LoadStrength => loadStrength;
    }
}
