namespace Unascended.Destruction
{
    /// <summary>
    /// A stream of random-looking numbers that starts from a hit's seed (Step 3 slice 3a). The same
    /// seed always gives the same stream, on every computer: it uses only our own whole-number
    /// arithmetic (<see cref="HitSeed.Mix"/>), not Unity's or .NET's random generators.
    /// Every seed works, including 0 (Unity.Mathematics.Random refuses 0).
    /// Do not change the formula: HitRandomTests pins exact values.
    /// </summary>
    public struct HitRandom
    {
        private uint state;

        public HitRandom(uint seed) => state = HitSeed.Mix(seed);

        /// <summary>The next whole number, anywhere from 0 to 4,294,967,295.</summary>
        public uint NextUInt()
        {
            unchecked
            {
                state += 0x9E3779B9u;
                return HitSeed.Mix(state);
            }
        }

        /// <summary>The next number from 0 up to, but never reaching, 1.</summary>
        public double NextDouble() => NextUInt() * (1.0 / 4294967296.0);
    }
}
