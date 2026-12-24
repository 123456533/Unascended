using System;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the sums for landing damage with the real data files (Step 4 slice 4c). Real landings are in the PlayMode tests.
    /// </summary>
    public class LandingDamageTests
    {
        private const double Gravity = 9.81;
        private DestructibleMaterial stone;
        private FractureData fracture;

        [SetUp]
        public void SetUp()
        {
            stone = AssetDatabase.LoadAssetAtPath<DestructibleMaterial>("Assets/_Project/Data/Materials/Stone.asset");
            fracture = AssetDatabase.LoadAssetAtPath<FractureData>("Assets/_Project/Data/Fracture/BaselineFracture.asset");
        }

        private int DepthAfterDrop(double volume, double metres) => LandingDamage.DepthFor(
            LandingDamage.Energy(volume * stone.Density, double.PositiveInfinity, Math.Sqrt(2.0 * Gravity * metres)),
            volume, stone.Strength, fracture);

        [Test]
        public void EnergyIsHalfTheMassTimesTheSpeedSquared()
        {
            Assert.AreEqual(9000.0, LandingDamage.Energy(2000.0, double.PositiveInfinity, 3.0), 1e-6);
            Assert.AreEqual(36000.0, LandingDamage.Energy(2000.0, double.PositiveInfinity, 6.0), 1e-6, "Twice the speed, four times the energy");
            // The same as mass times gravity times height for a fall.
            Assert.AreEqual(1000.0 * Gravity * 5.0, LandingDamage.Energy(1000.0, double.PositiveInfinity, Math.Sqrt(2.0 * Gravity * 5.0)), 1e-6);
        }

        [Test]
        public void ALightThingTakesLittleEnergyOutOfAHeavyOne()
        {
            Assert.AreEqual(0.5 * 500.0 * 9.0, LandingDamage.Energy(1000.0, 1000.0, 3.0), 1e-6, "Equal weights share it");
            Assert.AreEqual(0.5 * 10.0 * 100.0, LandingDamage.Energy(600000.0, 10.0, 10.0), 0.1, "About the energy of the light one");
            Assert.AreEqual(LandingDamage.Energy(10.0, 600000.0, 10.0), LandingDamage.Energy(600000.0, 10.0, 10.0), 1e-9);
        }

        [TestCase(0.0)]
        [TestCase(-5.0)]
        [TestCase(double.NaN)]
        public void WithoutSpeedIntoTheSurfaceThereIsNoEnergy(double speed) =>
            Assert.AreEqual(0.0, LandingDamage.Energy(1000.0, double.PositiveInfinity, speed));

        [Test]
        public void StoneSurvivesAboutTwoMetresWhateverItsSize([Values(0.001, 0.1, 1.0, 10.0, 260.0)] double volume)
        {
            for (double metres = 0.0; metres <= 2.0; metres += 0.1) Assert.AreEqual(0, DepthAfterDrop(volume, metres), $"{metres} m");
            Assert.GreaterOrEqual(DepthAfterDrop(volume, 2.1), 1);
            double safe = LandingDamage.SafeSpeed(stone.Strength, stone.Density);
            Assert.AreEqual(2.0, safe * safe / (2.0 * Gravity), 0.1, "Metres");
        }

        [Test]
        public void AHigherDropBreaksDeeper()
        {
            foreach (double volume in new[] { 0.1, 1.0, 10.0, 260.0 })
            {
                int before = 0;
                for (double metres = 0.0; metres < 200.0; metres += 0.05)
                {
                    int depth = DepthAfterDrop(volume, metres);
                    Assert.GreaterOrEqual(depth, before);
                    before = depth;
                }
            }
            Assert.AreEqual(1, DepthAfterDrop(1.0, 3.0));
            Assert.AreEqual(2, DepthAfterDrop(1.0, 8.0));
            Assert.AreEqual(3, DepthAfterDrop(1.0, 18.0));
            Assert.AreEqual(4, DepthAfterDrop(1.0, 80.0));
            Assert.AreEqual(4, DepthAfterDrop(1.0, 1e6), "Never deeper than the list goes");
        }

        [TestCase(260.0, 2.0, 1)]
        [TestCase(260.0, 2.2, 2)]
        [TestCase(260.0, 5.0, 3)]
        [TestCase(260.0, 100.0, 5)]
        [TestCase(7.9, 100.0, 1)]
        [TestCase(8.1, 100.0, 5)]
        public void OnlyBigBodiesSplitAndHarderLandingsMakeMoreParts(double volume, double metres, int parts) =>
            Assert.AreEqual(parts, LandingDamage.PartsFor(volume * stone.Density * Gravity * metres, volume, stone.Strength, fracture));

        [TestCase(0.01, true)]
        [TestCase(0.999, true)]
        [TestCase(1.001, false)]
        [TestCase(8.0, false)]
        [TestCase(260.0, false)]
        public void OnlyBodiesUnderOneCubicMetreStayWhole(double volume, bool whole) =>
            Assert.AreEqual(whole, LandingDamage.StaysWhole(volume, fracture));

        [Test]
        public void EveryWholeSlabOfTheTowerIsBigEnoughToBreak()
        {
            var tower = AssetDatabase.LoadAssetAtPath<TowerData>("Assets/_Project/Data/Towers/BaselineTower.asset");
            using var chunks = new NativeList<Chunk>(Allocator.Temp);
            using var corners = new NativeList<float3>(Allocator.Temp);
            using var live = new LiveChunks();
            TowerBuilder.Build(TowerShape.FromData(tower), chunks, corners);
            foreach (Chunk slab in chunks) live.AddSlab(slab, corners.AsArray());
            double smallest = double.MaxValue;
            for (int i = 0; i < live.Count; i++) smallest = Math.Min(smallest, live.VolumeOf(i));
            TestContext.WriteLine($"Smallest slab {smallest:0.00} m3");
            Assert.IsFalse(LandingDamage.StaysWhole(smallest, fracture));
        }

        [Test]
        public void ABoulderBreaksDeeperThanAPebbleFromTheSameHeight()
        {
            Assert.AreEqual(1, DepthAfterDrop(0.05, 8.0));
            Assert.AreEqual(2, DepthAfterDrop(1.0, 8.0));
            Assert.AreEqual(4, DepthAfterDrop(260.0, 8.0));
        }
    }
}
