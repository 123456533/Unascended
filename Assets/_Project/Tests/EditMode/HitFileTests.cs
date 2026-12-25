using System;
using System.IO;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// The hit records in their own file (Step 6 slice 6c): they come back equal, and a missing, damaged or wrong file only
    /// gives a reason, never an exception.
    /// </summary>
    public class HitFileTests
    {
        private string path;

        [SetUp]
        public void SetUp()
        {
            path = Path.Combine(Application.temporaryCachePath, "HitFileTests.json");
            Delete();
            File.WriteAllText(path, "a save");
        }

        [TearDown]
        public void Delete()
        {
            File.Delete(path);
            File.Delete(HitFile.PathFor(path));
        }

        /// <summary>Hits with awkward numbers: thirds, tiny and huge ones, -0 and seeds over 2 billion.</summary>
        private static HitRecord[] Records(int first, int count)
        {
            var records = new HitRecord[count];
            var random = new Unity.Mathematics.Random(77u);
            for (int i = 0; i < count; i++)
            {
                float3 way = random.NextFloat3Direction();
                if (i == 0) way = new float3(-0f, -1f, 0f);
                records[i] = new HitRecord(first + i, random.NextInt(0, 2000000), random.NextFloat() * 3f, 1 + i % 4, uint.MaxValue - (uint)i,
                    random.NextFloat3(-1000f, 1000f), way, random.NextFloat3(-1f, 1f) * 1e-6f, math.normalize(way + 1f / 3f),
                    new Evaporation(random.NextFloat(), i / 3f));
            }
            return records;
        }

        private static void AssertEqual(HitRecord a, HitRecord b)
        {
            Assert.AreEqual((a.Number, a.SlabId, a.Power, a.Tier, a.Seed), (b.Number, b.SlabId, b.Power, b.Tier, b.Seed));
            Assert.IsTrue(a.WorldPosition.Equals(b.WorldPosition) && a.WorldDirection.Equals(b.WorldDirection), $"World, hit {a.Number}");
            Assert.IsTrue(a.LocalPosition.Equals(b.LocalPosition) && a.LocalDirection.Equals(b.LocalDirection), $"On the tower, hit {a.Number}");
            Assert.AreEqual((a.Evaporation.Share, a.Evaporation.Radius), (b.Evaporation.Share, b.Evaporation.Radius));
        }

        private void AssertRefused(string reason)
        {
            Assert.IsFalse(HitFile.TryRead(path, 3, out HitRecord[] hits, out string problem));
            Assert.AreEqual(0, hits.Length);
            StringAssert.Contains(reason, problem);
        }

        [TestCase(0, 0)]
        [TestCase(0, 40)]
        [TestCase(123, 40, Description = "The oldest 123 were dropped")]
        public void RecordsComeBackEqual(int first, int count)
        {
            HitRecord[] records = Records(first, count);
            HitFile.Write(path, new HitLog(5u, first + count, 4000, records));
            Assert.IsTrue(HitFile.TryRead(path, first + count, out HitRecord[] read, out string problem), problem);
            Assert.IsNull(problem);
            Assert.AreEqual(count, read.Length);
            for (int i = 0; i < count; i++) AssertEqual(records[i], read[i]);
        }

        [Test]
        public void TheFileIsBesideTheSave()
        {
            Assert.AreEqual("baseline.hits.json", Path.GetFileName(HitFile.PathFor(SaveFile.DefaultPath)));
            Assert.AreEqual(Path.GetDirectoryName(SaveFile.DefaultPath), Path.GetDirectoryName(HitFile.PathFor(SaveFile.DefaultPath)));
        }

        [Test]
        public void AMissingFileIsRefused() => AssertRefused("there is no hit file");

        [Test]
        public void AFileOfAnotherSaveIsRefused()
        {
            HitFile.Write(path, new HitLog(5u, 3, 4000, Records(0, 3)));
            File.WriteAllText(path, "b save");
            AssertRefused("another save");
        }

        [Test]
        public void DamagedFilesAreRefused()
        {
            HitFile.Write(path, new HitLog(5u, 3, 4000, Records(0, 3)));
            string file = HitFile.PathFor(path), good = File.ReadAllText(file);
            void Refused(string text, string reason)
            {
                Assert.AreNotEqual(good, text);
                File.WriteAllText(file, text);
                AssertRefused(reason);
            }
            Refused("", "damaged");
            Refused("{}", "damaged");
            Refused(good.Substring(0, good.Length / 2), "cannot be read");
            Refused(good.Replace("\"version\":1", "\"version\":2"), "version 2");
            string[] lines = good.Split('\n');
            Refused(good.Replace(lines[2] + "\n", ""), "hits are missing");
            Refused(good.Replace("\"number\":2", "\"number\":3"), "hits are missing");
        }
    }
}
