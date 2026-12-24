using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// The part of <see cref="FallingTests"/> about large cracks through a whole fallen body (Step 4 slice 4d), on the
    /// chunk list of the real tower's top. Real landings are in the PlayMode tests.
    /// </summary>
    public partial class FallingTests
    {
        private int BodyNumber(Rigidbody body) => tower.Fallen[tower.Fallen.IndexOf(ChunksIn(body)[0].SlabId)].Body;

        private int SplitTop(int number, int parts, uint seed, out int[] brokenIds)
        {
            using var broke = new NativeList<int>(Allocator.Temp);
            int made = tower.Fallen.SplitWide(number, parts, 0.05f, 0.5f, seed, broke);
            brokenIds = broke.AsArray().ToArray();
            return made;
        }

        /// <summary>A box a little bigger than a chunk, so chunks that touch have boxes that overlap.</summary>
        private static Bounds BoxOf(LiveChunks list, int index)
        {
            ConvexPiece info = list.Shapes.Pieces[index];
            var box = new Bounds(list.Shapes.Corners[info.CornerStart], Vector3.zero);
            for (int c = 1; c < info.CornerCount; c++) box.Encapsulate(list.Shapes.Corners[info.CornerStart + c]);
            box.Expand(0.01f);
            return box;
        }

        [Test]
        public void LargeCracksGoThroughSlabsAndNotAlongTheirSeams([Values(1u, 2u, 3u, 4u)] uint seed, [Values(2, 5)] int parts)
        {
            Respawn(seed);
            int number = BodyNumber(Cut(60, out _));
            double volume = FallenVolume();
            float3[] standing = CornersOf(tower.Live);
            int made = SplitTop(number, parts, seed, out int[] brokenIds);
            LiveChunks fallen = tower.Fallen;
            Assert.GreaterOrEqual(made, 2 * brokenIds.Length);
            Assert.AreEqual(volume, FallenVolume(), volume * 1e-5);
            CollectionAssert.AreEqual(standing, CornersOf(tower.Live));

            // Where parts touch each other. Two pieces of one chunk: a new crack through it. Else a seam or an old crack.
            using var holds = new Attachments(0.05f);
            int[] mine = Enumerable.Range(0, fallen.Count).Where(i => fallen[i].Body == number).ToArray();
            double crack = 0.0, seam = 0.0;
            var boxes = mine.ToDictionary(i => i, i => BoxOf(fallen, i));
            for (int a = 0; a < mine.Length; a++)
                for (int b = 0; b < a; b++)
                {
                    LiveChunk x = fallen[mine[a]], y = fallen[mine[b]];
                    if (x.Side == y.Side || !boxes[mine[a]].Intersects(boxes[mine[b]])) continue;
                    double area = holds.TouchingArea(fallen.Shapes, mine[a], mine[b]);
                    if (x.ParentId == y.ParentId && brokenIds.Contains(x.ParentId)) crack += area;
                    else seam += area;
                }

            using var ids = new NativeList<int>(Allocator.Temp);
            using var groups = new NativeList<int2>(Allocator.Temp);
            holds.Update(fallen);
            holds.FindFalling(fallen, ids, groups, number);
            var sizes = new List<double>();
            foreach (int2 g in groups)
            {
                int[] group = Enumerable.Range(g.x, g.y).Select(i => fallen.IndexOf(ids[i])).ToArray();
                Assert.AreEqual(1, group.Select(i => fallen[i].Side).Distinct().Count(), "No group reaches across a crack");
                sizes.Add(group.Sum(i => fallen.VolumeOf(i)));
            }
            sizes = sizes.OrderByDescending(v => v).ToList();
            TestContext.WriteLine($"{brokenIds.Length} of {mine.Length - made + brokenIds.Length} chunks cut into {made}. Crack {crack:0.0} m2, along seams {seam:0.00} m2 " +
                $"({100.0 * seam / (crack + seam):0.0}%). {groups.Length} groups: {string.Join(", ", sizes.Take(8).Select(v => v.ToString("0.0")))} m3");
            Assert.Less(seam, 0.1 * (crack + seam), "Straight slab edges");
            Assert.GreaterOrEqual(sizes.Count(v => v > 8.0), 2, "Large parts");
        }

        [Test]
        public void TheSameSeedGivesTheSameLargeCracks()
        {
            float3[] Run(uint seed)
            {
                Respawn(1u);
                SplitTop(BodyNumber(Cut(60, out _)), 4, seed, out _);
                return CornersOf(tower.Fallen);
            }
            float3[] first = Run(7u);
            CollectionAssert.AreEqual(first, Run(7u));
            CollectionAssert.AreNotEqual(first, Run(8u));
        }
    }
}
