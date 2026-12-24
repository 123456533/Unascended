using System;

namespace Unascended.Destruction
{
    /// <summary>
    /// The sums for landing damage (Step 4 slice 4c). Plain numbers, no physics.
    ///
    /// Energy is what the body brings into the surface: half its mass times its speed squared, counting only the speed
    /// straight into the surface. Stone takes a certain energy per cubic metre (<see cref="DestructibleMaterial.Strength"/>)
    /// without harm. Both grow with the volume, so the height a body survives is the same for every size.
    /// The energy above that limit goes into breaking: it pays for the stone within reach of a hit, at the same price per
    /// cubic metre. So a boulder breaks deeper than a small block that falls just as far.
    /// Small rubble is left out (<see cref="StaysWhole"/>), or it would shatter into ever more bodies.
    /// </summary>
    public static class LandingDamage
    {
        /// <summary>Energy in joules of a body meeting something.</summary>
        /// <param name="otherMass">Weight of what it meets, or infinity for ground and anything that lies still.
        /// Something light that moves can only take a little energy out of something heavy.</param>
        /// <param name="speed">Speed toward each other, straight into the surface, in metres per second.</param>
        public static double Energy(double mass, double otherMass, double speed)
        {
            if (!(speed > 0.0) || !(mass > 0.0) || !(otherMass > 0.0)) return 0.0;
            double moving = double.IsInfinity(otherMass) ? mass : mass * otherMass / (mass + otherMass);
            return 0.5 * moving * speed * speed;
        }

        /// <summary>The fastest landing that can never break a material, whatever the size, in metres per second.</summary>
        public static double SafeSpeed(double strength, double density) => Math.Sqrt(2.0 * strength / density);

        /// <summary>True for a body too small to break by landing, however hard (Step 5 slice 5c). Hits do not ask this.</summary>
        /// <param name="volume">Of the whole body, in cubic metres.</param>
        public static bool StaysWhole(double volume, FractureData fracture) => volume < fracture.LandingLeastVolume;

        /// <summary>How strongly a landing breaks a body: 0 up to its limit, above it a depth from 1 to the deepest one.</summary>
        /// <param name="volume">Of the whole body, in cubic metres.</param>
        /// <param name="strength">Joules per cubic metre the material takes unharmed.</param>
        public static int DepthFor(double energy, double volume, double strength, FractureData fracture)
        {
            double left = energy - strength * volume;
            if (!(left > 0.0)) return 0;
            int depth = 1;
            while (depth < fracture.DepthCount && left >= strength * VolumeInReach(fracture.AmountsFor(depth + 1).reach)) depth++;
            return depth;
        }

        /// <summary>
        /// Into how many parts a landing splits a whole body along large cracks (slice 4d): 1 when it does not split. Just
        /// over the limit gives 2, and one more each time the energy grows by the limit again.
        /// </summary>
        public static int PartsFor(double energy, double volume, double strength, FractureData fracture)
        {
            double limit = strength * volume;
            if (!(energy > limit) || volume < fracture.SplitLeastVolume) return 1;
            return (int)Math.Min(fracture.MostSplitParts, 1.0 + Math.Floor(energy / limit));
        }

        /// <summary>Stone within reach of a hit on a flat surface: half a ball.</summary>
        public static double VolumeInReach(double reach) => 2.0 / 3.0 * Math.PI * reach * reach * reach;
    }
}
