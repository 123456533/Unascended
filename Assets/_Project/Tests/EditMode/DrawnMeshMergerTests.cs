using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Unascended.Tests
{
    /// <summary>The merged drawn mesh of several chunks (draw-call slice D3): exactly their triangles, colours and sizes.</summary>
    public class DrawnMeshMergerTests
    {
        private GameObject host;
        private DestructibleStructure tower;
        private FractureData fracture;
        private readonly List<Mesh> made = new List<Mesh>();

        /// <summary>A real tower after a strong hit, so there are whole slabs, large leftovers and small pieces.</summary>
        [SetUp]
        public void SetUp()
        {
            T Load<T>(string file) where T : Object => AssetDatabase.LoadAssetAtPath<T>($"Assets/_Project/Data/{file}.asset");
            fracture = Load<FractureData>("Fracture/BaselineFracture");
            host = new GameObject("DrawnMeshMergerTests tower");
            var spawner = host.AddComponent<TowerSpawner>();
            var so = new SerializedObject(spawner);
            so.FindProperty("tower").objectReferenceValue = Load<TowerData>("Towers/BaselineTower");
            so.FindProperty("fracture").objectReferenceValue = fracture;
            so.FindProperty("budgets").objectReferenceValue = Load<DestructionBudgets>("Budgets/BaselineBudgets");
            so.FindProperty("slabMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Stone.mat");
            so.FindProperty("floorMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/FloorPlaceholder.mat");
            so.ApplyModifiedPropertiesWithoutUndo();
            spawner.Spawn();
            tower = spawner.Structure;
            Assert.IsTrue(tower.TryBreak(90, tower.ObjectFor(90).transform.localPosition, 4, 7u, out _));
            tower.FinishBuilding();
        }

        [TearDown]
        public void TearDown()
        {
            host.GetComponent<TowerSpawner>().Clear();
            Object.DestroyImmediate(host);
            foreach (Mesh mesh in made) Object.DestroyImmediate(mesh);
            made.Clear();
        }

        private Mesh Merge(List<Mesh> meshes, List<Vector3> places)
        {
            Mesh merged = DrawnMeshMerger.Merge("Merged", meshes, places);
            made.Add(merged);
            return merged;
        }

        /// <summary>The drawn meshes and places of everything in a list.</summary>
        private void Collect(LiveChunks list, out List<Mesh> meshes, out List<Vector3> places)
        {
            GameObject[] objects = Enumerable.Range(0, list.Count).Select(i => tower.ObjectFor(list[i].Id)).ToArray();
            meshes = objects.Select(go => go.GetComponent<MeshFilter>().sharedMesh).ToList();
            places = objects.Select(go => go.transform.localPosition).ToList();
        }

        [Test]
        public void HasExactlyTheTrianglesOfItsChunks()
        {
            foreach (LiveChunks list in new[] { tower.Live, tower.Fallen })
            {
                Collect(list, out List<Mesh> meshes, out List<Vector3> places);
                Assert.Greater(meshes.Count, 20);
                Vector3[][] before = meshes.Select(m => m.vertices).ToArray();
                Mesh merged = Merge(meshes, places);
                DrawnChecks.AssertExactlyTheTrianglesOf(meshes, places, merged);
                Assert.AreEqual(IndexFormat.UInt16, merged.indexFormat);
                for (int i = 0; i < meshes.Count; i++) CollectionAssert.AreEqual(before[i], meshes[i].vertices, "The chunks keep their own mesh");
            }
        }

        [Test]
        public void TheCheckItselfNoticesAMissingADoubleAndAMovedChunk()
        {
            Collect(tower.Fallen, out List<Mesh> meshes, out List<Vector3> places);
            void AssertNoticed(System.Action<List<Mesh>, List<Vector3>> change)
            {
                var otherMeshes = meshes.ToList();
                var otherPlaces = places.ToList();
                change(otherMeshes, otherPlaces);
                Mesh merged = Merge(otherMeshes, otherPlaces);
                Assert.That(() => DrawnChecks.AssertExactlyTheTrianglesOf(meshes, places, merged), Throws.InstanceOf<AssertionException>());
            }
            AssertNoticed((m, p) => { m.RemoveAt(3); p.RemoveAt(3); });
            AssertNoticed((m, p) => { m.Add(m[3]); p.Add(p[3]); });
            AssertNoticed((m, p) => { m[3] = m[4]; p[3] = p[4]; });
            AssertNoticed((m, p) => p[3] += 0.001f * Vector3.up);
        }

        /// <summary>Checked against the shapes in the chunk list, not against the chunks' own meshes.</summary>
        [Test]
        public void PartsOfTheWallAreFullSizeAndSmallPieces98Percent()
        {
            LiveChunks list = tower.Live;
            Collect(list, out List<Mesh> meshes, out List<Vector3> places);
            int[] ids = Enumerable.Range(0, list.Count).ToArray();
            int[] full = ids.Where(i => list[i].Level != ChunkLevel.Slab && list[i].PartOfWall).ToArray();
            Assert.Greater(full.Length, 3);
            AssertSizes(list, full, meshes, places, 1f);

            Collect(tower.Fallen, out meshes, out places);
            int[] small = Enumerable.Range(0, tower.Fallen.Count).Where(i => !tower.Fallen[i].PartOfWall).ToArray();
            Assert.Greater(small.Length, 10);
            Assert.AreEqual(0.98f, fracture.PieceDrawnScale, 1e-6f);
            AssertSizes(tower.Fallen, small, meshes, places, 0.98f);
        }

        private void AssertSizes(LiveChunks list, int[] indices, List<Mesh> meshes, List<Vector3> places, float scale)
        {
            // The pieces that fell are bodies of their own, spread out here so their places can't be mixed up.
            Vector3[] corners = Merge(indices.Select(i => meshes[i]).ToList(), indices.Select((_, n) => 100f * n * Vector3.right).ToList()).vertices;
            int next = 0;
            for (int n = 0; n < indices.Length; n++)
            {
                ConvexPiece info = list.Shapes.Pieces[indices[n]];
                float3 centre = float3.zero;
                for (int c = 0; c < info.CornerCount; c++) centre += list.Shapes.Corners[info.CornerStart + c] / info.CornerCount;
                for (int f = 0; f < info.FaceCount; f++)
                {
                    ConvexFace face = list.Shapes.Faces[info.FaceStart + f];
                    for (int k = 0; k < face.LoopCount; k++, next++)
                    {
                        float3 exact = list.Shapes.Corners[info.CornerStart + list.Shapes.Loops[face.LoopStart + k]] - centre;
                        Assert.Less(math.distance(scale * exact + new float3(100f * n, 0f, 0f), corners[next]), 1e-3f, $"Chunk {list[indices[n]].Id}");
                    }
                }
            }
            Assert.AreEqual(corners.Length, next);
        }

        [Test]
        public void MoreCornersThanSmallNumbersCanCountStillComeOutRight()
        {
            Collect(tower.Live, out List<Mesh> meshes, out List<Vector3> places);
            int one = meshes.Sum(m => m.vertexCount), copies = 65535 / one + 2;
            var many = new List<Mesh>();
            var spread = new List<Vector3>();
            for (int n = 0; n < copies; n++)
            {
                many.AddRange(meshes);
                spread.AddRange(places.Select(p => p + 20f * n * Vector3.right));
            }
            Mesh merged = Merge(many, spread);
            Assert.AreEqual(copies * one, merged.vertexCount);
            Assert.AreEqual(IndexFormat.UInt32, merged.indexFormat);
            DrawnChecks.AssertExactlyTheTrianglesOf(many, spread, merged);
        }
    }
}
