using System.Collections.Generic;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the saved BaselineTest scene (Step 1, slice 4): it holds one TowerSpawner at the
    /// origin with its data and materials linked, and the Main Camera sees the whole tower.
    /// Opens the scene alongside the current one, never saves it, and closes it afterwards.
    /// </summary>
    public class BaselineSceneTests
    {
        private const string ScenePath = "Assets/Scenes/BaselineTest.unity";
        private const string TowerPath = "Assets/_Project/Data/Towers/BaselineTower.asset";
        private const string SlabMaterialPath = "Assets/_Project/Art/Materials/Stone.mat";
        private const string StoneImagePath = "Assets/_Project/Art/Textures/StoneColours.png";
        private const string FloorMaterialPath = "Assets/_Project/Art/Materials/FloorPlaceholder.mat";
        private const string ControlsPath = "Assets/_Project/Core/BaselineControls.inputactions";
        private const string CasterPath = "Assets/_Project/Data/Caster/BaselineCaster.asset";
        private const string TiersPath = "Assets/_Project/Data/Tiers/PowerTiers.asset";
        private const string IciclePath = "Assets/_Project/Data/Spells/Icicle.asset";
        private const string IcicleMaterialPath = "Assets/_Project/Art/Materials/IcicleIce.mat";
        private const string MarkerMaterialPath = "Assets/_Project/Art/Materials/DebugMarker.mat";

        private const string FracturePath = "Assets/_Project/Data/Fracture/BaselineFracture.asset";
        private const string SavePath = "Assets/_Project/Data/Saves/BaselineSave.asset";

        private Scene scene;
        private TowerSpawner spawner;

        [SetUp]
        public void SetUp()
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            var found = new List<TowerSpawner>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                found.AddRange(root.GetComponentsInChildren<TowerSpawner>(true));
            }
            Assert.That(found.Count, Is.EqualTo(1), "Expected exactly one TowerSpawner in " + ScenePath);
            spawner = found[0];
        }

        [TearDown]
        public void TearDown()
        {
            if (spawner != null) spawner.Clear();
            if (scene.IsValid()) EditorSceneManager.CloseScene(scene, true);
        }

        [Test]
        public void SpawnerIsAtOriginWithDataAndMaterialsLinked()
        {
            Assert.That(spawner.transform.position, Is.EqualTo(Vector3.zero));

            var so = new SerializedObject(spawner);
            Assert.That(so.FindProperty("tower").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<TowerData>(TowerPath)), "Tower");
            Assert.That(so.FindProperty("slabMaterial").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>(SlabMaterialPath)), "Slab Material");
            Assert.That(so.FindProperty("floorMaterial").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>(FloorMaterialPath)), "Floor Material");
            // One material draws both colours of stone, from its image (draw-call slice D2).
            var stone = (Material)so.FindProperty("slabMaterial").objectReferenceValue;
            Assert.That(stone.GetTexture("_BaseMap"), Is.Not.Null.And.SameAs(AssetDatabase.LoadAssetAtPath<Texture2D>(StoneImagePath)), "Its image");
            Assert.That(stone.GetColor("_BaseColor"), Is.EqualTo(Color.white), "White, so the image keeps its colours");
            Assert.That(stone.GetTextureScale("_BaseMap"), Is.EqualTo(Vector2.one), "The image is not shifted or repeated");
            Assert.That(stone.GetTextureOffset("_BaseMap"), Is.EqualTo(Vector2.zero), "The image is not shifted or repeated");
            Assert.That(so.FindProperty("fracture").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<FractureData>(FracturePath)), "Fracture");
            Assert.That(so.FindProperty("budgets").objectReferenceValue, Is.SameAs(
                AssetDatabase.LoadAssetAtPath<DestructionBudgets>("Assets/_Project/Data/Budgets/BaselineBudgets.asset")), "Budgets");
            Assert.That(so.FindProperty("floorSize").vector2Value, Is.EqualTo(new Vector2(40f, 40f)), "Floor Size");
            Assert.That(so.FindProperty("floorThickness").floatValue, Is.EqualTo(1f), "Floor Thickness");
        }

        [TestCase(16f / 9f)]
        [TestCase(4f / 3f)]
        public void MainCameraSeesTheWholeTower(float aspect)
        {
            Camera cam = FindMainCamera();
            cam.aspect = aspect;
            spawner.Spawn();

            // Every corner of the box around all slab renderers must land inside the picture.
            Bounds b = default;
            bool first = true;
            foreach (Renderer r in spawner.TowerRoot.GetComponentsInChildren<Renderer>())
            {
                if (first) { b = r.bounds; first = false; }
                else b.Encapsulate(r.bounds);
            }
            Assert.That(first, Is.False, "Tower has no renderers");

            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    (i & 1) == 0 ? b.min.x : b.max.x,
                    (i & 2) == 0 ? b.min.y : b.max.y,
                    (i & 4) == 0 ? b.min.z : b.max.z);
                Vector3 v = cam.WorldToViewportPoint(corner);
                Assert.That(v.z, Is.GreaterThan(cam.nearClipPlane).And.LessThan(cam.farClipPlane), "Depth of " + corner);
                Assert.That(v.x, Is.InRange(0f, 1f), "Left-right of " + corner);
                Assert.That(v.y, Is.InRange(0f, 1f), "Up-down of " + corner);
            }
        }

        [Test]
        public void SceneHasOneCasterWithControlsDataAndTiersLinked()
        {
            var found = new List<BaselineCaster>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                found.AddRange(root.GetComponentsInChildren<BaselineCaster>(true));
            }
            Assert.That(found.Count, Is.EqualTo(1), "Expected exactly one BaselineCaster in " + ScenePath);
            Assert.That(found[0].enabled && found[0].gameObject.activeSelf, Is.True, "Caster is switched on");

            var so = new SerializedObject(found[0]);
            Assert.That(so.FindProperty("controls").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath)), "Controls");
            Assert.That(so.FindProperty("caster").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<BaselineCasterData>(CasterPath)), "Caster");
            Assert.That(so.FindProperty("tiers").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<PowerTierTable>(TiersPath)), "Tiers");
            Assert.That(so.FindProperty("spell").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<IcicleSpellData>(IciclePath)), "Spell");
            Assert.That(so.FindProperty("icicleMaterial").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>(IcicleMaterialPath)), "Icicle Material");
            Assert.That(so.FindProperty("markerMaterial").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>(MarkerMaterialPath)), "Marker Material");
            Assert.That(so.FindProperty("save").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<BaselineSaveData>(SavePath)), "Save");
        }

        [Test]
        public void FloorHitConsoleLineIsTheAgreedText()
        {
            Assert.AreEqual("floor hit (not recorded)", BaselineCaster.FloorHitMessage);
        }

        private Camera FindMainCamera()
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.CompareTag("MainCamera") && root.TryGetComponent(out Camera cam)) return cam;
            }
            Assert.Fail("No Main Camera in " + ScenePath);
            return null;
        }
    }
}
