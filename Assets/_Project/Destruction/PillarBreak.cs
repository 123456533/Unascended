using Unity.Collections;
using Unity.Mathematics;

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
            int firstPiece = live.NextId;
            var now = new NativeList<int>(16, Allocator.Temp);
            // Chunks that get a spot of their own. The cracks of a spot leave those alone whose turn comes later: a pillar that is
            // only nicked from the side would break into a few big slabs, and the top would stand on them.
            var turns = new NativeList<int>(math.max(1, mostSpots), Allocator.Temp);
            foreach (OverloadedSpot spot in spots)
                if (!spot.Other && turns.Length < mostSpots && !turns.AsArray().Contains(spot.Chunk)) turns.Add(spot.Chunk);
            foreach (OverloadedSpot spot in spots)
            {
                if (result.Spots >= mostSpots) break;
                int turn = turns.AsArray().IndexOf(spot.Chunk);
                if (turn >= 0) turns.RemoveAt(turn);
                if (live.IndexOf(spot.Chunk) < 0) continue;   // broken already
                int made = live.BreakAround(spot.Chunk, spot.Point, amounts, grazeDepth, smallestToBreak,
                    HitSeed.For(seed, firstSpot + result.Spots), now, pillars, turns.AsArray());
                if (made == 0) continue;
                result.Spots++;
                result.Pieces += made;
                foreach (int id in now)
                {
                    if (id < firstPiece) broken.Add(id);
                    else result.Pieces--;   // a piece that these cracks made and broke again
                }
            }
            now.Dispose();
            turns.Dispose();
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
