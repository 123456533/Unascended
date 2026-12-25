using System;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks that the chunk list survives being written to JSON and read back (Step 6 slice 6a): same chunks and shapes, every
    /// number exactly equal. Only the list and text, no scene and no file.
    /// </summary>
    public class StructureSnapshotTests
    {
        private LiveChunks live, loaded;
        private Attachments holds, loadedHolds;

        [SetUp]
        public void SetUp()
        {
            var tower = AssetDatabase.LoadAssetAtPath<TowerData>("Assets/_Project/Data/Towers/BaselineTower.asset");
            using var slabs = new NativeList<Chunk>(Allocator.Temp);
            using var corners = new NativeList<float3>(Allocator.Temp);
            TowerBuilder.Build(TowerShape.FromData(tower), slabs, corners);
            live = new LiveChunks();
            for (int i = 0; i < slabs.Length; i++) live.AddSlab(slabs[i], corners.AsArray());
            loaded = new LiveChunks();
            holds = new Attachments(0.05f);
            loadedHolds = new Attachments(0.05f);
        }

        private StructureSnapshot Take() => StructureSnapshot.Take(live, holds, "Test tower", 12345u, 7);

        [TearDown]
        public void TearDown()
        {
            live.Dispose();
            loaded.Dispose();
            holds.Dispose();
            loadedHolds.Dispose();
        }

        private string SaveAndLoad()
        {
            string json = Take().ToJson();
            StructureSnapshot.FromJson(json).CopyTo(loaded, loadedHolds);
            return json;
        }

        /// <summary>Compares two lists exactly, without any tolerance. Also used by the scene tests.</summary>
        public static void AssertSame(LiveChunks expected, LiveChunks actual)
        {
            Assert.AreEqual(expected.Count, actual.Count, "Number of chunks");
            Assert.AreEqual(expected.NextId, actual.NextId, "Next chunk number");
            ConvexPieces a = expected.Shapes, b = actual.Shapes;
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.AreEqual(expected[i], actual[i], $"Number and marks of chunk {expected[i].Id}");
                ConvexPiece p = a.Pieces[i], q = b.Pieces[i];
                Assert.AreEqual(p.CornerCount, q.CornerCount);
                Assert.AreEqual(p.FaceCount, q.FaceCount);
                for (int c = 0; c < p.CornerCount; c++)
                    Assert.AreEqual(a.Corners[p.CornerStart + c], b.Corners[q.CornerStart + c], $"Corner {c} of chunk {expected[i].Id}");
                for (int f = 0; f < p.FaceCount; f++)
                {
                    ConvexFace face = a.Faces[p.FaceStart + f], other = b.Faces[q.FaceStart + f];
                    Assert.AreEqual(face.Normal, other.Normal, $"Direction of face {f} of chunk {expected[i].Id}");
                    Assert.AreEqual(face.Interior, other.Interior);
                    Assert.AreEqual(face.LoopCount, other.LoopCount);
                    for (int k = 0; k < face.LoopCount; k++) Assert.AreEqual(a.Loops[face.LoopStart + k], b.Loops[other.LoopStart + k]);
                }
            }
        }

        /// <summary>The same attachments in the same order, with exactly the same areas.</summary>
        public static void AssertSame(Attachments expected, Attachments actual)
        {
            string[] Text(Attachments a) => a.All.ToArray().Select(x => $"{x.A}-{x.B}: {math.asuint(x.Area)}").ToArray();
            CollectionAssert.AreEqual(Text(expected), Text(actual), "Attachments");
        }

        [Test]
        public void AnUntouchedTowerComesBackTheSame()
        {
            string json = SaveAndLoad();
            Assert.AreEqual(180, loaded.Count);
            AssertSame(live, loaded);
            Assert.Greater(holds.All.Length, 180);
            AssertSame(holds, loadedHolds);
            Debug.Log($"Untouched tower: {json.Length / 1024f:0.0} KB of JSON");
        }

        [Test]
        public void BrokenChunksComeBackTheSame()
        {
            foreach (int slab in new[] { 3, 50, 87, 88, 179 }) live.Break(slab, 40, 1667532479u + (uint)slab);
            live.Break(live[live.Count - 1].Id, 8, 5u);
            string json = SaveAndLoad();
            AssertSame(live, loaded);
            AssertSame(holds, loadedHolds);
            Assert.AreEqual(json, StructureSnapshot.Take(loaded, loadedHolds, "Test tower", 12345u, 7).ToJson(), "Saved again");
        }

        [Test]
        public void AttachmentsComeFromTheFileAndNotFromTheShapes()
        {
            StructureSnapshot snapshot = StructureSnapshot.FromJson(Take().ToJson());
            foreach (SavedChunk chunk in snapshot.chunks) chunk.holds = Array.Empty<int>();
            snapshot.chunks[40].holds = new[] { 3 };   // these do not even touch
            snapshot.chunks[40].areas = new[] { 9f };
            snapshot.CopyTo(loaded, loadedHolds);
            loadedHolds.Update(loaded);   // what the next hit does
            Assert.AreEqual(1, loadedHolds.All.Length);
            Assert.AreEqual((3, 40, 9f), (loadedHolds.All[0].A, loadedHolds.All[0].B, loadedHolds.All[0].Area));
        }

        [Test]
        public void AttachmentsToMissingChunksAreRefused()
        {
            StructureSnapshot snapshot = StructureSnapshot.FromJson(Take().ToJson());
            snapshot.chunks[40].holds[0] = 999;
            Assert.Throws<ArgumentException>(() => snapshot.CopyTo(loaded, loadedHolds));
        }

        [Test]
        public void TheCountersComeBack()
        {
            StructureSnapshot snapshot = StructureSnapshot.Take(live, holds, "Test tower", uint.MaxValue, 123456);
            snapshot = StructureSnapshot.FromJson(snapshot.ToJson());
            Assert.AreEqual(uint.MaxValue, snapshot.saveSeed);
            Assert.AreEqual(123456, snapshot.nextHit);
            Assert.AreEqual(180, snapshot.nextChunk);
        }

        [Test]
        public void AFileFromBeforeSlice6bIsRefused()
        {
            Assert.Throws<FormatException>(() =>
                StructureSnapshot.FromJson("{\"version\":1,\"structure\":\"BaselineTower\",\"nextChunk\":630,\"chunks\":[\n]}"));
        }

        [Test]
        public void AwkwardNumbersSurviveTheText()
        {
            float[] numbers = { 0f, 0.1f, 1f / 3f, 1e-30f, float.Epsilon, float.MaxValue, 16777217f, -2.9999998f };
            var snapshot = new StructureSnapshot
            {
                version = StructureSnapshot.CurrentVersion, structure = "Name with \"quotes\"", nextChunk = 1, saveSeed = 1u,
                chunks = new[] { new SavedChunk { corners = numbers, normals = numbers, faceSizes = new int[0], broken = new int[0], loops = new int[0] } },
            };
            StructureSnapshot back = StructureSnapshot.FromJson(snapshot.ToJson());
            Assert.AreEqual(snapshot.structure, back.structure);
            for (int i = 0; i < numbers.Length; i++)
                Assert.AreEqual(math.asuint(numbers[i]), math.asuint(back.chunks[0].corners[i]), $"{numbers[i]:R}");
        }

        [Test]
        public void EveryChunkHasItsOwnLine()
        {
            string json = Take().ToJson();
            string[] lines = json.Split('\n');
            StringAssert.StartsWith("{\"version\":1,\"structure\":\"Test tower\",\"nextChunk\":180,\"saveSeed\":12345,\"nextHit\":7,\"chunks\":[", lines[0]);
            StringAssert.StartsWith("{\"id\":0,", lines[1]);
            StringAssert.StartsWith("{\"id\":179,", lines[180]);
        }

        [Test]
        public void ASaveOfAnotherVersionIsRefused()
        {
            StructureSnapshot snapshot = Take();
            snapshot.version++;
            Assert.Throws<FormatException>(() => StructureSnapshot.FromJson(snapshot.ToJson()));
        }

        [Test]
        public void OnlyAnEmptyListCanBeFilled()
        {
            StructureSnapshot snapshot = Take();
            Assert.Throws<ArgumentException>(() => snapshot.CopyTo(live, holds));
        }
    }
}
