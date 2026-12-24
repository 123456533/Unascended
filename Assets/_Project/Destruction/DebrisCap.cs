using System;
using System.Collections.Generic;

namespace Unascended.Destruction
{
    /// <summary>One body the cap can remove: something that fell, or that is about to become a body.</summary>
    public readonly struct CapCandidate
    {
        /// <summary>Its number (<see cref="LiveChunk.Body"/>).</summary>
        public readonly int Number;

        /// <summary>Its size: kilograms, or anything else that grows with it.</summary>
        public readonly float Size;

        public CapCandidate(int number, float size)
        {
            Number = number;
            Size = size;
        }
    }

    /// <summary>
    /// Decides which debris goes when there would be more bodies than the cap (Step 5 slice 5b): the smallest first, so
    /// big parts go last. Age does not count (owner decision 2026-12-24). Pure sums, no scene objects.
    /// </summary>
    public static class DebrisCap
    {
        /// <param name="candidates">Everything there would be. Gets sorted.</param>
        /// <param name="most">The cap.</param>
        /// <param name="remove">Gets the numbers of the bodies to remove, empty when all fit.</param>
        public static void Choose(List<CapCandidate> candidates, int most, List<int> remove)
        {
            if (most < 0) throw new ArgumentOutOfRangeException(nameof(most), most, "Must not be below 0.");
            remove.Clear();
            int tooMany = candidates.Count - most;
            if (tooMany <= 0) return;
            // The number only settles ties, so the result is always the same.
            candidates.Sort((a, b) => a.Size != b.Size ? a.Size.CompareTo(b.Size) : a.Number.CompareTo(b.Number));
            for (int i = 0; i < tooMany; i++) remove.Add(candidates[i].Number);
        }
    }
}
