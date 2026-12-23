using NUnit.Framework;
using Unascended.Magic;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the icicle drawing helper (Step 2 slice 3b) without Play mode: where the growing
    /// icicle sits and how big it is, that a fired icicle flies 40 m per second along the aim, and
    /// that it is hidden and reused after 3 s. Uses the real Icicle data file and ice material.
    /// </summary>
    public class IcicleProjectilesTests
    {
        private const string IciclePath = "Assets/_Project/Data/Spells/Icicle.asset";
        private const string MaterialPath = "Assets/_Project/Art/Materials/IcicleIce.mat";
        private const float Tolerance = 1e-3f;

        private GameObject parent;
        private IcicleProjectiles icicles;
        private IcicleSpellData spell;

        [SetUp]
        public void SetUp()
        {
            spell = AssetDatabase.LoadAssetAtPath<IcicleSpellData>(IciclePath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            Assert.IsNotNull(spell, IciclePath);
            Assert.IsNotNull(material, MaterialPath);
            parent = new GameObject("IcicleProjectilesTests");
            icicles = new IcicleProjectiles(spell, material, parent.transform);
        }

        [TearDown]
        public void TearDown()
        {
            icicles.Dispose();
            Object.DestroyImmediate(parent);
        }

        private Transform Growing() => parent.transform.Find("Icicle (growing)");

        private Transform FirstFlying()
        {
            foreach (Transform child in parent.transform)
                if (child.name.StartsWith("Icicle (flying)")) return child;
            return null;
        }

        private static void AssertNear(Vector3 expected, Vector3 actual, string message)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(Tolerance),
                $"{message}: expected {expected}, got {actual}");
        }

        [Test]
        public void IceMaterialIsPaleBlueAndGlows()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            Color baseColour = material.GetColor("_BaseColor");
            Assert.That(baseColour.b, Is.GreaterThan(baseColour.r), "Blue more than red");
            Assert.That(baseColour.r, Is.GreaterThan(0.5f), "Pale (light), not deep blue");
            Assert.IsTrue(material.IsKeywordEnabled("_EMISSION"), "Emission switched on");
            Color glow = material.GetColor("_EmissionColor");
            Assert.That(glow.maxColorComponent, Is.InRange(0.1f, 1f), "Soft glow: some emission, not blinding");
        }

        [Test]
        public void GrowingIcicleSitsTwoMetresAlongTheAimPointingAlongIt()
        {
            var aim = new Ray(new Vector3(0f, 12f, -30f), new Vector3(0f, 0f, 1f));
            icicles.ShowGrowing(aim, 5f);

            Transform t = Growing();
            Assert.IsNotNull(t);
            Assert.IsTrue(t.gameObject.activeSelf, "Shown");
            AssertNear(new Vector3(0f, 12f, -28f), t.position, "Back end 2 m in front of the camera");
            AssertNear(aim.direction, t.forward, "Tip points along the aim");
            AssertNear(new Vector3(5f, 5f, 5f), t.localScale, "1 m mesh scaled to 5 m");
        }

        [Test]
        public void GrowingIcicleFollowsTheAimAndHidesAtZeroLength()
        {
            icicles.ShowGrowing(new Ray(Vector3.zero, Vector3.forward), 1f);
            icicles.ShowGrowing(new Ray(Vector3.zero, Vector3.right), 2f);
            AssertNear(new Vector3(2f, 0f, 0f), Growing().position, "Moved with the new aim");
            AssertNear(Vector3.right, Growing().forward, "Turned with the new aim");

            icicles.ShowGrowing(new Ray(Vector3.zero, Vector3.right), 0f);
            Assert.IsFalse(Growing().gameObject.activeSelf, "Length 0 (start of the cast) is hidden");
        }

        [Test]
        public void FiredIcicleFliesFortyMetresPerSecondAlongTheAim()
        {
            var aim = new Ray(new Vector3(0f, 12f, -30f), new Vector3(0f, 0f, 1f));
            icicles.ShowGrowing(aim, 10f);
            icicles.Fire(aim, 10f, 0f);

            Assert.IsFalse(Growing().gameObject.activeSelf, "Growing icicle hidden once it fires");
            Assert.AreEqual(1, icicles.FlyingCount);
            Transform t = FirstFlying();
            Assert.IsNotNull(t);
            AssertNear(new Vector3(0f, 12f, -28f), t.position, "Starts where it grew");
            AssertNear(new Vector3(10f, 10f, 10f), t.localScale, "Full size");

            for (int i = 0; i < 60; i++) icicles.Tick(1f / 60f);
            AssertNear(new Vector3(0f, 12f, 12f), t.position, "40 m further after 60 frames of 1/60 s");
        }

        [Test]
        public void IcicleDisappearsAfterThreeSecondsAndIsReused()
        {
            var aim = new Ray(Vector3.zero, Vector3.forward);
            icicles.Fire(aim, 1f, 0f);
            Transform first = FirstFlying();

            icicles.Tick(2.9f);
            Assert.AreEqual(1, icicles.FlyingCount, "Still flying at 2.9 s");
            Assert.IsTrue(first.gameObject.activeSelf);

            icicles.Tick(0.1f);
            Assert.AreEqual(0, icicles.FlyingCount, "Gone at 3 s");
            Assert.IsFalse(first.gameObject.activeSelf, "Hidden");

            icicles.Fire(aim, 1f, 0f);
            Assert.IsTrue(first.gameObject.activeSelf, "The same object is reused for the next shot");
            Assert.AreEqual(2, parent.transform.childCount, "Still only one growing and one flying object");
        }

        [Test]
        public void SeveralIciclesFlyAtOnce()
        {
            var aim = new Ray(Vector3.zero, Vector3.forward);
            icicles.Fire(aim, 1f, 0f);
            icicles.Tick(0.5f);
            icicles.Fire(aim, 1f, 0f);
            icicles.Tick(0.5f);
            icicles.Fire(aim, 1f, 0f);
            Assert.AreEqual(3, icicles.FlyingCount);

            icicles.Tick(2.0f); // first is now 3.0 s old
            Assert.AreEqual(2, icicles.FlyingCount, "Only the oldest has expired");
        }

        [Test]
        public void ReadoutCostLineShowsTheIcicleLength()
        {
            Assert.AreEqual("Click cost 40.0 flux   Icicle 10.00 m",
                BaselineCaster.DescribeCost(spell.FluxCostForPower(1f), spell.LengthForPower(1f)));
            Assert.AreEqual("Click cost 2.0 flux   Icicle 0.20 m",
                BaselineCaster.DescribeCost(spell.FluxCostForPower(0f), spell.LengthForPower(0f)));
        }
    }
}
