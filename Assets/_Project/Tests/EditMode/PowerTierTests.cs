using System;
using NUnit.Framework;
using Unascended.Destruction;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the baseline test's power tiers and material data files.
    /// Loads the real data files, so a broken or edited file fails here.
    /// </summary>
    public class PowerTierTests
    {
        private const string PowerTiersPath = "Assets/_Project/Data/Tiers/PowerTiers.asset";
        private const string StonePath = "Assets/_Project/Data/Materials/Stone.asset";
        private const string FloorPath = "Assets/_Project/Data/Materials/IndestructibleFloor.asset";

        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, $"Could not load {typeof(T).Name} at {path}");
            return asset;
        }

        [Test]
        public void PowerTiersFileHasFourTiers()
        {
            Assert.AreEqual(4, Load<PowerTierTable>(PowerTiersPath).TierCount);
        }

        // Tiers from baseline-test.md: 0-0.25, 0.25-0.5, 0.5-0.75, 0.75-1.
        // A power exactly on a boundary goes to the higher tier (docs/decisions.md).
        [TestCase(0f, 1)]
        [TestCase(0.1f, 1)]
        [TestCase(0.2499f, 1)]
        [TestCase(0.25f, 2)]
        [TestCase(0.4f, 2)]
        [TestCase(0.5f, 3)]
        [TestCase(0.7499f, 3)]
        [TestCase(0.75f, 4)]
        [TestCase(0.9f, 4)]
        [TestCase(1f, 4)]
        public void PowerMapsToTier(float power, int expectedTier)
        {
            Assert.AreEqual(expectedTier, Load<PowerTierTable>(PowerTiersPath).TierForPower(power));
        }

        [TestCase(-0.5f, 1)]
        [TestCase(1.5f, 4)]
        public void PowerOutsideZeroToOneIsClamped(float power, int expectedTier)
        {
            Assert.AreEqual(expectedTier, Load<PowerTierTable>(PowerTiersPath).TierForPower(power));
        }

        [Test]
        public void NaNPowerThrows()
        {
            var table = Load<PowerTierTable>(PowerTiersPath);
            Assert.Throws<ArgumentException>(() => table.TierForPower(float.NaN));
        }

        [Test]
        public void StoneIsAffectedByEveryTier()
        {
            var stone = Load<DestructibleMaterial>(StonePath);
            Assert.IsFalse(stone.Indestructible);
            Assert.AreEqual(1, stone.HardnessTier);
        }

        [Test]
        public void FloorIsIndestructible()
        {
            Assert.IsTrue(Load<DestructibleMaterial>(FloorPath).Indestructible);
        }
    }
}
