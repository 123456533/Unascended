using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// The save file's safety (Step 6 slice 6d): the save before is kept as a backup, and every kind of damage gives a reason
    /// instead of an exception. SaveLoadTests (PlayMode) checks that the tower stays. Uses its own folder.
    /// </summary>
    public class SaveFileTests
    {
        private const string Tower = "Test tower";
        private string folder, path, backup;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Application.temporaryCachePath, "SaveFileTests");
            path = Path.Combine(folder, "test.json");
            backup = SaveFile.BackupPathFor(path);
            TearDown();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        /// <summary>Two tetrahedra (the simplest solid: 4 corners, 4 faces) that hold on to each other. The hit number tells saves apart.</summary>
        private static StructureSnapshot Snapshot(int nextHit = 7)
        {
            SavedChunk Chunk(int id) => new SavedChunk
            {
                id = id, parent = -1, level = 0, floor = id == 0,
                corners = new[] { 0f, id, 0f, 1f, id, 0f, 0f, id + 1f, 0f, 0f, id, 1f / 3f },
                faceSizes = new[] { 3, 3, 3, 3 }, broken = new int[4], loops = new[] { 0, 1, 2, 0, 3, 1, 0, 2, 3, 1, 3, 2 },
                normals = new[] { 0f, 0f, -1f, 0f, -1f, 0f, -1f, 0f, 0f, 0.6f, 0f, 0.8f },
                holds = id == 0 ? new int[0] : new[] { 0 }, areas = id == 0 ? new float[0] : new[] { 0.5f },
            };
            return new StructureSnapshot
            {
                version = StructureSnapshot.CurrentVersion, structure = Tower, nextChunk = 2, saveSeed = 5u, nextHit = nextHit,
                chunks = new[] { Chunk(0), Chunk(1) },
            };
        }

        private int HitIn(string file)
        {
            Assert.AreEqual(SaveProblem.None, SaveFile.TryRead(file, Tower, out StructureSnapshot snapshot, out string detail), detail);
            Assert.IsNull(detail);
            return snapshot.nextHit;
        }

        private void AssertRefused(SaveProblem expected, string because)
        {
            Assert.AreEqual(expected, SaveFile.TryRead(path, Tower, out StructureSnapshot snapshot, out string detail), because);
            Assert.IsNull(snapshot);
            if (expected == SaveProblem.Damaged) Assert.IsNotEmpty(detail);
        }

        [Test]
        public void TheSaveBeforeBecomesTheBackup()
        {
            long bytes = SaveFile.Write(path, Snapshot(1));
            Assert.AreEqual(new FileInfo(path).Length, bytes);
            Assert.IsFalse(File.Exists(backup), "There was nothing before");
            SaveFile.Write(path, Snapshot(2));
            Assert.AreEqual((2, 1), (HitIn(path), HitIn(backup)));
            SaveFile.Write(path, Snapshot(3));
            Assert.AreEqual((3, 2), (HitIn(path), HitIn(backup)));
            Assert.AreEqual(2, Directory.GetFiles(folder).Length, "The temporary file is gone");
        }

        [Test]
        public void ADamagedSaveNeverReplacesTheGoodBackup()
        {
            SaveFile.Write(path, Snapshot(1));
            SaveFile.Write(path, Snapshot(2));
            string text = File.ReadAllText(path);
            File.WriteAllText(path, text.Substring(0, text.Length / 2));
            SaveFile.Write(path, Snapshot(3));
            Assert.AreEqual((3, 1), (HitIn(path), HitIn(backup)));
        }

        [Test]
        public void ATemporaryFileLeftByACrashDoesNotMatter()
        {
            SaveFile.Write(path, Snapshot(1));
            File.WriteAllText(SaveFile.NewPathFor(path), "{\"version\":1,\"str");
            Assert.AreEqual(1, HitIn(path));
            SaveFile.Write(path, Snapshot(2));
            Assert.AreEqual((2, 1), (HitIn(path), HitIn(backup)));
        }

        [Test]
        public void WhenSavingFailsTheOldFilesStay()
        {
            SaveFile.Write(path, Snapshot(1));
            SaveFile.Write(path, Snapshot(2));
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))   // open in another program
                Assert.Catch<Exception>(() => SaveFile.Write(path, Snapshot(3)));
            Assert.AreEqual((2, 1), (HitIn(path), HitIn(backup)));
            Assert.AreEqual(2, Directory.GetFiles(folder).Length, "The temporary file is gone");
        }

        [Test]
        public void AMissingFileOrFolderIsMissing()
        {
            AssertRefused(SaveProblem.Missing, "No folder");
            Directory.CreateDirectory(folder);
            AssertRefused(SaveProblem.Missing, "No file");
        }

        [Test]
        public void AFileAnotherProgramHoldsCannotBeOpened()
        {
            SaveFile.Write(path, Snapshot());
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                AssertRefused(SaveProblem.CannotOpen, "Locked");
            HitIn(path);
        }

        [Test]
        public void AFileCutOffAnywhereIsDamaged()
        {
            string good = Snapshot().ToJson();
            Directory.CreateDirectory(folder);
            for (int length = 0; length < good.Length; length++)
                Assert.IsFalse(StructureSnapshot.IsWhole(good.Substring(0, length)), $"{length} of {good.Length} characters");
            foreach (int length in new[] { 0, 1, good.Length / 2, good.Length - 1 })
            {
                File.WriteAllText(path, good.Substring(0, length));
                AssertRefused(SaveProblem.Damaged, $"{length} characters");
            }
        }

        [Test]
        public void AnyChangedCharacterIsDamage()
        {
            string good = Snapshot().ToJson();
            Assert.IsTrue(StructureSnapshot.IsWhole(good));
            for (int i = 0; i < good.Length; i++)
            {
                char other = good[i] == '1' ? '2' : '1';
                Assert.IsFalse(StructureSnapshot.IsWhole(good.Substring(0, i) + other + good.Substring(i + 1)), $"Character {i}, '{good[i]}'");
            }
        }

        [Test]
        public void AlteredValuesAndOtherContentsAreDamage()
        {
            string good = Snapshot().ToJson();
            Directory.CreateDirectory(folder);
            foreach ((string name, string text) in new[]
            {
                ("a value", good.Replace("\"nextHit\":7", "\"nextHit\":8")),
                ("a line gone", string.Join("\n", good.Split('\n').Where((_, i) => i != 1))),
                ("something added", good + " "),
                ("other line endings", good.Replace("\n", "\r\n")),
                ("only zeros, as after a power cut", new string('\0', good.Length)),
                ("not a save", "hello"),
                ("JSON without a checksum", "{}"),
            })
            {
                Assert.AreNotEqual(good, text, name);
                File.WriteAllText(path, text);
                AssertRefused(SaveProblem.Damaged, name);
            }
            File.WriteAllBytes(path, Enumerable.Range(0, 5000).Select(i => (byte)(i * 31)).ToArray());
            AssertRefused(SaveProblem.Damaged, "Not even text");
        }

        [Test]
        public void ASaveOfAnotherTowerIsRefused()
        {
            StructureSnapshot other = Snapshot();
            other.structure = "Other tower";
            SaveFile.Write(path, other);
            Assert.AreEqual(SaveProblem.OtherStructure, SaveFile.TryRead(path, Tower, out StructureSnapshot snapshot, out string detail));
            Assert.IsNull(snapshot);
            StringAssert.Contains("Other tower", detail);
        }

        /// <summary>With the right checksum: a save the game itself wrote wrongly. It must be found before the old tower goes.</summary>
        [Test]
        public void NonsenseWithARightChecksumIsRefused()
        {
            foreach ((string name, Action<StructureSnapshot> spoil) in new (string, Action<StructureSnapshot>)[]
            {
                ("no save seed", s => s.saveSeed = 0),
                ("negative hit number", s => s.nextHit = -1),
                ("chunk number used twice", s => s.nextChunk = 1),
                ("wrong order", s => Array.Reverse(s.chunks)),
                ("unknown level", s => s.chunks[1].level = 4),
                ("half a corner", s => s.chunks[1].corners = s.chunks[1].corners.Take(11).ToArray()),
                ("no shape", s => s.chunks[1].corners = new float[0]),
                ("not a number", s => s.chunks[1].corners[2] = float.NaN),
                ("missing corner", s => s.chunks[1].loops[5] = 4),
                ("face too small", s => s.chunks[1].faceSizes[0] = 2),
                ("missing direction", s => s.chunks[1].normals = new float[9]),
                ("holds on to nothing", s => s.chunks[1].holds[0] = 9),
                ("holds on to itself", s => s.chunks[1].holds[0] = 1),
                ("missing area", s => s.chunks[1].areas = new float[0]),
            })
            {
                StructureSnapshot bad = Snapshot();
                spoil(bad);
                SaveFile.Write(path, bad);
                AssertRefused(SaveProblem.Damaged, name);
            }
        }

        [Test]
        public void TheBackupIsOnlyLookedAt()
        {
            Assert.AreEqual(BackupState.None, SaveFile.LookAtBackup(path, Tower));
            SaveFile.Write(path, Snapshot(1));
            SaveFile.Write(path, Snapshot(2));
            File.Delete(path);
            Assert.AreEqual(BackupState.Good, SaveFile.LookAtBackup(path, Tower));
            AssertRefused(SaveProblem.Missing, "Not loaded in its place");
            File.WriteAllText(backup, "x");
            Assert.AreEqual(BackupState.Unusable, SaveFile.LookAtBackup(path, Tower));
        }

        [Test]
        public void EveryProblemHasAMessageThatFitsTheReadout()
        {
            foreach (SaveProblem problem in Enum.GetValues(typeof(SaveProblem)))
                foreach (BackupState state in Enum.GetValues(typeof(BackupState)))
                {
                    if (problem == SaveProblem.None) continue;
                    string[] lines = SaveFile.Describe(problem, state).Split('\n');
                    Assert.LessOrEqual(lines.Length, 2);
                    foreach (string line in lines) Assert.That(line.Length, Is.InRange(1, 52), line);
                    if (problem == SaveProblem.Missing || problem == SaveProblem.Damaged)
                        Assert.AreEqual(state == BackupState.Good, SaveFile.Describe(problem, state).Contains("A backup exists"));
                }
        }

        [Test]
        public void TheChecksumNeverChanges()
        {
            // Published results of FNV-1a, 64 bits.
            Assert.AreEqual("cbf29ce484222325", Checksum.Of(new byte[0]));
            Assert.AreEqual("af63dc4c8601ec8c", Checksum.Of(new[] { (byte)'a' }));
        }
    }
}
