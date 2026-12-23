namespace Unascended.Destruction
{
    /// <summary>
    /// Works out a hit's random seed from the save's seed and the hit's number (Step 2 slice 4b).
    /// Our own whole-number arithmetic only: no Unity or .NET random or hash function (those may
    /// change between versions), no decimals, no time. So the same two inputs give the same seed on
    /// every computer. Do not change this formula: HitSeedTests pins exact values.
    /// </summary>
    public static class HitSeed
    {
        /// <summary>
        /// The seed for one hit. Within one save, two different hit numbers never share a seed,
        /// because every step here is reversible. A seed can be 0 (for one hit number in 4 billion).
        /// </summary>
        public static uint For(uint saveSeed, int hitNumber)
        {
            unchecked
            {
                return Mix(Mix(saveSeed) + (uint)hitNumber * 0x9E3779B9u);
            }
        }

        /// <summary>Scrambles the bits of a whole number (the published MurmurHash3 finishing step).</summary>
        public static uint Mix(uint x)
        {
            unchecked
            {
                x ^= x >> 16;
                x *= 0x85EBCA6Bu;
                x ^= x >> 13;
                x *= 0xC2B2AE35u;
                x ^= x >> 16;
                return x;
            }
        }
    }
}
