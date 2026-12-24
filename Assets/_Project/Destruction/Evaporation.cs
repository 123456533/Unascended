namespace Unascended.Destruction
{
    /// <summary>
    /// How much of what a hit breaks dissolves instead of staying as rubble (Step 4 slice 4e). Comes from the spell, so
    /// every spell can differ. The default dissolves nothing. How it looks is up to the spell: the structure only
    /// takes the stone away and says which pieces went (<see cref="DestructibleStructure.Evaporated"/>).
    /// </summary>
    public readonly struct Evaporation
    {
        /// <summary>Share of the directly hit stone that dissolves, from 0 to 1. The nearest pieces go first.</summary>
        public readonly float Share;

        /// <summary>Loose pieces that come this close to the impact count as hit directly, in metres. The nearest one always does.</summary>
        public readonly float Radius;

        public Evaporation(float share, float radius)
        {
            Share = share;
            Radius = radius;
        }
    }
}
