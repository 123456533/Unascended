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
                DataValidator.DataFolder + "/Towers/BaselineTower.asset",
                DataValidator.DataFolder + "/Caster/BaselineCaster.asset",
                DataValidator.DataFolder + "/Saves/BaselineSave.asset",
                DataValidator.DataFolder + "/Fracture/BaselineFracture.asset",
            }, found);
        }

        [Test]
        public void SaveSeedOfZeroIsCaught()
        {
            var problems = ValidateEdited<BaselineSaveData>("saveSeed", p => p.uintValue = 0u);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("save seed is 0", problems[0]);
        }

        [Test]
        public void BaselineSaveHasTheAgreedPlaceholderSeed()
        {
            var save = AssetDatabase.LoadAssetAtPath<BaselineSaveData>(DataValidator.DataFolder + "/Saves/BaselineSave.asset");
            Assert.IsNotNull(save);
            Assert.AreEqual(12345u, save.SaveSeed);
            Assert.AreEqual(4000, save.MostHits);
            Assert.IsTrue(save.UsesHitFile, "On in the Editor");
        }

        [Test]
        public void HitFileIsOffInAShippedGameUnlessSetToAlways()
        {
            Assert.IsTrue(BaselineSaveData.Uses(HitFileUse.DevelopmentOnly, development: true));
            Assert.IsFalse(BaselineSaveData.Uses(HitFileUse.DevelopmentOnly, development: false));
            Assert.IsTrue(BaselineSaveData.Uses(HitFileUse.Always, development: false));
            Assert.IsFalse(BaselineSaveData.Uses(HitFileUse.Never, development: true));
        }

        [Test]
        public void HitListWithoutRoomIsCaught()
        {
            var problems = ValidateEdited<BaselineSaveData>("mostHits", p => p.intValue = 0);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("most hits is 0", problems[0]);
        }

        [Test]
        public void BaselineTowerHasTheAgreedPlaceholderShape()
        {
            // Placeholder values agreed with the owner (docs/decisions.md): 12-sided hollow ring,
            // 20 m tall, 6 m wide, 1 m walls, 10 layers of 2 m, 12 and 24 slabs on alternating layers.
            var tower = AssetDatabase.LoadAssetAtPath<TowerData>(DataValidator.DataFolder + "/Towers/BaselineTower.asset");
            Assert.IsNotNull(tower);
            Assert.AreEqual("Stone", tower.Material != null ? tower.Material.name : null);
            Assert.AreEqual(12, tower.Sides);
            Assert.AreEqual(20f, tower.Height);
            Assert.AreEqual(6f, tower.OuterWidth);
            Assert.AreEqual(1f, tower.WallThickness);
            Assert.AreEqual(2f, tower.LayerHeight, 1e-6f);
            Assert.AreEqual(12, tower.SlabsPerSide(0) * tower.Sides);
            Assert.AreEqual(24, tower.SlabsPerSide(1) * tower.Sides);
            Assert.AreEqual(180, tower.TotalSlabCount);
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
        public void LinkToMissingAssetIsCaught()
        {
            string path = BrokenFolder + "/BrokenMissingLink.asset";
            List<string> problems = DataValidator.ValidateFiles(new[] { path }, LoadTiers());
            Assert.IsTrue(problems.Exists(p => p.Contains("field 'material' points at something that does not exist")),
                "The general missing-link check did not fire. Problems:\n" + string.Join("\n", problems));
        }

        [Test]
        public void EveryBrokenFileIsCaught()
        {
            // Any file added to BrokenData/ later must also be caught.
            List<string> paths = DataValidator.FindDataFiles(BrokenFolder);
            Assert.GreaterOrEqual(paths.Count, 3);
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
        public void RemovingAtTheFloorItselfIsCaught()
        {
            var problems = ValidateEdited<DestructionBudgets>("removeBelowDepth", p => p.floatValue = 0f);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("remove below depth is 0", problems[0]);
        }

        [TestCase("depths.Array.data[1].reach", 0.4f, "depth 2 reach is 0.4")]   // does not rise
        [TestCase("depths.Array.data[0].reach", 0f, "depth 1 reach is 0")]
        [TestCase("depths.Array.data[3].reach", float.PositiveInfinity, "depth 4 reach")]
        [TestCase("pieceDrawnScale", 0f, "drawn piece size is 0")]
        [TestCase("grazeDepth", -0.1f, "graze depth is -0.1")]
        [TestCase("grazeDepth", 0.4f, "graze depth is 0.4")]   // nothing beside the hit slab could break at depth 1
        [TestCase("buildMillisecondsPerFrame", 0f, "build time per frame is 0")]
        [TestCase("looseFriction", -1f, "loose friction is -1")]
        [TestCase("looseFriction", 2f, "loose friction is 2")]
        [TestCase("gripAfterDistance", -1f, "grip after distance is -1")]
        [TestCase("gripAfterSeconds", -1f, "grip after seconds is -1")]
        [TestCase("fastestShove", 0f, "fastest shove is 0")]
        [TestCase("fastestShove", float.PositiveInfinity, "fastest shove must be a finite")]
        [TestCase("tugAfterSeconds", 0f, "tug after seconds is 0")]
        [TestCase("tugSpeed", -1f, "tug speed is -1")]
        [TestCase("blockedWithin", -1f, "blocked within is -1")]
        [TestCase("landingLeastVolume", -1f, "landing least volume is -1")]
        [TestCase("landingLeastVolume", 8.5f, "landing least volume is 8.5, above the split")]
        [TestCase("landingLeastVolume", float.PositiveInfinity, "above the split")]
        [TestCase("blockedWithin", float.PositiveInfinity, "blocked within must be a finite")]
        [TestCase("pillarCracks.reach", 0.01f, "pillar cracks reach is 0.01")]
        [TestCase("pillarCracks.reach", float.NaN, "pillar cracks reach is NaN")]
        [TestCase("balanceStep", 0f, "balance step is 0")]
        [TestCase("balanceStep", float.PositiveInfinity, "balance step is")]
        [TestCase("balanceLeastVolume", -1f, "balance least volume is -1")]
        [TestCase("tipPushSpeed", -1f, "tip push speed is -1")]
        [TestCase("tipPushSpeed", float.PositiveInfinity, "tip push speed must be")]
        [TestCase("tipPushAfterSeconds", 0f, "tip push after seconds is 0")]
        [TestCase("tipDoneDrop", -1f, "tip done drop is -1")]
        public void BadFractureDistanceOrScaleIsCaught(string field, float value, string expected)
        {
            var problems = ValidateEdited<FractureData>(field, p => p.floatValue = value);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains(expected, problems[0]);
        }

        [TestCase("depths.Array.data[0].nearPieces", 0, "depth 1 makes 0 near")]
        [TestCase("depths.Array.data[2].nearPieces", -1, "depth 3 makes -1 near and 1 large")]
        [TestCase("depths.Array.data[1].largePieces", -1, "depth 2 makes 8 near and -1 large")]
        [TestCase("depths.Array.size", 3, "amounts for 3 depths, but there are 4 power tiers")]
        [TestCase("mostSplitParts", 0, "most split parts is 0")]
        [TestCase("mostBodiesInBusyFrame", -1, "most bodies in a busy frame is -1")]
        [TestCase("mostPillarSpots", -1, "most pillar spots is -1")]
        [TestCase("mostTipPushes", -1, "most tip pushes is -1")]
        [TestCase("pillarCracks.nearPieces", 0, "pillar cracks make 0 near")]
        [TestCase("pillarCracks.largePieces", -1, "and -1 large pieces")]
        public void BadFractureCountIsCaught(string field, int value, string expected)
        {
            var problems = ValidateEdited<FractureData>(field, p => p.intValue = value);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains(expected, problems[0]);
        }

        [Test]
        public void OnePieceInTotalIsCaught()
        {
            var problems = ValidateEdited<FractureData>("depths.Array.data[2].nearPieces", p =>
            {
                p.intValue = 1;
                p.serializedObject.FindProperty("depths.Array.data[2].largePieces").intValue = 0;
            });
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("depth 3 makes 1 near and 0 large", problems[0]);
        }

        [TestCase(0f, "least holding area is 0")]
        [TestCase(float.PositiveInfinity, "least holding area must be a finite")]
        public void BadHoldingAreaIsCaught(float value, string expected)
        {
            var problems = ValidateEdited<DestructibleMaterial>("leastHoldingArea", p => p.floatValue = value);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains(expected, problems[0]);
        }

        [TestCase(0f, "density is 0")]
        [TestCase(float.PositiveInfinity, "density must be a finite")]
        public void BadDensityIsCaught(float value, string expected)
        {
            var problems = ValidateEdited<DestructibleMaterial>("density", p => p.floatValue = value);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains(expected, problems[0]);
        }

        [TestCase(0f, "strength is 0")]
        [TestCase(float.NaN, "strength is NaN")]
        [TestCase(float.PositiveInfinity, "strength must be a finite")]
        public void BadStrengthIsCaught(float value, string expected)
        {
            var problems = ValidateEdited<DestructibleMaterial>("strength", p => p.floatValue = value);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains(expected, problems[0]);
        }

        [TestCase(0f, "load strength is 0")]
        [TestCase(float.NaN, "load strength is NaN")]
        [TestCase(float.PositiveInfinity, "load strength must be a finite")]
        public void BadLoadStrengthIsCaught(float value, string expected)
        {
            var problems = ValidateEdited<DestructibleMaterial>("loadStrength", p => p.floatValue = value);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains(expected, problems[0]);
        }

        [Test]
        public void ATowerTooHighForItsMaterialIsCaught()
        {
            var problems = ValidateEdited<TowerData>("height", p => p.floatValue = 51f, withStone: true);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("falls under its own weight", problems[0]);
        }

        [TestCase("landingPauseSeconds", -1f, "landing pause is -1")]
        [TestCase("landingPauseSeconds", float.PositiveInfinity, "landing pause must be a finite")]
        [TestCase("splitLeastVolume", 0f, "split least volume is 0")]
        [TestCase("dissolveSeconds", 0f, "dissolve seconds is 0")]
        [TestCase("dissolveDrift", -1f, "dissolve drift is -1")]
        [TestCase("dissolveWholeSize", 0f, "dissolve whole size is 0")]
        [TestCase("dissolveRoundSeconds", 0f, "dissolve round seconds is 0")]
        [TestCase("lyingStillSpeed", -1f, "lying still speed is -1")]
        [TestCase("lyingStillSpeed", float.PositiveInfinity, "lying still speed must be a finite")]
        [TestCase("mergeAfterSeconds", -1f, "merge after seconds is -1")]
        [TestCase("mergeAfterSeconds", float.PositiveInfinity, "merge after seconds must be a finite")]
        [TestCase("mergeSectionHeight", 0f, "merge section height is 0")]
        [TestCase("mergeSectionHeight", float.PositiveInfinity, "merge section height must be a finite")]
        public void BadLandingValueIsCaught(string field, float value, string expected)
        {
            var problems = ValidateEdited<FractureData>(field, p => p.floatValue = value);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains(expected, problems[0]);
        }

        [Test]
        public void IcicleLengthOfZeroIsCaught()
        {
            var problems = ValidateEdited<IcicleSpellData>("lengthAtMinPower", p => p.floatValue = 0f);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("icicle length at power 0", problems[0]);
        }

        [TestCase("evaporation", -0.1f, "evaporation is -0.1")]
        [TestCase("evaporation", 1.1f, "evaporation is 1.1")]
        [TestCase("evaporation", float.NaN, "evaporation is NaN")]
        [TestCase("dissolveSeconds", 0f, "dissolve seconds is 0")]
        [TestCase("dissolveSeconds", float.PositiveInfinity, "dissolve seconds must be a finite")]
        [TestCase("dissolveDrift", -1f, "dissolve drift is -1")]
        [TestCase("flightSpeed", 0f, "icicle flight speed is 0")]
        [TestCase("lifetimeSeconds", 0f, "icicle lifetime is 0")]
        [TestCase("lifetimeSeconds", -3f, "icicle lifetime is -3")]
        [TestCase("spawnDistance", -1f, "icicle spawn distance is -1")]
        [TestCase("baseWidthPerLength", 0f, "icicle base width per length is 0")]
        [TestCase("flightSpeed", float.PositiveInfinity, "must be finite")]
        public void IcicleBadFlightOrShapeValueIsCaught(string field, float value, string expected)
        {
            var problems = ValidateEdited<IcicleSpellData>(field, p => p.floatValue = value);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains(expected, problems[0]);
        }

        [TestCase(2)]
        [TestCase(0)]
        public void IcicleWithTooFewSidesIsCaught(int sides)
        {
            var problems = ValidateEdited<IcicleSpellData>("sides", p => p.intValue = sides);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains($"icicle has {sides} sides", problems[0]);
        }

        [Test]
        public void IcicleHasTheAgreedShapeAndFlightValues()
        {
            // Owner decisions 2026-12-21 (docs/decisions.md): 6 sides, base width 1/8 of the length,
            // back end 2 m in front of the camera, 40 m/s, gone after 3 s.
            var icicle = AssetDatabase.LoadAssetAtPath<IcicleSpellData>(DataValidator.DataFolder + "/Spells/Icicle.asset");
            Assert.IsNotNull(icicle);
            Assert.AreEqual(6, icicle.Sides);
            Assert.AreEqual(0.125f, icicle.BaseWidthPerLength);
            Assert.AreEqual(2f, icicle.SpawnDistance);
            Assert.AreEqual(40f, icicle.FlightSpeed);
            Assert.AreEqual(3f, icicle.LifetimeSeconds);
        }

        [TestCase(0.3f)]   // does not divide 1 evenly
        [TestCase(0f)]
        [TestCase(-0.05f)]
        [TestCase(1.5f)]
        public void CasterPowerStepThatCannotReachOneIsCaught(float step)
        {
            var problems = ValidateEdited<BaselineCasterData>("powerStepPerNotch", p => p.floatValue = step);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("power step per notch", problems[0]);
        }

        [Test]
        public void CasterScrollUnitsOfZeroIsCaught()
        {
            var problems = ValidateEdited<BaselineCasterData>("scrollUnitsPerNotch", p => p.floatValue = 0f);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("scroll units per notch is 0", problems[0]);
        }

        [TestCase("fluxCapacity", 0f, "flux capacity is 0")]
        [TestCase("fluxRefillPerSecond", -1f, "flux refill per second is -1")]
        [TestCase("startingMastery", -1f, "starting mastery is -1")]
        [TestCase("masteryStep", 0f, "mastery step is 0")]
        public void CasterBadFluxOrMasteryValueIsCaught(string field, float value, string expected)
        {
            var problems = ValidateEdited<BaselineCasterData>(field, p => p.floatValue = value);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains(expected, problems[0]);
        }

        [TestCase(0f, "hit marker size is 0")]
        [TestCase(-0.3f, "hit marker size is -0.3")]
        [TestCase(float.PositiveInfinity, "hit marker size must be a finite number")]
        public void CasterBadHitMarkerSizeIsCaught(float value, string expected)
        {
            var problems = ValidateEdited<BaselineCasterData>("hitMarkerSize", p => p.floatValue = value);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains(expected, problems[0]);
        }

        [TestCase(0)]
        [TestCase(-5)]
        public void CasterHitMarkerCountBelowOneIsCaught(int value)
        {
            var problems = ValidateEdited<BaselineCasterData>("hitMarkerMaxCount", p => p.intValue = value);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains($"hit marker count is {value}", problems[0]);
        }

        [Test]
        public void TowerWithNoMaterialIsCaught()
        {
            var problems = ValidateEdited<TowerData>("material", p => p.objectReferenceValue = null);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("tower has no material", problems[0]);
        }

        [Test]
        public void TowerWallTooThickToBeHollowIsCaught()
        {
            // Outer width defaults to 6, so a 3 m wall leaves no hollow inside.
            var problems = ValidateEdited<TowerData>("wallThickness", p => p.floatValue = 3f, withStone: true);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("not hollow", problems[0]);
        }

        [Test]
        public void TowerWithTwoSidesIsCaught()
        {
            var problems = ValidateEdited<TowerData>("sides", p => p.intValue = 2, withStone: true);
            Assert.AreEqual(1, problems.Count, string.Join("\n", problems));
            StringAssert.Contains("needs at least 3", problems[0]);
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
        /// <param name="withStone">Set a 'material' field to Stone first, so only the edited field is wrong.</param>
        private static List<string> ValidateEdited<T>(string field, System.Action<SerializedProperty> edit,
            bool withStone = false)
            where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            try
            {
                var serialized = new SerializedObject(asset);
                if (withStone)
                {
                    var stone = AssetDatabase.LoadAssetAtPath<DestructibleMaterial>(
                        DataValidator.DataFolder + "/Materials/Stone.asset");
                    Assert.IsNotNull(stone);
                    serialized.FindProperty("material").objectReferenceValue = stone;
                }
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
