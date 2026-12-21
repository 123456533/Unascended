using System.Collections.Generic;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Runs DataValidator on the real data files (must be clean), and on deliberately broken
    /// data (must be caught). The broken files live in BrokenData/, outside the data folder.
    /// </summary>
    public class DataValidationTests
    {
        private const string BrokenFolder = "Assets/_Project/Tests/EditMode/BrokenData";
        private const string PowerTiersPath = DataValidator.DataFolder + "/Tiers/PowerTiers.asset";

        private static PowerTierTable LoadTiers()
        {
            var tiers = AssetDatabase.LoadAssetAtPath<PowerTierTable>(PowerTiersPath);
            Assert.IsNotNull(tiers, $"Could not load the power tier table at {PowerTiersPath}");
            return tiers;
        }

        // ---- The real data ----

        [Test]
        public void RealDataFilesHaveNoProblems()
        {
            List<string> problems = DataValidator.ValidateDataFolder();
            Assert.IsEmpty(problems, "Data problems:\n" + string.Join("\n", problems));
        }

        [Test]
        public void ValidatorFindsEveryKnownDataFile()
        {
            // Guards against a clean result that only happened because nothing was scanned.
            List<string> found = DataValidator.FindDataFiles(DataValidator.DataFolder);
            CollectionAssert.IsSubsetOf(new[]
            {
                DataValidator.DataFolder + "/Materials/Stone.asset",
                DataValidator.DataFolder + "/Materials/IndestructibleFloor.asset",
                DataValidator.DataFolder + "/Tiers/PowerTiers.asset",
                DataValidator.DataFolder + "/Spells/Icicle.asset",
                DataValidator.DataFolder + "/Budgets/BaselineBudgets.asset",
            }, found);
        }

        // ---- Deliberately broken files ----

        [Test]
        public void FileWhoseTypeIsMissingIsCaught()
        {
            string path = BrokenFolder + "/BrokenMissingType.asset";
            List<string> problems = DataValidator.ValidateFiles(new[] { path }, LoadTiers());
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains(path, problems[0]);
            StringAssert.Contains("C# type is missing", problems[0]);
        }

        [Test]
        public void MaterialWithTierThatDoesNotExistIsCaught()
        {
            string path = BrokenFolder + "/BrokenHardnessTier.asset";
            List<string> problems = DataValidator.ValidateFiles(new[] { path }, LoadTiers());
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("hardness tier 9 does not exist", problems[0]);
        }

        [Test]
        public void EveryBrokenFileIsCaught()
        {
            // Any file added to BrokenData/ later must also be caught.
            List<string> paths = DataValidator.FindDataFiles(BrokenFolder);
            Assert.GreaterOrEqual(paths.Count, 2);
            List<string> problems = DataValidator.ValidateFiles(paths, LoadTiers());
            foreach (string path in paths)
                Assert.IsTrue(problems.Exists(p => p.StartsWith(path)), $"{path} was not caught.");
        }

        // ---- Bad values, made in memory (no file needed) ----

        [Test]
        public void ChunkCapOfZeroIsCaught()
        {
            var problems = ValidateEdited<DestructionBudgets>("maxLivePhysicsChunks", p => p.intValue = 0);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("chunk cap is 0", problems[0]);
        }

        [Test]
        public void MinimumChunkSizeOfZeroIsCaught()
        {
            var problems = ValidateEdited<DestructionBudgets>("minChunkSize", p => p.floatValue = 0f);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("minimum chunk size is 0", problems[0]);
        }

        [Test]
        public void IcicleLengthOfZeroIsCaught()
        {
            var problems = ValidateEdited<IcicleSpellData>("lengthAtMinPower", p => p.floatValue = 0f);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("icicle length at power 0", problems[0]);
        }

        [TestCase(new[] { 0.25f, 0.5f, 0.75f, 1f }, 0)]
        [TestCase(new[] { 1f }, 0)]
        [TestCase(new[] { 0.5f, 0.25f, 1f }, 1)]       // falls
        [TestCase(new[] { 0.25f, 0.25f, 1f }, 1)]      // does not rise
        [TestCase(new[] { 0.25f, 0.5f, 0.9f }, 1)]     // does not end at 1
        [TestCase(new[] { 0f, 0.5f, 1f }, 1)]          // first tier has no room
        [TestCase(new float[0], 1)]                    // empty
        public void TierListMustRiseAndEndAtOne(float[] bounds, int expectedProblems)
        {
            var problems = new List<string>();
            DataValidator.CheckTierBounds(bounds, "test", problems);
            Assert.AreEqual(expectedProblems, problems.Count, string.Join("\n", problems));
        }

        /// <summary>Makes a data object in memory, changes one stored field, and validates it.</summary>
        private static List<string> ValidateEdited<T>(string field, System.Action<SerializedProperty> edit)
            where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            try
            {
                var serialized = new SerializedObject(asset);
                SerializedProperty property = serialized.FindProperty(field);
                Assert.IsNotNull(property, $"{typeof(T).Name} has no field '{field}'");
                edit(property);
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var problems = new List<string>();
                DataValidator.ValidateObject(asset, "test", LoadTiers(), problems);
                return problems;
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }
    }
}
