using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// The colours of stone come from a tiny image that every face points into (draw-call slice D2). Checks the image, how it is
    /// imported, and the colour of every face the game draws: whole slabs, broken and fallen pieces, and debris that splits before
    /// it dissolves. No rendering: whether it looks right is checked by eye in Play mode.
    /// </summary>
    public class StoneColoursTests
    {
        private const string ImagePath = "Assets/_Project/Art/Textures/StoneColours.png";

        [Test]
        public void TheImageHasTheTwoStoneColours()
        {
            var image = new Texture2D(1, 1);
            Assert.IsTrue(image.LoadImage(File.ReadAllBytes(ImagePath)));
            Assert.AreEqual(StoneColours.Count, image.width);
            Assert.AreEqual(1, image.height);
            // The colours of the two materials used before, rounded to the 256 steps an image has.
            AssertColour(new Color(0.62f, 0.6f, 0.56f), image, StoneColours.Outside);
            AssertColour(new Color(0.46f, 0.43f, 0.39f), image, StoneColours.Interior);
            Object.DestroyImmediate(image);
        }

        private static void AssertColour(Color expected, Texture2D image, float2 place)
        {
            float across = place.x * image.width, up = place.y * image.height;
            Assert.AreEqual(0.5f, math.frac(across), 1e-6f, "The middle of the square");
            Assert.AreEqual(0.5f, math.frac(up), 1e-6f, "The middle of the square");
            Color found = image.GetPixel((int)across, (int)up);
            for (int i = 0; i < 3; i++) Assert.AreEqual(expected[i], found[i], 0.51f / 255f);
        }

        /// <summary>So Unity shows exactly these colours and never mixes them (owner, 2026-12-25).</summary>
        [Test]
        public void TheImageIsImportedWithoutMixingOrChangingColours()
        {
            var image = AssetDatabase.LoadAssetAtPath<Texture2D>(ImagePath);
            Assert.IsNotNull(image, ImagePath);
            Assert.AreEqual(FilterMode.Point, image.filterMode);
            Assert.AreEqual(1, image.mipmapCount, "No smaller versions");
            Assert.AreEqual(TextureWrapMode.Clamp, image.wrapMode);
            Assert.AreEqual(StoneColours.Count, image.width);
            Assert.AreEqual(1, image.height);
            var importer = (TextureImporter)AssetImporter.GetAtPath(ImagePath);
            Assert.IsTrue(importer.sRGBTexture, "Colours, not numbers");
            Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression);
        }

        [Test]
        public void EveryFaceOfAWholeTowerHasTheOutsideColour()
        {
            using var tower = new TestTower();
            foreach (GameObject go in tower.Chunks().Select(c => c.go))
                Assert.IsTrue(go.GetComponent<MeshFilter>().sharedMesh.uv.All(c => StoneColours.Outside.Equals((float2)c)) &&
                              go.GetComponent<MeshFilter>().sharedMesh.uv.Length == 24, go.name);
        }

        /// <summary>On standing and fallen pieces, after hits on whole slabs, on pieces and on fallen bodies, and after loading.</summary>
        [Test]
        public void EveryFaceOfEveryPieceHasTheRightColour()
        {
            using var tower = new TestTower();
            DestructibleStructure s = tower.Spawner.Structure;
            for (int hit = 0; hit < 6; hit++)
            {
                int id = hit == 5 ? s.Fallen[0].Id : s.Live[s.Live.Count - 1 - 7 * hit].Id;
                LiveChunks list = hit == 5 ? s.Fallen : s.Live;
                float3 spot = list.Shapes.Corners[list.Shapes.Pieces[list.IndexOf(id)].CornerStart];
                Assert.IsTrue(s.TryBreak(id, spot, 4, HitSeed.For(12345u, hit), out _), $"Hit {hit}");
                s.FinishBuilding();
            }
            Assert.Greater(s.Fallen.Count, 20);
            AssertColours(tower);

            var log = new HitLog(12345u);
            StructureSnapshot saved = tower.Spawner.TakeSnapshot(log);
            tower.Spawner.Load(saved);
            Assert.AreEqual(0, tower.Spawner.Structure.Fallen.Count);
            AssertColours(tower);
        }

        private static void AssertColours(TestTower tower)
        {
            int outside = 0, interior = 0, slabs = 0;
            foreach ((LiveChunks list, int i, GameObject go) in tower.Chunks())
            {
                Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
                if (list[i].Level == ChunkLevel.Slab)
                {
                    Assert.IsTrue(mesh.uv.Length == mesh.vertexCount && mesh.uv.All(c => StoneColours.Outside.Equals((float2)c)), go.name);
                    slabs++;
                }
                else AssertColours(mesh, list.Shapes, i, go.name, ref outside, ref interior);
            }
            Assert.Greater(slabs, 0);
            Assert.Greater(outside, 20);
            Assert.Greater(interior, 100);
        }

        /// <summary>Finds the face each triangle belongs to by where it is and which way it points, not by the order the code makes them in.</summary>
        private static void AssertColours(Mesh mesh, in ConvexPieces shapes, int index, string name, ref int outside, ref int interior)
        {
            Vector2[] colours = mesh.uv;
            Vector3[] normals = mesh.normals;
            Assert.AreEqual(mesh.vertexCount, colours.Length, name);
            ConvexPiece info = shapes.Pieces[index];
            foreach (int v in mesh.triangles)
            {
                var match = new List<bool>();
                for (int f = 0; f < info.FaceCount; f++)
                {
                    ConvexFace face = shapes.Faces[info.FaceStart + f];
                    if (math.all(face.Normal == (float3)normals[v])) match.Add(face.Interior);
                }
                Assert.Greater(match.Count, 0, name);
                if (match.Distinct().Count() > 1) continue;   // an old and a new face in exactly the same direction
                Assert.AreEqual(match[0] ? StoneColours.Interior : StoneColours.Outside, (float2)colours[v], name);
                if (match[0]) interior++; else outside++;
            }
        }

        [Test]
        public void EveryFaceOfSplittingDebrisHasTheRightColour()
        {
            using var splitter = new DissolveSplitter(new DissolveSplit(2f, 4, 3, 0.15f, 200), 0.5f, (a, b, c) => { });
            var box = new ConvexShape(Allocator.Temp);
            var pieces = new ConvexPieces(Allocator.Temp);
            NativeArray<float3> corners = PieceChecks.Box(float3.zero, new float3(20f));
            box.SetFromSlab(corners, 0);
            pieces.Add(box);
            Assert.IsTrue(splitter.TryAdd(pieces, 0, Pose.identity, default));
            splitter.Tick(0.16f);   // into 4 x 4 pieces
            splitter.Draw(null, null);   // builds the meshes
            int outside = 0, interior = 0, count = 0;
            foreach ((Mesh mesh, ConvexPieces shape) in splitter.Drawn())
            {
                AssertColours(mesh, shape, 0, "Splitting piece", ref outside, ref interior);
                count++;
            }
            Assert.AreEqual(16, count);
            Assert.Greater(outside, 0);
            Assert.Greater(interior, 0);
            pieces.Dispose();
            corners.Dispose();
            box.Dispose();
        }

        /// <summary>A real tower from the real data files.</summary>
        private sealed class TestTower : System.IDisposable
        {
            public readonly TowerSpawner Spawner;

            public TestTower()
            {
                Spawner = new GameObject("StoneColoursTests tower").AddComponent<TowerSpawner>();
                var so = new SerializedObject(Spawner);
                foreach ((string field, string file) in new[]
                    { ("tower", "Towers/BaselineTower"), ("fracture", "Fracture/BaselineFracture"), ("budgets", "Budgets/BaselineBudgets") })
                    so.FindProperty(field).objectReferenceValue = AssetDatabase.LoadMainAssetAtPath($"Assets/_Project/Data/{file}.asset");
                so.ApplyModifiedPropertiesWithoutUndo();
                Spawner.Spawn();
            }

            public IEnumerable<(LiveChunks list, int index, GameObject go)> Chunks()
            {
                foreach (LiveChunks list in new[] { Spawner.Structure.Live, Spawner.Structure.Fallen })
                    for (int i = 0; i < list.Count; i++) yield return (list, i, Spawner.Structure.ObjectFor(list[i].Id));
            }

            public void Dispose()
            {
                Spawner.Clear();
                Object.DestroyImmediate(Spawner.gameObject);
            }
        }
    }
}
