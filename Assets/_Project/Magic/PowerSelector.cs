using System;
using UnityEngine;

namespace Unascended.Magic
{
    /// <summary>
    /// Turns scroll wheel movement into a spell power from 0 up to a cap (magic.md: "the scroll
    /// wheel sets how powerful a cast is"). The cap starts at 1 and can be set above 1.
    /// Plain C#, no Unity objects, so it can be tested directly.
    ///
    /// Power is stored as a whole number of notches, and power = notches / notchesPerUnit.
    /// With a step of 0.05 there are 20 notches from 0 to 1, and notch 5 is exactly 0.25.
    /// Counting whole notches keeps tier boundaries exact instead of drifting by adding
    /// 0.05 again and again.
    ///
    /// A cap limits how high power can go: the lower of the mastery limit and the flux limit
    /// (see PowerLimit). Power starts at 0 and the cap starts at 1.
    /// </summary>
    public sealed class PowerSelector
    {
        /// <summary>How far 1 / step may be from a whole number and still count as one.</summary>
        public const float WholeNumberTolerance = 0.001f;

        /// <summary>
        /// Scroll that comes within this fraction of a full notch counts as a full notch,
        /// so a wheel that reports 0.999 for one click still moves power by one step.
        /// </summary>
        public const float NotchTolerance = 0.01f;

        /// <summary>
        /// Highest cap in notches. Only there so a huge cap cannot overflow the notch count;
        /// at a step of 0.05 it is power 50,000,000, far above anything reachable.
        /// </summary>
        public const int MaxNotches = 1_000_000_000;

        private readonly int notchesPerUnit;
        private readonly float scrollUnitsPerNotch;
        private float scrollRemainder;
        private int notch;
        private int maxNotch;

        /// <param name="powerStepPerNotch">Power change for one scroll notch. Must divide 1 evenly (0.05, 0.1, 0.25...).</param>
        /// <param name="scrollUnitsPerNotch">How much raw scroll input makes one notch (1 with the Input System's default setting).</param>
        public PowerSelector(float powerStepPerNotch, float scrollUnitsPerNotch)
        {
            if (!TryGetNotchesPerUnit(powerStepPerNotch, out notchesPerUnit))
                throw new ArgumentException(
                    $"Power step {powerStepPerNotch} must be above 0, at most 1, and divide 1 evenly.",
                    nameof(powerStepPerNotch));
            if (!(scrollUnitsPerNotch > 0f) || float.IsInfinity(scrollUnitsPerNotch))
                throw new ArgumentException(
                    $"Scroll units per notch {scrollUnitsPerNotch} must be above 0.", nameof(scrollUnitsPerNotch));

            this.scrollUnitsPerNotch = scrollUnitsPerNotch;
            maxNotch = notchesPerUnit;
        }

        /// <summary>Current power, from 0 to Cap.</summary>
        public float Power => (float)notch / notchesPerUnit;

        /// <summary>Highest power currently allowed, rounded down to a whole notch.</summary>
        public float Cap => (float)maxNotch / notchesPerUnit;

        /// <summary>Current power as a notch count (0 to the cap's notch count).</summary>
        public int Notch => notch;

        /// <summary>Notches from power 0 to power 1 (20 for a step of 0.05).</summary>
        public int NotchesPerUnit => notchesPerUnit;

        /// <summary>
        /// True if the step is above 0, at most 1, and 1 / step is a whole number.
        /// Also used by the data validator.
        /// </summary>
        public static bool TryGetNotchesPerUnit(float powerStepPerNotch, out int notches)
        {
            notches = 0;
            // Written as "not (in range)" so that NaN also fails.
            if (!(powerStepPerNotch > 0f && powerStepPerNotch <= 1f))
                return false;
            float exact = 1f / powerStepPerNotch;
            float rounded = Mathf.Round(exact);
            if (Mathf.Abs(exact - rounded) > WholeNumberTolerance)
                return false;
            notches = (int)rounded;
            return true;
        }

        /// <summary>
        /// Adds raw scroll input for this frame (positive = wheel up = more power).
        /// Partial scroll (from a touchpad, for example) is kept until it adds up to a notch.
        /// Returns how many notches power actually moved (0 if it was already at a limit).
        /// NaN or infinite input is a bug and throws.
        /// </summary>
        public int AddScroll(float scrollDelta)
        {
            if (float.IsNaN(scrollDelta) || float.IsInfinity(scrollDelta))
                throw new ArgumentException($"Scroll input {scrollDelta} is not a finite number.", nameof(scrollDelta));
            if (scrollDelta == 0f)
                return 0;

            scrollRemainder += scrollDelta / scrollUnitsPerNotch;
            int sign = scrollRemainder < 0f ? -1 : 1;
            int whole = sign * (int)(Mathf.Abs(scrollRemainder) + NotchTolerance);
            scrollRemainder -= whole;
            return StepNotches(whole);
        }

        /// <summary>Moves power by whole notches, kept between 0 and the cap. Returns how far it actually moved.</summary>
        public int StepNotches(int notches)
        {
            int before = notch;
            // long, so a huge step cannot overflow the int before it is clamped.
            long target = (long)notch + notches;
            notch = (int)Math.Max(0L, Math.Min(maxNotch, target));
            return notch - before;
        }

        /// <summary>
        /// Sets the highest allowed power, rounded down to a whole notch. There is no top limit
        /// (power can go above 1, owner decision 2026-12-21); a cap below 0 counts as 0, and a
        /// cap beyond MaxNotches (including infinity) counts as MaxNotches.
        /// If power is above the new cap, it drops to the cap. NaN throws.
        /// </summary>
        public void SetCap(float cap)
        {
            if (float.IsNaN(cap))
                throw new ArgumentException("Power cap is NaN.", nameof(cap));
            // double, so a huge cap cannot overflow before it is limited.
            double notches = Math.Floor((double)Math.Max(0f, cap) * notchesPerUnit + WholeNumberTolerance);
            maxNotch = (int)Math.Min(MaxNotches, notches);
            if (notch > maxNotch)
                notch = maxNotch;
        }
    }
}
