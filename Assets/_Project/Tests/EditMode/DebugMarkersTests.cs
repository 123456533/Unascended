using NUnit.Framework;
using Unascended.Magic;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the yellow hit markers (Step 2 slice 4a): size and count from the caster data file
    /// (0.3 m, 50), placed at the hit point, no collider, oldest reused, and a bright yellow
    /// unlit material (not magenta, which looks like Unity's missing-material pink).
    /// </summary>
    public class DebugMarkersTests
    {
        private const string CasterPath = "Assets/_Project/Data/Caster/BaselineCaster.asset";
        private const string MaterialPath = "Assets/_Project/Art/Materials/DebugMarker.mat";

        private GameObject parent;
        private DebugMarkers markers;
        private BaselineCasterData caster;
        private Material material;

        [SetUp]
        public void SetUp()
        {
            caster = AssetDatabase.LoadAssetAtPath<BaselineCasterData>(CasterPath);
            material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            Assert.IsNotNull(caster, CasterPath);
            Assert.IsNotNull(material, MaterialPath);
            parent = new GameObject("DebugMarkersTests");
            markers = new DebugMarkers(caster.HitMarkerSize, caster.HitMarkerMaxCount, material, parent.transform);
        }

        [TearDown]
        public void TearDown()
        {
            markers.Dispose();
            Object.DestroyImmediate(parent);
        }

        [Test]
        public void DataFileGivesThirtyCentimetresAndFifty()
        {
            Assert.AreEqual(0.3f, caster.HitMarkerSize);
            Assert.AreEqual(50, caster.HitMarkerMaxCount);
            Assert.AreEqual(50, markers.MaxCount);
        }

        [Test]
        public void MarkerIsAThirtyCentimetreCubeCentredOnTheHitWithNoCollider()
        {
            var point = new Vector3(3f, 5f, 0.25f);
            markers.Show(point);

            Assert.AreEqual(1, markers.Count);
            Assert.AreEqual(1, parent.transform.childCount);
            Transform t = parent.transform.GetChild(0);
            Assert.That(Vector3.Distance(point, t.position), Is.LessThan(1e-5f), "Centred on the hit point");

            var renderer = t.GetComponent<MeshRenderer>();
            Assert.IsNotNull(renderer);
            Assert.AreSame(material, renderer.sharedMaterial);
            Vector3 size = renderer.bounds.size;
            Assert.That(size.x, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(size.y, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(size.z, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.AreEqual(12, t.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3, "A cube: 6 faces, 12 triangles");
            Assert.IsNull(t.GetComponent<Collider>(), "Markers must not block icicles");
        }

        [Test]
        public void AtMostFiftyAndTheOldestIsReused()
        {
            for (int i = 0; i < 50; i++) markers.Show(new Vector3(i, 0f, 0f));
            Assert.AreEqual(50, markers.Count);
            Transform oldest = parent.transform.GetChild(0);
            Assert.That(oldest.position.x, Is.EqualTo(0f));

            markers.Show(new Vector3(100f, 0f, 0f));
            Assert.AreEqual(50, markers.Count, "Still 50");
            Assert.AreEqual(50, parent.transform.childCount, "No 51st object made");
            Assert.That(oldest.position.x, Is.EqualTo(100f), "The oldest moved to the new hit");
            Assert.That(parent.transform.GetChild(1).position.x, Is.EqualTo(1f), "The next oldest stays");

            markers.Show(new Vector3(101f, 0f, 0f));
            Assert.That(parent.transform.GetChild(1).position.x, Is.EqualTo(101f), "Then the next oldest is reused");
        }

        [Test]
        public void MaterialIsBrightUnlitYellowNotMagenta()
        {
            Assert.AreEqual("Universal Render Pipeline/Unlit", material.shader.name);
            Color c = material.GetColor("_BaseColor");
            Assert.That(c.r, Is.GreaterThan(0.9f), "Red high");
            Assert.That(c.g, Is.GreaterThan(0.8f), "Green high (yellow, not magenta)");
            Assert.That(c.b, Is.LessThan(0.2f), "Blue low (not magenta, not white)");
        }

        [TestCase(0f, 50)]
        [TestCase(-1f, 50)]
        [TestCase(float.NaN, 50)]
        [TestCase(float.PositiveInfinity, 50)]
        [TestCase(0.3f, 0)]
        public void BadSizeOrCountThrows(float size, int count)
        {
            Assert.Throws<System.ArgumentException>(() => new DebugMarkers(size, count, material, parent.transform));
        }
    }
}
