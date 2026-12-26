using Unity.Profiling;

namespace Unascended.Destruction
{
    /// <summary>
    /// Names for the parts of a break in the Profiler (Step 3 slice 3f2), so it shows which part is slow.
    /// They cost almost nothing. tools/measure-breaks.ps1 reads them too.
    /// </summary>
    public static class BreakMarkers
    {
        public const string Prefix = "Break.";

        public static readonly ProfilerMarker Reach = new ProfilerMarker(Prefix + "1 Reach");
        public static readonly ProfilerMarker Scatter = new ProfilerMarker(Prefix + "2 Scatter");
        public static readonly ProfilerMarker Cut = new ProfilerMarker(Prefix + "3 Cut");
        public static readonly ProfilerMarker Turn = new ProfilerMarker(Prefix + "4 Turn");
        public static readonly ProfilerMarker CutAgain = new ProfilerMarker(Prefix + "5 CutAgain");
        public static readonly ProfilerMarker Join = new ProfilerMarker(Prefix + "6 Join");
        public static readonly ProfilerMarker List = new ProfilerMarker(Prefix + "7 List");
        public static readonly ProfilerMarker Objects = new ProfilerMarker(Prefix + "8 Objects");
        public static readonly ProfilerMarker Fall = new ProfilerMarker(Prefix + "9 Fall");
        public static readonly ProfilerMarker LetGo = new ProfilerMarker(Prefix + "10 LetGo");

        // Step 4 slice 4f. Shove is also part of LetGo.
        public static readonly ProfilerMarker Evaporate = new ProfilerMarker(Prefix + "11 Evaporate");
        public static readonly ProfilerMarker Wide = new ProfilerMarker(Prefix + "12 Wide cracks");
        public static readonly ProfilerMarker Shove = new ProfilerMarker(Prefix + "13 Shove");
        public static readonly ProfilerMarker Tend = new ProfilerMarker(Prefix + "14 Tend");
        public static readonly ProfilerMarker Particles = new ProfilerMarker(Prefix + "15 Particles");

        // Step 5 slice 5b. Part of LetGo.
        public static readonly ProfilerMarker MakeRoom = new ProfilerMarker(Prefix + "16 MakeRoom");

        // Load-bearing failure, slice L1. Only working out what is too heavy; what falls then is part of Fall.
        public static readonly ProfilerMarker Load = new ProfilerMarker(Prefix + "17 Load");

        // Slice L2. All cracks of the pillars that give way. Parts 1 to 7 count inside it too.
        public static readonly ProfilerMarker Pillars = new ProfilerMarker(Prefix + "18 Pillars");

        // Slice L3. Only working out what tips over; letting it go is part of Fall.
        public static readonly ProfilerMarker Balance = new ProfilerMarker(Prefix + "19 Balance");

        // Draw-call slice D3. Not part of a break: done in a frame without one.
        public static readonly ProfilerMarker Merge = new ProfilerMarker(Prefix + "20 Merge");

        // Slice D4, for what stands. Switching back to single chunks is part of a break, and counts inside its other parts too.
        public static readonly ProfilerMarker MergeSection = new ProfilerMarker(Prefix + "21 Merge section");
        public static readonly ProfilerMarker SwitchBack = new ProfilerMarker(Prefix + "22 Switch back");
    }
}
