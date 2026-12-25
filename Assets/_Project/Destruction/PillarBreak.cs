using Unity.Collections;

namespace Unascended.Destruction
{
    /// <summary>What <see cref="PillarBreak.Break"/> did.</summary>
    public struct PillarBreakResult
    {
        /// <summary>Spots that cracked. Never more than the limit.</summary>
        public int Spots;

        /// <summary>Chunks that came loose in one piece: too small to break, or over the limit of spots.</summary>
        public int Whole;

        /// <summary>Pieces made by the cracks. Chunks that came loose whole are not counted.</summary>
        public int Pieces;
    }

    /// <summary>
    /// Load-bearing failure, slice L2: breaks overloaded pillars with the same cracks as a hit
    /// (<see cref="LiveChunks.BreakAround"/>), starting where the weight was too much, in the smaller of the two chunks there. The
    /// cracks run on into the part that falls, so that does not end in straight slab edges, but not into sound wall.
    ///
    /// Everything that was too heavy is let go first, so it falls however little breaks. Pure data, no scene objects.
    /// </summary>
    public static class PillarBreak
    {
        /// <param name="tooHeavy">What cannot be held, from <see cref="LoadCheck.Find"/>.</param>
        /// <param name="pillars">What gives way, from there too.</param>
        /// <param name="spots">Where, from <see cref="LoadCheck.Spots"/>. The first ones go first.</param>
        /// <param name="firstSpot">How many spots this hit has cracked already, so every spot has its own seed.</param>
        /// <param name="mostSpots">Most spots to crack now.</param>
        /// <param name="broken">Gets every chunk that is gone, also those that came loose whole: they have a new number.</param>
        public static PillarBreakResult Break(LiveChunks live, NativeArray<int> tooHeavy, NativeArray<int> pillars,
            NativeArray<OverloadedSpot> spots, in FractureAmounts amounts, float grazeDepth, float smallestToBreak, uint seed,
            int firstSpot, int mostSpots, NativeList<int> broken)
        {
            broken.Clear();
            var result = new PillarBreakResult();
            live.LetGo(tooHeavy);
            var now = new NativeList<int>(16, Allocator.Temp);
            foreach (OverloadedSpot spot in spots)
            {
                if (result.Spots >= mostSpots) break;
                if (live.IndexOf(spot.Chunk) < 0) continue;   // the cracks of a spot before went through it
                int made = live.BreakAround(spot.Chunk, spot.Point, amounts, grazeDepth, smallestToBreak,
                    HitSeed.For(seed, firstSpot + result.Spots), now, pillars);
                if (made == 0) continue;
                result.Spots++;
                result.Pieces += made;
                broken.AddRange(now.AsArray());
            }
            now.Dispose();
            foreach (int id in pillars)
            {
                if (live.IndexOf(id) < 0) continue;
                live.Break(id, 1, seed, loose: true);
                result.Whole++;
                broken.Add(id);
            }
            return result;
        }
    }
}
