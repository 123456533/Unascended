using System.Diagnostics;
using System.Text;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Tests
{
    /// <summary>
    /// Pins a fingerprint of everything 40 hits leave behind: chunks, corners and faces, to the last bit (Step 3 slice 3f2).
    /// It was taken before the break was made faster, so any change to the pieces shows. If pieces are meant to change,
    /// replace the values and say so in docs/decisions.md.
    /// </summary>
    public class SamePiecesTests
    {
        private static readonly FractureAmounts[] Amounts =
        {
            new FractureAmounts(0.4f, 6, 2), new FractureAmounts(0.8f, 8, 2),
            new FractureAmounts(1.5f, 16, 1), new FractureAmounts(2.5f, 30, 1),
        };

        /// <summary>Hits all around the tower, or many on one side, and writes down everything in the chunk list.</summary>
        private static string Break(int depth, bool oneSide, int hits, out int count, out double milliseconds)
        {
            var slabs = new NativeList<Chunk>(Allocator.Temp);
            var corners = new NativeList<float3>(Allocator.Temp);
            var broken = new NativeList<int>(Allocator.Temp);
            using var live = new LiveChunks();
            TowerBuilder.Build(new TowerShape
            {
                Height = 20f, OuterWidth = 6f, Sides = 12, WallThickness = 1f, Layers = 10,
                SlabsPerSideEvenLayers = 1, SlabsPerSideOddLayers = 2,
            }, slabs, corners);
            for (int i = 0; i < slabs.Length; i++) live.AddSlab(slabs[i], corners.AsArray());

            int[] side = { 37, 38, 50, 51, 52, 53, 73, 74, 75 };
            milliseconds = 0.0;
            for (int n = 0; n < hits; n++)
            {
                int slab = oneSide ? side[n * 4 % side.Length] : n * 37 % slabs.Length, c = slabs[slab].CornerStart;
                float along = 0.05f + n * 0.31f % 0.9f, up = 0.05f + n * 0.17f % 0.9f;
                float3 spot = math.lerp(math.lerp(corners[c], corners[c + 1], along), math.lerp(corners[c + 4], corners[c + 5], along), up);
                int chunk = live.IndexOf(slab) >= 0 ? slab : live.PieceAt(slab, spot);
                long start = Stopwatch.GetTimestamp();
                live.BreakAround(chunk, spot, Amounts[depth - 1], 0.05f, 0.5f, HitSeed.For(777u, n), broken);
                milliseconds += (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            }

            var text = new StringBuilder();
            for (int i = 0; i < live.Count; i++)
                text.Append($"{live[i].Id} {live[i].ParentId} {live[i].Level} {live[i].Anchored} {live[i].PartOfWall}\n");
            foreach (float3 corner in live.Shapes.Corners.AsArray()) text.Append(math.asuint(corner)).Append('\n');
            foreach (ConvexFace f in live.Shapes.Faces.AsArray())
                text.Append($"{f.LoopStart} {f.LoopCount} {math.asuint(f.Normal)} {f.Interior}\n");
            foreach (int loop in live.Shapes.Loops.AsArray()) text.Append(loop).Append(' ');
            count = live.Count;
            slabs.Dispose();
            corners.Dispose();
            broken.Dispose();
            return text.ToString();
        }

        /// <summary>FNV-1a, a simple standard fingerprint.</summary>
        private static ulong Fingerprint(string text)
        {
            ulong hash = 14695981039346656037;
            foreach (char c in text) hash = unchecked((hash ^ c) * 1099511628211);
            return hash;
        }

        [TestCase(1, false, 4838022678594140775ul)]
        [TestCase(1, true, 203096251154613332ul)]
        [TestCase(2, false, 4186754148591279083ul)]
        [TestCase(2, true, 1843328244442347508ul)]
        [TestCase(3, false, 3995477172537871521ul)]
        [TestCase(3, true, 15524202758779776859ul)]
        [TestCase(4, false, 12215406351764868507ul)]
        [TestCase(4, true, 5191530319198894910ul)]
        public void PiecesAreTheSameAsBeforeTheSpeedUp(int depth, bool oneSide, ulong expected)
        {
            ulong found = Fingerprint(Break(depth, oneSide, 40, out int count, out double milliseconds));
            TestContext.WriteLine($"PIN {depth} {oneSide} {found}: {count} chunks, {milliseconds / 40:0.00} ms per hit");
            Assert.AreEqual(expected, found);
        }
    }
}
