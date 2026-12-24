using System;
using System.Collections.Generic;

namespace Unascended.Destruction
{
    /// <summary>One body the cap can remove: something that fell, or that is about to become a body.</summary>
    public readonly struct CapCandidate
    {
        /// <summary>Its number (<see cref="LiveChunk.Body"/>). Numbers only go up, so the lowest is the oldest.</summary>
        public readonly int Number;

        /// <summary>Cubic metres.</summary>
        public readonly double Volume;

        /// <summary>True when the latest break made it and it has no body yet.</summary>
        public readonly bool IsNew;

        public CapCandidate(int number, double volume, bool isNew)
        {
            Number = number;
            Volume = volume;
            IsNew = isNew;
        }
    }

    /// <summary>
    /// Decides which debris goes when there would be more bodies than the cap (Step 5 slice 5b). In this order:
    /// old bodies, the oldest first; new pieces, the smallest first; and big bodies last, old before new.
    /// So new pieces only go when removing every small old body is not enough. Pure sums, no scene objects.
    /// </summary>
    public static class DebrisCap
    {
        /// <param name="candidates">Everything there would be. Gets sorted.</param>
        /// <param name="most">The cap.</param>
        /// <param name="bigVolume">Bodies of at least this many cubic metres go last.</param>
        /// <param name="remove">Gets the numbers of the bodies to remove, empty when all fit.</param>
        public static void Choose(List<CapCandidate> candidates, int most, double bigVolume, List<int> remove)
        {
            if (most < 0) throw new ArgumentOutOfRangeException(nameof(most), most, "Must not be below 0.");
            remove.Clear();
            int tooMany = candidates.Count - most;
            if (tooMany <= 0) return;
            candidates.Sort((a, b) =>
            {
                int turnA = Turn(a, bigVolume), turnB = Turn(b, bigVolume);
                if (turnA != turnB) return turnA.CompareTo(turnB);
                if (a.IsNew && a.Volume != b.Volume) return a.Volume.CompareTo(b.Volume);
                return a.Number.CompareTo(b.Number);
            });
            for (int i = 0; i < tooMany; i++) remove.Add(candidates[i].Number);
        }

        private static int Turn(in CapCandidate c, double bigVolume) => (c.Volume >= bigVolume ? 2 : 0) + (c.IsNew ? 1 : 0);
    }
}
