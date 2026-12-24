using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the list of a structure's current chunks (Step 3 slice 3b) on the baseline tower's 180
    /// slabs: a broken slab is replaced by its pieces, everything else stays exactly as it was, and
    /// chunk numbers are never reused. No scene and no rendering.
    /// </summary>
    public class LiveChunksTests
    {
        private const uint Seed = 1667532479u;

        private NativeList<Chunk> slabs;
        private NativeList<float3> corners;
        private LiveChunks live;

        [SetUp]
        public void SetUp()
        {
            slabs = new NativeList<Chunk>(Allocator.Persistent);
            corners = new NativeList<float3>(Allocator.Persistent);
            TowerBuilder.Build(new TowerShape
            {
                Height = 20f,
                OuterWidth = 6f,
                Sides = 12,
                WallThickness = 1f,
                Layers = 10,
                SlabsPerSideEvenLayers = 1,
                SlabsPerSideOddLayers = 2,
            }, slabs, corners);
            live = new LiveChunks();
            for (int i = 0; i < slabs.Length; i++) live.AddSlab(slabs[i], corners.AsArray());
        }

        [TearDown]
        public void TearDown()
        {
            slabs.Dispose();
            corners.Dispose();
            live.Dispose();
        }

        /// <summary>Everything about one chunk as text, exact to the last bit, so any change shows.</summary>
        private string Describe(int index)
        {
            LiveChunk c = live[index];
            ConvexPieces p = live.Shapes;
            ConvexPiece info = p.Pieces[index];
            var text = new System.Text.StringBuilder($"{c.Id} {c.ParentId} {c.Level} {c.Anchored};");
            for (int i = 0; i < info.CornerCount; i++) text.Append(math.asuint(p.Corners[info.CornerStart + i]));
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = p.Faces[info.FaceStart + f];
                text.Append($"|{math.asuint(face.Normal)} {face.Interior}:");
                for (int k = 0; k < face.LoopCount; k++) text.Append($" {p.Loops[face.LoopStart + k]}");
            }
            return text.ToString();
        }

        [Test]
        public void StartsWithEverySlabWholeAndInOrder()
        {
            Assert.AreEqual(180, live.Count);
            Assert.AreEqual(180, live.NextId);
            for (int i = 0; i < live.Count; i++)
            {
                Assert.AreEqual(i, live[i].Id);
                Assert.AreEqual(i, live.IndexOf(i));
                Assert.AreEqual(Chunk.NoParent, live[i].ParentId);
                Assert.AreEqual(i < 12, live[i].Anchored, $"Slab {i}");
                Assert.IsNull(PieceChecks.Problem(live.Shapes, i), $"Slab {i}");
            }
        }

        [TestCase(0)]     // first in the list
        [TestCase(87)]
        [TestCase(179)]   // last in the list
        public void BrokenSlabIsReplacedByEightPiecesAndNothingElseChanges(int slab)
        {
            var before = new List<string>();
            for (int i = 0; i < live.Count; i++) if (live[i].Id != slab) before.Add(Describe(i));
            double volume = PieceChecks.Volume(live.Shapes, slab);

            Assert.AreEqual(8, live.Break(slab, 8, Seed));

            Assert.AreEqual(187, live.Count);
            Assert.AreEqual(187, live.Shapes.Count);
            Assert.AreEqual(-1, live.IndexOf(slab), "The slab is gone");
            for (int i = 0; i < 179; i++) Assert.AreEqual(before[i], Describe(i), $"Place {i} changed");

            double pieces = 0.0;
            for (int i = 179; i < 187; i++)
            {
                Assert.AreEqual(i + 1, live[i].Id, "New numbers carry on from 180");
                Assert.AreEqual(slab, live[i].ParentId);
                Assert.AreEqual(ChunkLevel.Medium, live[i].Level);
                Assert.IsNull(PieceChecks.Problem(live.Shapes, i), $"Piece {live[i].Id}");
                pieces += PieceChecks.Volume(live.Shapes, i);
            }
            Assert.AreEqual(volume, pieces, volume * 1e-4, "Pieces fill the slab");
        }

        [Test]
        public void PiecesAreExactlyWhatTheFractureMathGives()
        {
            var shape = new ConvexShape(Allocator.Persistent);
            var expected = new ConvexPieces(Allocator.Persistent);
            try
            {
                shape.SetFromSlab(corners.AsArray(), slabs[87].CornerStart);
                VoronoiFracture.Fracture(shape, 8, Seed, ref expected);
                live.Break(87, 8, Seed);
                for (int i = 0; i < 8; i++)
                {
                    ConvexPiece a = expected.Pieces[i], b = live.Shapes.Pieces[179 + i];
                    Assert.AreEqual(a.CornerCount, b.CornerCount);
                    Assert.AreEqual(a.FaceCount, b.FaceCount);
                    for (int c = 0; c < a.CornerCount; c++)
                        Assert.AreEqual(expected.Corners[a.CornerStart + c], live.Shapes.Corners[b.CornerStart + c]);
                }
            }
            finally
            {
                shape.Dispose();
                expected.Dispose();
            }
        }

        [Test]
        public void BreakingEverySlabKeepsNumbersUniqueInOrderAndNeverReused()
        {
            for (int s = 0; s < 180; s++) live.Break(s, 8, HitSeed.For(12345u, s));

            Assert.AreEqual(1440, live.Count);
            Assert.AreEqual(1620, live.NextId);
            for (int i = 0; i < live.Count; i++)
            {
                Assert.AreEqual(180 + i, live[i].Id);
                Assert.AreEqual(i / 8, live[i].ParentId);
                Assert.AreEqual(i, live.IndexOf(180 + i));
                Assert.IsNull(PieceChecks.Problem(live.Shapes, i), $"Piece {180 + i}");
            }
            Assert.AreEqual(321.54, PieceChecks.TotalVolume(live.Shapes), 0.04, "Tower volume is kept");
        }

        [Test]
        public void OnlyPiecesTouchingTheFloorStayAnchored()
        {
            int anchored = 0, loose = 0;
            for (int s = 0; s < 24; s++)   // layer 0 stands on the floor; 12 to 23 are in the layer above
            {
                live.Break(s, 8, HitSeed.For(12345u, s));
                for (int i = live.Count - 8; i < live.Count; i++)
                {
                    ConvexPiece info = live.Shapes.Pieces[i];
                    float lowest = float.MaxValue;
                    for (int c = 0; c < info.CornerCount; c++)
                        lowest = math.min(lowest, live.Shapes.Corners[info.CornerStart + c].y);
                    Assert.AreEqual(lowest < 1e-4f, live[i].Anchored, $"Piece {live[i].Id}, lowest corner {lowest} m");
                    if (live[i].Anchored) anchored++;
                    else if (s < 12) loose++;
                }
            }
            Assert.GreaterOrEqual(anchored, 12, "Every bottom slab keeps a hold on the floor");
            Assert.Greater(loose, 0, "Some pieces of the bottom slabs do not touch the floor");
        }

        [Test]
        public void PieceAtFindsThePieceHoldingAPoint()
        {
            live.Break(87, 8, Seed);
            for (int i = 179; i < 187; i++)
            {
                ConvexPiece info = live.Shapes.Pieces[i];
                float3 centre = float3.zero;
                for (int c = 0; c < info.CornerCount; c++) centre += live.Shapes.Corners[info.CornerStart + c];
                Assert.AreEqual(live[i].Id, live.PieceAt(87, centre / info.CornerCount));
            }
            Assert.AreEqual(-1, live.PieceAt(88, float3.zero), "Slab 88 is whole, so it has no pieces");
        }

        [Test]
        public void BreakingAroundAHitNumbersPiecesSlabBySlabAndKeepsAnchors()
        {
            // Slab 5 stands on the floor. The hit is at its top corner, so slabs beside and above break too.
            var broken = new NativeList<int>(Allocator.Persistent);
            try
            {
                float3 hit = corners[slabs[5].CornerStart + 4];
                int made = live.BreakAround(5, hit, new FractureAmounts(0.8f, 8, 2), 0.05f, float.PositiveInfinity, Seed, broken);

                Assert.Greater(broken.Length, 2);
                Assert.AreEqual(180 - broken.Length + made, live.Count);
                Assert.AreEqual(180 + made, live.NextId);
                int slab = 0;
                for (int i = 0; i < made; i++)
                {
                    int at = live.Count - made + i;
                    LiveChunk piece = live[at];
                    while (slab < broken.Length && piece.ParentId != broken[slab]) slab++;
                    Assert.Less(slab, broken.Length, "Parents are the broken slabs, in that order");
                    Assert.AreEqual(180 + i, piece.Id);
                    Assert.AreEqual(ChunkLevel.Medium, piece.Level);
                    ConvexPiece info = live.Shapes.Pieces[at];
                    float lowest = float.MaxValue;
                    for (int c = 0; c < info.CornerCount; c++)
                        lowest = math.min(lowest, live.Shapes.Corners[info.CornerStart + c].y);
                    Assert.AreEqual(lowest < 1e-4f, piece.Anchored, $"Piece {piece.Id}, lowest corner {lowest} m");
                }
            }
            finally
            {
                broken.Dispose();
            }
        }

        [Test]
        public void PiecesAcrossSeamsBelongToEverySlabTheyComeFrom()
        {
            var broken = new NativeList<int>(Allocator.Persistent);
            var ids = new NativeList<int>(Allocator.Persistent);
            try
            {
                live.BreakAround(5, corners[slabs[5].CornerStart + 4], new FractureAmounts(2.5f, 30, 1), 0.05f, float.PositiveInfinity, Seed, broken);

                var slabsOf = new Dictionary<int, int>();
                var random = new HitRandom(1u);
                int fromElsewhere = 0;
                foreach (int s in broken.AsArray())
                {
                    live.PiecesOf(s, ids);
                    Assert.Greater(ids.Length, 0, $"Slab {s}");
                    foreach (int id in ids.AsArray())
                    {
                        slabsOf[id] = slabsOf.TryGetValue(id, out int n) ? n + 1 : 1;
                        int parent = live[live.IndexOf(id)].ParentId;
                        Assert.LessOrEqual(parent, s, "The parent is the lowest slab");
                        if (parent != s) fromElsewhere++;
                    }

                    // Whatever spot of the broken slab is hit, the piece found there really holds it.
                    int c = slabs[s].CornerStart;
                    for (int n = 0; n < 50; n++)
                    {
                        float a = (float)random.NextDouble(), b = (float)random.NextDouble();
                        float3 spot = math.lerp(math.lerp(corners[c], corners[c + 1], a), math.lerp(corners[c + 4], corners[c + 5], a), b);
                        int piece = live.PieceAt(s, spot);
                        Assert.Less(SpreadFracture.Outside(live.Shapes, live.IndexOf(piece), spot), 1e-5, $"Slab {s} at {spot}");
                    }
                }
                Assert.Greater(fromElsewhere, 0, "Some pieces cross a seam");
                Assert.AreEqual(live.Count - (180 - broken.Length), slabsOf.Count, "Every piece belongs to a slab");
            }
            finally
            {
                broken.Dispose();
                ids.Dispose();
            }
        }

        [Test]
        public void BadInputThrowsAndChangesNothing()
        {
            Assert.Throws<ArgumentException>(() => live.Break(180, 8, Seed), "Number not used yet");
            Assert.Throws<ArgumentException>(() => live.Break(-1, 8, Seed));
            Assert.Throws<ArgumentOutOfRangeException>(() => live.Break(87, 0, Seed));
            Assert.Throws<ArgumentException>(() => live.AddSlab(slabs[0], corners.AsArray()), "Out of order");
            Assert.AreEqual(180, live.Count);
            Assert.AreEqual(180, live.NextId);

            live.Break(87, 8, Seed);
            Assert.Throws<ArgumentException>(() => live.Break(87, 8, Seed), "Already broken");
            Assert.AreEqual(187, live.Count);
        }
    }
}
