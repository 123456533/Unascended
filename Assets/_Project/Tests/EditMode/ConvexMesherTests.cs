using System.Collections.Generic;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the mesh data made for fracture pieces (Step 3 slice 3b): every triangle faces outward,
    /// there are no holes, and the inside and outside surfaces are kept apart. No rendering.
    /// </summary>
    public class ConvexMesherTests
    {
        private ConvexShape box;
        private ConvexPieces pieces;
        private NativeList<float3> vertices, normals;
        private NativeList<int> outside, interior;

        [SetUp]
        public void SetUp()
        {
            box = new ConvexShape(Allocator.Persistent);
            pieces = new ConvexPieces(Allocator.Persistent);
            vertices = new NativeList<float3>(Allocator.Persistent);
            normals = new NativeList<float3>(Allocator.Persistent);
            outside = new NativeList<int>(Allocator.Persistent);
            interior = new NativeList<int>(Allocator.Persistent);
            NativeArray<float3> corners = PieceChecks.Box(new float3(2f, 5f, -1f), new float3(3f, 7f, 2f));
            box.SetFromSlab(corners, 0);
            corners.Dispose();
        }

        [TearDown]
        public void TearDown()
        {
            box.Dispose();
            pieces.Dispose();
            vertices.Dispose();
            normals.Dispose();
            outside.Dispose();
            interior.Dispose();
        }

        private void MeshPiece(int piece)
        {
            vertices.Clear();
            normals.Clear();
            outside.Clear();
            interior.Clear();
            ConvexMesher.Append(pieces, piece, vertices, normals, outside, interior);
        }

        /// <summary>Twice the area of a triangle, as an arrow pointing out of its front side.</summary>
        private double3 Front(NativeList<int> triangles, int t)
        {
            double3 a = vertices[triangles[t]];
            return math.cross(vertices[triangles[t + 1]] - a, vertices[triangles[t + 2]] - a);
        }

        private double Area(NativeList<int> triangles)
        {
            double sum = 0.0;
            for (int t = 0; t < triangles.Length; t += 3) sum += math.length(Front(triangles, t)) * 0.5;
            return sum;
        }

        [Test]
        public void WholeBoxHas24VerticesAnd12OutsideTriangles()
        {
            pieces.Add(box);
            MeshPiece(0);
            Assert.AreEqual(24, vertices.Length);
            Assert.AreEqual(24, normals.Length);
            Assert.AreEqual(36, outside.Length);
            Assert.AreEqual(0, interior.Length);
            Assert.AreEqual(22.0, Area(outside), 1e-4, "1 x 2 x 3 m box");
        }

        [TestCase(2, 1u)]
        [TestCase(8, 1667532479u)]
        [TestCase(30, 645339372u)]
        public void PiecesHaveNoHolesFaceOutwardAndKeepTheirSurfacesApart(int count, uint seed)
        {
            VoronoiFracture.Fracture(box, count, seed, ref pieces);
            double outsideArea = 0.0, interiorArea = 0.0;
            for (int i = 0; i < count; i++)
            {
                MeshPiece(i);
                Assert.AreEqual(vertices.Length, normals.Length);
                Assert.Greater(interior.Length, 0, $"Piece {i} has cut faces");
                outsideArea += Area(outside);
                interiorArea += Area(interior);

                // Signed volume and edge pairs only come out right if the surface is closed and
                // every triangle faces outward.
                var edges = new Dictionary<(float3, float3), int>();
                double volume = 0.0;
                foreach (NativeList<int> list in new[] { outside, interior })
                {
                    for (int t = 0; t < list.Length; t += 3)
                    {
                        double3 front = Front(list, t);
                        if (math.length(front) > 1e-6)
                            Assert.Greater(math.dot(math.normalize(front), normals[list[t]]), 0.99, $"Piece {i}");
                        Assert.AreEqual(normals[list[t]], normals[list[t + 1]], "Flat shading");
                        Assert.AreEqual(normals[list[t]], normals[list[t + 2]], "Flat shading");
                        volume += math.dot((double3)vertices[list[t]] - vertices[0], front) / 6.0;
                        for (int k = 0; k < 3; k++)
                        {
                            var edge = (vertices[list[t + k]], vertices[list[t + (k + 1) % 3]]);
                            edges.TryGetValue(edge, out int n);
                            edges[edge] = n + 1;
                        }
                    }
                }
                Assert.AreEqual(PieceChecks.Volume(pieces, i), volume, 1e-5, $"Piece {i} volume");
                foreach (KeyValuePair<(float3, float3), int> e in edges)
                {
                    edges.TryGetValue((e.Key.Item2, e.Key.Item1), out int back);
                    Assert.AreEqual(e.Value, back, $"Piece {i} has a hole along {e.Key}");
                }
            }
            Assert.AreEqual(22.0, outsideArea, 1e-3, "The box's own surface, in the outside list");
            Assert.AreEqual(PieceChecks.Area(pieces, true), interiorArea, 1e-3, "Cut faces, in the interior list");
        }

        [Test]
        public void SecondPieceIsAddedAfterTheFirst()
        {
            VoronoiFracture.Fracture(box, 2, 1u, ref pieces);
            MeshPiece(0);
            int firstVertices = vertices.Length, firstOutside = outside.Length;
            ConvexMesher.Append(pieces, 1, vertices, normals, outside, interior);
            Assert.Greater(outside.Length, firstOutside);
            for (int t = firstOutside; t < outside.Length; t++)
                Assert.That(outside[t], Is.InRange(firstVertices, vertices.Length - 1));
        }
    }
}
