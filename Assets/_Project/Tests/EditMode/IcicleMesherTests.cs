using System.Collections.Generic;
using NUnit.Framework;
using Unascended.Magic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the icicle mesh (Step 2 slice 3b): closed with no holes, every face pointing outward,
    /// the agreed shape (6 sides, base width 1/8 of the length, a point at the tip), and a length
    /// that matches the power at power 0, power 1 and above 1. Also checks the growth rule and that
    /// scaling the 1 m icicle (what the scene does) gives the same shape as building it at full size.
    /// </summary>
    public class IcicleMesherTests
    {
        private const string IciclePath = "Assets/_Project/Data/Spells/Icicle.asset";
        private const float Tolerance = 1e-4f;

        private NativeList<float3> vertices;
        private NativeList<float3> normals;
        private NativeList<int> triangles;

        [SetUp]
        public void SetUp()
        {
            vertices = new NativeList<float3>(64, Allocator.Temp);
            normals = new NativeList<float3>(64, Allocator.Temp);
            triangles = new NativeList<int>(128, Allocator.Temp);
        }

        [TearDown]
        public void TearDown()
        {
            vertices.Dispose();
            normals.Dispose();
            triangles.Dispose();
        }

        private static IcicleSpellData LoadIcicle()
        {
            var icicle = AssetDatabase.LoadAssetAtPath<IcicleSpellData>(IciclePath);
            Assert.IsNotNull(icicle, "Could not load " + IciclePath);
            return icicle;
        }

        private void Build(float length, int sides = 6, float widthPerLength = 0.125f)
        {
            vertices.Clear();
            normals.Clear();
            triangles.Clear();
            IcicleMesher.Append(length, widthPerLength, sides, vertices, normals, triangles);
        }

        private float3 Corner(int triangle, int k) => vertices[triangles[triangle * 3 + k]];

        private float3 FaceDirection(int triangle) =>
            math.cross(Corner(triangle, 1) - Corner(triangle, 0), Corner(triangle, 2) - Corner(triangle, 0));

        [Test]
        public void SixSidesGive24VerticesAnd10Triangles()
        {
            Build(1f);
            Assert.AreEqual(24, vertices.Length, "vertices");
            Assert.AreEqual(24, normals.Length, "normals");
            Assert.AreEqual(30, triangles.Length, "triangle indices (10 triangles)");
            Assert.AreEqual(24, IcicleMesher.VertexCount(6));
            Assert.AreEqual(10, IcicleMesher.TriangleCount(6));
        }

        [TestCase(6)]
        [TestCase(3)]
        [TestCase(8)]
        public void MeshIsClosedWithNoHoles(int sides)
        {
            // Closed and consistently wound: every edge a -> b of a triangle is matched by exactly one
            // edge b -> a of another triangle. Vertices are not shared (flat shading), so edges are
            // matched by position. Corner positions are bit-identical by construction.
            Build(10f, sides);
            var edges = new Dictionary<(float3, float3), int>();
            int triangleCount = triangles.Length / 3;
            for (int t = 0; t < triangleCount; t++)
            {
                for (int k = 0; k < 3; k++)
                {
                    var edge = (Corner(t, k), Corner(t, (k + 1) % 3));
                    edges.TryGetValue(edge, out int n);
                    edges[edge] = n + 1;
                }
            }
            foreach (KeyValuePair<(float3, float3), int> e in edges)
            {
                Assert.AreEqual(1, e.Value, $"Edge {e.Key.Item1} -> {e.Key.Item2} is used more than once");
                Assert.IsTrue(edges.TryGetValue((e.Key.Item2, e.Key.Item1), out int back) && back == 1,
                    $"Edge {e.Key.Item1} -> {e.Key.Item2} has no matching edge the other way: there is a hole " +
                    "or a flipped face");
            }
            Assert.AreEqual(IcicleMesher.TriangleCount(sides) * 3, edges.Count, "edge count");
        }

        [TestCase(6)]
        [TestCase(3)]
        [TestCase(8)]
        public void EveryFacePointsOutward(int sides)
        {
            Build(10f, sides);
            // The shape is convex, so a face points outward if it points away from a point inside.
            var inside = new float3(0f, 0f, 2.5f); // a quarter of the way up the middle line
            int triangleCount = triangles.Length / 3;
            for (int t = 0; t < triangleCount; t++)
            {
                float3 dir = FaceDirection(t);
                Assert.Greater(math.length(dir), 1e-6f, $"Triangle {t} is collapsed");
                float3 centre = (Corner(t, 0) + Corner(t, 1) + Corner(t, 2)) / 3f;
                Assert.Greater(math.dot(dir, centre - inside), 0f, $"Triangle {t} faces inward");
            }
        }

        [Test]
        public void StoredNormalsAreUnitLengthAndMatchTheirFaces()
        {
            Build(10f);
            int triangleCount = triangles.Length / 3;
            for (int t = 0; t < triangleCount; t++)
            {
                float3 expected = math.normalize(FaceDirection(t));
                for (int k = 0; k < 3; k++)
                {
                    float3 n = normals[triangles[t * 3 + k]];
                    Assert.AreEqual(1f, math.length(n), Tolerance, $"Normal length, triangle {t}");
                    Assert.Greater(math.dot(n, expected), 0.9999f, $"Normal direction, triangle {t}");
                }
            }
        }

        [Test]
        public void VolumeIsThatOfAPointedSixSidedShape()
        {
            // Adding up signed volumes only gives the right positive answer if the mesh is closed and
            // faces outward. Expected: a third of the back end's area times the length.
            // Measured from a point off the shape: from the origin (which lies in the back end's plane)
            // the back end's triangles would add nothing either way and a flipped back end would pass.
            const float length = 10f;
            Build(length);
            var from = new float3(1f, 2f, -3f);
            double volume = 0;
            int triangleCount = triangles.Length / 3;
            for (int t = 0; t < triangleCount; t++)
                volume += math.dot(Corner(t, 0) - from, math.cross(Corner(t, 1) - from, Corner(t, 2) - from)) / 6.0;

            double radius = length * 0.125 / 2.0;
            double hexagonArea = 3.0 * math.sqrt(3.0) / 2.0 * radius * radius;
            Assert.AreEqual(hexagonArea * length / 3.0, volume, 1e-4);
        }

        [Test]
        public void TipIsAPointAndBackEndIsAFlatHexagonAtTheOrigin()
        {
            Build(10f);
            int atTip = 0, onBack = 0;
            for (int v = 0; v < vertices.Length; v++)
            {
                float3 p = vertices[v];
                if (p.z == 10f)
                {
                    Assert.AreEqual(0f, p.x, Tolerance);
                    Assert.AreEqual(0f, p.y, Tolerance);
                    atTip++;
                }
                else
                {
                    Assert.AreEqual(0f, p.z, "Every other vertex is on the flat back end");
                    Assert.AreEqual(10f * 0.125f / 2f, math.length(p.xy), Tolerance, "Back corners are on one circle");
                    onBack++;
                }
            }
            Assert.AreEqual(6, atTip, "One tip vertex per side face");
            Assert.AreEqual(18, onBack);
        }

        [TestCase(0f, 0.2f)]      // hand-sized
        [TestCase(1f, 10f)]       // house-sized
        [TestCase(2f, 19.8f)]     // above 1 (owner decision)
        [TestCase(2.55f, 25.19f)] // the flux limit with the current data
        public void LengthAndWidthMatchThePowerFromTheRealData(float power, float expectedLength)
        {
            IcicleSpellData icicle = LoadIcicle();
            float length = icicle.LengthForPower(power);
            Assert.AreEqual(expectedLength, length, 1e-3f, "Data file length");

            vertices.Clear(); normals.Clear(); triangles.Clear();
            IcicleMesher.Append(length, icicle.BaseWidthPerLength, icicle.Sides, vertices, normals, triangles);

            float minZ = float.MaxValue, maxZ = float.MinValue, widest = 0f;
            for (int v = 0; v < vertices.Length; v++)
            {
                minZ = math.min(minZ, vertices[v].z);
                maxZ = math.max(maxZ, vertices[v].z);
                widest = math.max(widest, 2f * math.length(vertices[v].xy));
            }
            Assert.AreEqual(length, maxZ - minZ, length * 1e-5f, "Mesh length");
            Assert.AreEqual(length / 8f, widest, length * 1e-5f, "Back end width, corner to corner, is 1/8 of the length");
            Assert.AreEqual(IcicleMesher.VertexCount(6), vertices.Length);
        }

        [Test]
        public void ScaledOneMetreIcicleIsTheSameAsOneBuiltAtFullSize()
        {
            // The scene builds the 1 m icicle once and scales it by the length. Check that this is the
            // same shape as building it at that length.
            const float length = 19.8f;
            Build(1f);
            var scaled = new float3[vertices.Length];
            for (int v = 0; v < vertices.Length; v++) scaled[v] = vertices[v] * length;
            Build(length);
            for (int v = 0; v < vertices.Length; v++)
                Assert.That(math.distance(scaled[v], vertices[v]), Is.LessThan(1e-4f), $"Vertex {v}");
        }

        [TestCase(0f, 0f)]
        [TestCase(0.5f, 5f)]
        [TestCase(1f, 10f)]
        [TestCase(-0.2f, 0f)]
        [TestCase(1.5f, 10f)]
        public void GrowsFromNothingToFullLengthOverTheCast(float progress, float expected)
        {
            Assert.AreEqual(expected, IcicleMesher.LengthWhileGrowing(10f, progress), Tolerance);
        }

        [Test]
        public void SameInputGivesABitIdenticalMesh()
        {
            Build(7.3f);
            float3[] first = vertices.AsArray().ToArray();
            Build(7.3f);
            CollectionAssert.AreEqual(first, vertices.AsArray().ToArray());
        }

        [TestCase(2, 1f, 0.125f)]
        [TestCase(6, 0f, 0.125f)]
        [TestCase(6, float.NaN, 0.125f)]
        [TestCase(6, float.PositiveInfinity, 0.125f)]
        [TestCase(6, 1f, 0f)]
        public void BadInputThrows(int sides, float length, float widthPerLength)
        {
            Assert.Throws<System.ArgumentException>(() => Build(length, sides, widthPerLength));
        }
    }
}
