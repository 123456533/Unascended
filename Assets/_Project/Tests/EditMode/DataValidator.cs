using System.Collections.Generic;
using System.IO;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks game data files (CLAUDE.md rule 9): every file loads as a known type, every
    /// link inside it points at something that exists, and its values make sense.
    /// Returns problems as plain sentences. An empty list means the data is fine.
    /// Editor-only (it reads files through the AssetDatabase), so it lives with the tests.
    /// </summary>
    public static class DataValidator
    {
        public const string DataFolder = "Assets/_Project/Data";

        /// <summary>Every .asset file under a folder, as project paths with forward slashes.</summary>
        public static List<string> FindDataFiles(string folder)
        {
            var paths = new List<string>();
            foreach (string file in Directory.GetFiles(folder, "*.asset", SearchOption.AllDirectories))
                paths.Add(file.Replace('\\', '/'));
            paths.Sort(System.StringComparer.Ordinal);
            return paths;
        }

        /// <summary>Checks every data file in the project's data folder.</summary>
        public static List<string> ValidateDataFolder()
        {
            var problems = new List<string>();
            List<string> paths = FindDataFiles(DataFolder);

            // Materials are checked against the one power tier table, so there must be exactly one.
            PowerTierTable tiers = null;
            int tableCount = 0;
            foreach (string path in paths)
            {
                if (AssetDatabase.LoadMainAssetAtPath(path) is PowerTierTable table)
                {
                    tiers = table;
                    tableCount++;
                }
            }
            if (tableCount != 1)
                problems.Add($"{DataFolder}: expected exactly one power tier table, found {tableCount}.");

            problems.AddRange(ValidateFiles(paths, tiers));
            return problems;
        }

        /// <summary>Checks the given files. Materials are checked against the given tier table.</summary>
        public static List<string> ValidateFiles(IReadOnlyList<string> paths, PowerTierTable tiers)
        {
            var problems = new List<string>();
            foreach (string path in paths)
            {
                Object asset = AssetDatabase.LoadMainAssetAtPath(path);
                if (asset == null || (asset is ScriptableObject so && MonoScript.FromScriptableObject(so) == null))
                {
                    problems.Add($"{path}: its C# type is missing (the script it points at does not exist).");
                    continue;
                }
                CheckLinks(asset, path, problems);
                ValidateObject(asset, path, tiers, problems);
            }
            return problems;
        }

        /// <summary>
        /// Any field that links to another asset must not point at something missing.
        /// Unity keeps a missing link as "an ID with no object behind it", which is what this finds.
        /// </summary>
        public static void CheckLinks(Object asset, string label, List<string> problems)
        {
            var serialized = new SerializedObject(asset);
            SerializedProperty property = serialized.GetIterator();
            while (property.Next(true))
            {
                if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                if (property.propertyPath == "m_Script") continue; // checked separately, with a clearer message
                if (property.objectReferenceValue == null && property.objectReferenceEntityIdValue != EntityId.None)
                    problems.Add($"{label}: field '{property.propertyPath}' points at something that does not exist.");
            }
        }

        /// <summary>Value checks for each data type. Unknown types are reported so that new types get checks.</summary>
        public static void ValidateObject(Object asset, string label, PowerTierTable tiers, List<string> problems)
        {
            switch (asset)
            {
                case PowerTierTable table:
                    var bounds = new float[table.TierCount];
                    for (int i = 0; i < bounds.Length; i++) bounds[i] = table.UpperBound(i);
                    CheckTierBounds(bounds, label, problems);
                    break;

                case DestructibleMaterial material:
                    CheckAbove(material.LeastHoldingArea, 0f, "least holding area", label, problems);
                    if (float.IsInfinity(material.LeastHoldingArea))
                        problems.Add($"{label}: least holding area must be a finite number.");
                    CheckAbove(material.Density, 0f, "density", label, problems);
                    if (float.IsInfinity(material.Density)) problems.Add($"{label}: density must be a finite number.");
                    CheckAbove(material.Strength, 0f, "strength", label, problems);
                    if (float.IsInfinity(material.Strength)) problems.Add($"{label}: strength must be a finite number.");
                    CheckAbove(material.LoadStrength, 0f, "load strength", label, problems);
                    if (float.IsInfinity(material.LoadStrength)) problems.Add($"{label}: load strength must be a finite number.");
                    // Indestructible materials ignore their hardness tier (docs/decisions.md).
                    if (material.Indestructible) break;
                    if (tiers == null)
                    {
                        problems.Add($"{label}: cannot check the hardness tier, no power tier table was given.");
                        break;
                    }
                    if (material.HardnessTier < 1 || material.HardnessTier > tiers.TierCount)
                        problems.Add($"{label}: hardness tier {material.HardnessTier} does not exist " +
                                     $"(tiers are 1 to {tiers.TierCount}), so nothing could break it.");
                    break;

                case DestructionBudgets budgets:
                    if (budgets.MaxLivePhysicsChunks <= 0)
                        problems.Add($"{label}: live physics chunk cap is {budgets.MaxLivePhysicsChunks}, it must be above 0.");
                    if (!(budgets.MinChunkSize > 0f))
                        problems.Add($"{label}: minimum chunk size is {budgets.MinChunkSize}, it must be above 0.");
                    if (!(budgets.RemoveBelowDepth > 0f))
                        problems.Add($"{label}: remove below depth is {budgets.RemoveBelowDepth}, it must be above 0.");
                    break;

                case FractureData fracture:
                    if (tiers != null && fracture.DepthCount != tiers.TierCount)
                        problems.Add($"{label}: has amounts for {fracture.DepthCount} depths, but there are {tiers.TierCount} power tiers.");
                    float previousReach = 0f;
                    for (int depth = 1; depth <= fracture.DepthCount; depth++)
                    {
                        FractureAmounts a = fracture.AmountsFor(depth);
                        if (!(a.reach > previousReach) || float.IsInfinity(a.reach))
                            problems.Add($"{label}: depth {depth} reach is {a.reach}, it must be above {previousReach} and finite.");
                        previousReach = a.reach;
                        if (a.nearPieces < 1 || a.largePieces < 0 || a.nearPieces + a.largePieces < 2)
                            problems.Add($"{label}: depth {depth} makes {a.nearPieces} near and {a.largePieces} large pieces, " +
                                         "it needs at least 1 near piece and 2 in total.");
                    }
                    float leastReach = fracture.DepthCount > 0 ? fracture.AmountsFor(1).reach : 0f;
                    if (!(fracture.GrazeDepth >= 0f) || leastReach > 0f && fracture.GrazeDepth >= leastReach)
                        problems.Add($"{label}: graze depth is {fracture.GrazeDepth}, it must be at least 0 and below the depth 1 reach.");
                    if (!(fracture.BuildMillisecondsPerFrame > 0f) || float.IsInfinity(fracture.BuildMillisecondsPerFrame))
                        problems.Add($"{label}: build time per frame is {fracture.BuildMillisecondsPerFrame}, it must be above 0 and finite.");
                    if (!(fracture.LooseFriction >= 0f && fracture.LooseFriction <= 1f))
                        problems.Add($"{label}: loose friction is {fracture.LooseFriction}, it must be from 0 to 1.");
                    CheckAtLeast(fracture.GripAfterDistance, "grip after distance", label, problems);
                    CheckAtLeast(fracture.GripAfterSeconds, "grip after seconds", label, problems);
                    CheckAbove(fracture.FastestShove, 0f, "fastest shove", label, problems);
                    if (float.IsInfinity(fracture.FastestShove)) problems.Add($"{label}: fastest shove must be a finite number.");
                    CheckAbove(fracture.TugAfterSeconds, 0f, "tug after seconds", label, problems);
                    CheckAtLeast(fracture.TugSpeed, "tug speed", label, problems);
                    if (float.IsInfinity(fracture.TugSpeed)) problems.Add($"{label}: tug speed must be a finite number.");
                    if (fracture.MostTugs < 0) problems.Add($"{label}: most tugs is {fracture.MostTugs}, it must be 0 or more.");
                    CheckAtLeast(fracture.BlockedWithin, "blocked within", label, problems);
                    if (float.IsInfinity(fracture.BlockedWithin)) problems.Add($"{label}: blocked within must be a finite number.");
                    FractureAmounts cracks = fracture.PillarCracks;
                    if (!(cracks.reach > fracture.GrazeDepth) || float.IsInfinity(cracks.reach))
                        problems.Add($"{label}: pillar cracks reach is {cracks.reach}, it must be above the graze depth and finite.");
                    if (cracks.nearPieces < 1 || cracks.largePieces < 0 || cracks.nearPieces + cracks.largePieces < 2)
                        problems.Add($"{label}: pillar cracks make {cracks.nearPieces} near and {cracks.largePieces} large pieces, " +
                                     "they need at least 1 near piece and 2 in total.");
                    if (fracture.MostPillarSpots < 0) problems.Add($"{label}: most pillar spots is {fracture.MostPillarSpots}, it must not be negative.");
                    if (!(fracture.BalanceStep >= 0.01f) || float.IsInfinity(fracture.BalanceStep))
                        problems.Add($"{label}: balance step is {fracture.BalanceStep}, it must be at least 0.01 and finite.");
                    CheckAtLeast(fracture.BalanceLeastVolume, "balance least volume", label, problems);
                    CheckAtLeast(fracture.TipPushSpeed, "tip push speed", label, problems);
                    if (float.IsInfinity(fracture.TipPushSpeed)) problems.Add($"{label}: tip push speed must be a finite number.");
                    CheckAbove(fracture.TipPushAfterSeconds, 0f, "tip push after seconds", label, problems);
                    if (fracture.MostTipPushes < 0) problems.Add($"{label}: most tip pushes is {fracture.MostTipPushes}, it must not be negative.");
                    CheckAtLeast(fracture.TipDoneDrop, "tip done drop", label, problems);
                    CheckAtLeast(fracture.LandingPauseSeconds, "landing pause", label, problems);
                    if (float.IsInfinity(fracture.LandingPauseSeconds)) problems.Add($"{label}: landing pause must be a finite number.");
                    CheckAtLeast(fracture.LandingLeastVolume, "landing least volume", label, problems);
                    if (fracture.SplitLeastVolume > 0f && fracture.LandingLeastVolume > fracture.SplitLeastVolume)
                        problems.Add($"{label}: landing least volume is {fracture.LandingLeastVolume}, above the split least volume " +
                                     $"{fracture.SplitLeastVolume}, so some big bodies would not break by landing at all.");
                    CheckAbove(fracture.SplitLeastVolume, 0f, "split least volume", label, problems);
                    if (fracture.MostBodiesInBusyFrame < 0)
                        problems.Add($"{label}: most bodies in a busy frame is {fracture.MostBodiesInBusyFrame}, it must not be negative.");
                    if (fracture.MostSplitParts < 1) problems.Add($"{label}: most split parts is {fracture.MostSplitParts}, it must be at least 1.");
                    CheckAtLeast(fracture.LyingStillSpeed, "lying still speed", label, problems);
                    if (float.IsInfinity(fracture.LyingStillSpeed)) problems.Add($"{label}: lying still speed must be a finite number.");
                    CheckAtLeast(fracture.MergeAfterSeconds, "merge after seconds", label, problems);
                    if (float.IsInfinity(fracture.MergeAfterSeconds)) problems.Add($"{label}: merge after seconds must be a finite number.");
                    CheckAbove(fracture.MergeSectionHeight, 0f, "merge section height", label, problems);
                    if (float.IsInfinity(fracture.MergeSectionHeight)) problems.Add($"{label}: merge section height must be a finite number.");
                    CheckLook(fracture.DissolveLook, label, problems);
                    if (!(fracture.PieceDrawnScale > 0f && fracture.PieceDrawnScale <= 1f))
                        problems.Add($"{label}: drawn piece size is {fracture.PieceDrawnScale}, it must be above 0 and at most 1.");
                    break;

                case BaselineSaveData save:
                    if (save.SaveSeed == 0)
                        problems.Add($"{label}: save seed is 0, which counts as not set.");
                    if (save.MostHits < 1)
                        problems.Add($"{label}: most hits is {save.MostHits}, it must be at least 1.");
                    break;

                case TowerData tower:
                    // A missing link also shows up here as null; CheckLinks gives the more specific message.
                    if (tower.Material == null)
                        problems.Add($"{label}: tower has no material.");
                    else if (tower.Height > 0f && tower.Material.LoadStrength > 0f && !(LoadCheck.ShareNeeded(tower.Height,
                                 tower.Material.Density, 9.81, tower.Material.LoadStrength) < 1.0))
                        problems.Add($"{label}: the material's load strength is too low, an untouched tower this high falls under its own weight.");
                    CheckAbove(tower.Height, 0f, "tower height", label, problems);
                    CheckAbove(tower.OuterWidth, 0f, "tower outer width", label, problems);
                    if (tower.Sides < 3)
                        problems.Add($"{label}: tower has {tower.Sides} sides, it needs at least 3.");
                    CheckAbove(tower.WallThickness, 0f, "tower wall thickness", label, problems);
                    if (!(tower.WallThickness < tower.OuterWidth * 0.5f))
                        problems.Add($"{label}: wall thickness {tower.WallThickness} must be less than half the " +
                                     $"outer width ({tower.OuterWidth * 0.5f}), or the tower is not hollow.");
                    if (tower.Layers < 1)
                        problems.Add($"{label}: tower has {tower.Layers} layers, it needs at least 1.");
                    if (tower.SlabsPerSideEvenLayers < 1 || tower.SlabsPerSideOddLayers < 1)
                        problems.Add($"{label}: slabs per side must be at least 1 on both even and odd layers.");
                    break;

                case IcicleSpellData icicle:
                    CheckAbove(icicle.LengthForPower(0f), 0f, "icicle length at power 0", label, problems);
                    CheckAbove(icicle.LengthForPower(1f), 0f, "icicle length at power 1", label, problems);
                    CheckAtLeast(icicle.FluxCostForPower(0f), "flux cost at power 0", label, problems);
                    CheckAtLeast(icicle.FluxCostForPower(1f), "flux cost at power 1", label, problems);
                    CheckAtLeast(icicle.CastTimeForPower(0f), "cast time at power 0", label, problems);
                    CheckAtLeast(icicle.CastTimeForPower(1f), "cast time at power 1", label, problems);
                    if (icicle.Sides < IcicleMesher.MinSides)
                        problems.Add($"{label}: icicle has {icicle.Sides} sides, it needs at least {IcicleMesher.MinSides}.");
                    CheckAbove(icicle.BaseWidthPerLength, 0f, "icicle base width per length", label, problems);
                    CheckAtLeast(icicle.SpawnDistance, "icicle spawn distance", label, problems);
                    CheckAbove(icicle.FlightSpeed, 0f, "icicle flight speed", label, problems);
                    CheckAbove(icicle.LifetimeSeconds, 0f, "icicle lifetime", label, problems);
                    CheckAbove(icicle.Density, 0f, "icicle density", label, problems);
                    if (float.IsInfinity(icicle.Density)) problems.Add($"{label}: icicle density must be a finite number.");
                    float share = icicle.EvaporationForPower(0f).Share;
                    if (!(share >= 0f && share <= 1f)) problems.Add($"{label}: evaporation is {share}, it must be from 0 to 1.");
                    CheckLook(icicle.DissolveLook, label, problems);
                    // A finite check too, because "above 0" lets infinity through.
                    if (float.IsInfinity(icicle.FlightSpeed) || float.IsInfinity(icicle.LifetimeSeconds) ||
                        float.IsInfinity(icicle.SpawnDistance) || float.IsInfinity(icicle.BaseWidthPerLength))
                        problems.Add($"{label}: icicle shape, spawn and flight values must be finite numbers.");
                    break;

                case BaselineCasterData caster:
                    if (!PowerSelector.TryGetNotchesPerUnit(caster.PowerStepPerNotch, out _))
                        problems.Add($"{label}: power step per notch is {caster.PowerStepPerNotch}, it must be above 0, " +
                                     "at most 1, and divide 1 evenly (for example 0.05, 0.1 or 0.25).");
                    CheckAbove(caster.ScrollUnitsPerNotch, 0f, "scroll units per notch", label, problems);
                    CheckAbove(caster.FluxCapacity, 0f, "flux capacity", label, problems);
                    CheckAtLeast(caster.FluxRefillPerSecond, "flux refill per second", label, problems);
                    CheckAtLeast(caster.StartingMastery, "starting mastery", label, problems);
                    CheckAbove(caster.MasteryStep, 0f, "mastery step", label, problems);
                    CheckAbove(caster.HitMarkerSize, 0f, "hit marker size", label, problems);
                    if (float.IsInfinity(caster.HitMarkerSize))
                        problems.Add($"{label}: hit marker size must be a finite number.");
                    CheckAbove(caster.BaseCutHeight, 0f, "base cut height", label, problems);
                    CheckAtLeast(caster.BaseCutSecondsPerShot, "base cut seconds per shot", label, problems);
                    if (caster.BaseCutShotsPerRound < 1 || caster.BaseCutRounds < 1)
                        problems.Add($"{label}: the base cut needs at least 1 shot per round and 1 round.");
                    if (caster.HitMarkerMaxCount < 1)
                        problems.Add($"{label}: hit marker count is {caster.HitMarkerMaxCount}, it must be at least 1.");
                    break;

                default:
                    problems.Add($"{label}: type {asset.GetType().Name} has no checks in DataValidator. Add them.");
                    break;
            }
        }

        /// <summary>Tier boundaries must be above 0, strictly rising, and the last must be exactly 1.</summary>
        public static void CheckTierBounds(float[] bounds, string label, List<string> problems)
        {
            if (bounds == null || bounds.Length == 0)
            {
                problems.Add($"{label}: the power tier list is empty.");
                return;
            }
            float previous = 0f;
            for (int i = 0; i < bounds.Length; i++)
            {
                // Written as "not greater" so that NaN also counts as a problem.
                if (!(bounds[i] > previous))
                    problems.Add($"{label}: tier {i + 1} boundary {bounds[i]} must be above {previous} (the list must rise).");
                previous = bounds[i];
            }
            if (bounds[bounds.Length - 1] != 1f)
                problems.Add($"{label}: the last tier boundary is {bounds[bounds.Length - 1]}, it must be exactly 1.");
        }

        private static void CheckLook(DissolveLook look, string label, List<string> problems)
        {
            if (look.Particles < 1) problems.Add($"{label}: dissolve particles is {look.Particles}, it must be at least 1.");
            CheckAbove(look.Seconds, 0f, "dissolve seconds", label, problems);
            if (float.IsInfinity(look.Seconds)) problems.Add($"{label}: dissolve seconds must be a finite number.");
            CheckAtLeast(look.Drift, "dissolve drift", label, problems);
            if (float.IsInfinity(look.Drift)) problems.Add($"{label}: dissolve drift must be a finite number.");
            if (look.Split.Rounds == 0) return;
            if (look.Split.Rounds < 0 || look.Split.Rounds > 5)
                problems.Add($"{label}: dissolve split rounds is {look.Split.Rounds}, it must be from 0 to 5.");
            if (look.Split.Pieces < 2) problems.Add($"{label}: dissolve split pieces is {look.Split.Pieces}, it must be at least 2.");
            if (look.Split.MostPieces < 0) problems.Add($"{label}: most splitting pieces is {look.Split.MostPieces}, it must not be negative.");
            CheckAbove(look.Split.WholeSize, 0f, "dissolve whole size", label, problems);
            CheckAbove(look.Split.RoundSeconds, 0f, "dissolve round seconds", label, problems);
            if (float.IsInfinity(look.Split.RoundSeconds)) problems.Add($"{label}: dissolve round seconds must be a finite number.");
        }

        private static void CheckAbove(float value, float limit, string what, string label, List<string> problems)
        {
            if (!(value > limit))
                problems.Add($"{label}: {what} is {value}, it must be above {limit}.");
        }

        private static void CheckAtLeast(float value, string what, string label, List<string> problems)
        {
            if (!(value >= 0f))
                problems.Add($"{label}: {what} is {value}, it must not be negative.");
        }
    }
}
