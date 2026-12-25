using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// The save format's versions (Step 6 slice 6d): one sample file per version that must always load, upgrades step by step, and
    /// refusing newer files. No older version than 1 was ever fixed, so the made-up old formats here are versions -1 and 0.
    /// </summary>
    public class SaveUpgradeTests
    {
        public const string SampleFolder = "Assets/_Project/Tests/EditMode/SampleSaves";

        // --- Made-up version 0: other names for the counters, and no attachments' areas.
        [Serializable]
        private sealed class ChunkV0
        {
            public int id;
            public float[] corners, normals;
            public int[] faceSizes, loops, holds;
        }

        [Serializable]
        private sealed class SaveV0
        {
            public int version;
            public string tower;
            public uint seed;
            public int hits;
            public ChunkV0[] chunks;
        }

        // --- Made-up version -1: no hit counter.
        [Serializable]
        private sealed class SaveBeforeV0
        {
            public int version;
            public string tower;
            public uint seed;
            public ChunkV0[] chunks;
        }

        private static string ToV0(string json)
        {
            var old = JsonUtility.FromJson<SaveBeforeV0>(json);
            return JsonUtility.ToJson(new SaveV0 { version = 0, tower = old.tower, seed = old.seed, hits = 3, chunks = old.chunks });
        }

        private static string ToV1(string json)
        {
            var old = JsonUtility.FromJson<SaveV0>(json);
            return JsonUtility.ToJson(new StructureSnapshot
            {
                version = 1, structure = old.tower, saveSeed = old.seed, nextHit = old.hits, nextChunk = old.chunks.Max(c => c.id) + 1,
                chunks = old.chunks.Select(c => new SavedChunk
                {
                    id = c.id, parent = -1, corners = c.corners, normals = c.normals, faceSizes = c.faceSizes, loops = c.loops,
                    broken = new int[c.faceSizes.Length], holds = c.holds, areas = c.holds.Select(_ => 1f).ToArray(),
                }).ToArray(),
            });
        }

        private static readonly Dictionary<int, Func<string, string>> MadeUpSteps =
            new Dictionary<int, Func<string, string>> { [-1] = ToV0, [0] = ToV1 };

        private static ChunkV0 OldChunk(int id) => new ChunkV0
        {
            id = id, corners = new[] { 0f, id, 0f, 1f, id, 0f, 0f, id + 1f, 0f, 0f, id, 1f / 3f }, faceSizes = new[] { 3, 3, 3, 3 },
            normals = new[] { 0f, 0f, -1f, 0f, -1f, 0f, -1f, 0f, 0f, 0.6f, 0f, 0.8f }, loops = new[] { 0, 1, 2, 0, 3, 1, 0, 2, 3, 1, 3, 2 },
            holds = id == 4 ? new int[0] : new[] { 4 },
        };

        // A real file ends with "]}": Sign writes that itself, together with the checksum.
        private static string File(object save) => StructureSnapshot.Sign(JsonUtility.ToJson(save).Replace("}]}", "}"));

        private static void AssertUpgraded(StructureSnapshot snapshot, int hits)
        {
            Assert.AreEqual((StructureSnapshot.CurrentVersion, "Old tower", 9u, hits, 7),
                (snapshot.version, snapshot.structure, snapshot.saveSeed, snapshot.nextHit, snapshot.nextChunk));
            CollectionAssert.AreEqual(new[] { 4, 6 }, snapshot.chunks.Select(c => c.id));
            CollectionAssert.AreEqual(OldChunk(6).corners, snapshot.chunks[1].corners);
            CollectionAssert.AreEqual(new[] { 1f }, snapshot.chunks[1].areas);
            using var live = new LiveChunks();
            using var holds = new Attachments(0.05f);
            snapshot.CopyTo(live, holds);
            Assert.AreEqual((2, 7, 1), (live.Count, live.NextId, holds.All.Length));
        }

        [Test]
        public void AMadeUpOlderFileIsUpgraded()
        {
            string file = File(new SaveV0 { version = 0, tower = "Old tower", seed = 9u, hits = 12, chunks = new[] { OldChunk(4), OldChunk(6) } });
            AssertUpgraded(StructureSnapshot.FromJson(file, MadeUpSteps), 12);
        }

        [Test]
        public void AnEvenOlderFileGoesThroughBothSteps()
        {
            string file = File(new SaveBeforeV0 { version = -1, tower = "Old tower", seed = 9u, chunks = new[] { OldChunk(4), OldChunk(6) } });
            AssertUpgraded(StructureSnapshot.FromJson(file, MadeUpSteps), 3);
        }

        [Test]
        public void ADamagedOlderFileIsRefusedBeforeUpgrading()
        {
            string file = File(new SaveV0 { version = 0, tower = "Old tower", seed = 9u, hits = 12, chunks = new[] { OldChunk(4) } });
            var steps = new Dictionary<int, Func<string, string>> { [0] = _ => throw new InvalidOperationException("Not reached") };
            StringAssert.Contains("checksum", Assert.Throws<FormatException>(
                () => StructureSnapshot.FromJson(file.Replace("\"hits\":12", "\"hits\":13"), steps)).Message);
        }

        [Test]
        public void AVersionWithoutAStepOrAStepThatDoesNotGoOneUpIsRefused()
        {
            string file = File(new SaveV0 { version = 0, tower = "Old tower", seed = 9u, hits = 12, chunks = new[] { OldChunk(4) } });
            StringAssert.Contains("version 0", Assert.Throws<FormatException>(() => StructureSnapshot.FromJson(file)).Message);
            Assert.Throws<FormatException>(
                () => StructureSnapshot.FromJson(file, new Dictionary<int, Func<string, string>> { [0] = json => json }));
        }

        [Test]
        public void AFileFromANewerGameIsRefused()
        {
            // With contents this game knows nothing about.
            string file = StructureSnapshot.Sign($"{{\"version\":{StructureSnapshot.CurrentVersion + 1},\"towers\":[{{\"name\":\"x\"}}],\"chunks\":[");
            Assert.Throws<NewerSaveException>(() => StructureSnapshot.FromJson(file));

            string path = Path.Combine(Application.temporaryCachePath, "SaveUpgradeTests.json");
            try
            {
                System.IO.File.WriteAllText(path, file);
                Assert.AreEqual(SaveProblem.TooNew, SaveFile.TryRead(path, "x", out StructureSnapshot snapshot, out string detail));
                Assert.IsNull(snapshot);
                StringAssert.Contains($"version {StructureSnapshot.CurrentVersion + 1}", detail);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        /// <summary>Fails when the version is raised without an upgrade step or without a sample file.</summary>
        [Test]
        public void EveryVersionHasASampleAndAnUpgrade()
        {
            for (int version = 1; version <= StructureSnapshot.CurrentVersion; version++)
            {
                string path = $"{SampleFolder}/save-v{version}.json";
                Assert.IsTrue(System.IO.File.Exists(path), path);
                if (version < StructureSnapshot.CurrentVersion) Assert.IsTrue(SaveUpgrades.Steps.ContainsKey(version), $"No step from version {version}");
                Assert.AreEqual(SaveProblem.None, SaveFile.TryRead(path, "BaselineTower", out _, out string detail), $"{path}: {detail}");
            }
        }

        /// <summary>
        /// A real save from when version 1 was fixed. If this fails, the game can no longer read players' saves: fix the
        /// code, never the sample or the numbers here.
        /// </summary>
        [Test]
        public void TheVersion1SampleAlwaysLoads()
        {
            string text = System.IO.File.ReadAllText($"{SampleFolder}/save-v1.json");
            StructureSnapshot snapshot = StructureSnapshot.FromJson(text);
            using var live = new LiveChunks();
            using var holds = new Attachments(0.05f);
            snapshot.CopyTo(live, holds);
            double sum = 0;
            foreach (float3 corner in live.Shapes.Corners) sum += math.csum((double3)corner);
            LiveChunk[] chunks = Enumerable.Range(0, live.Count).Select(i => live[i]).ToArray();
            Assert.AreEqual((12345u, 5, 282), (snapshot.saveSeed, snapshot.nextHit, live.NextId), "Counters");
            Assert.AreEqual((208, 465, 1884), (live.Count, holds.All.Length, live.Shapes.Corners.Length), "Chunks, attachments, corners");
            Assert.AreEqual((45, 12, 45), (chunks.Count(c => c.PartOfWall), chunks.Count(c => c.Anchored),
                chunks.Count(c => c.Level != ChunkLevel.Slab)), "Part of wall, on the floor, broken pieces");
            Assert.AreEqual(20374.655646849424, sum, 1e-6, "Sum of all corner coordinates");
            if (StructureSnapshot.CurrentVersion == 1)
                Assert.AreEqual(text, snapshot.ToJson(), "The game writes another format now: that needs a new version, see SaveUpgrades");
        }
    }
}
