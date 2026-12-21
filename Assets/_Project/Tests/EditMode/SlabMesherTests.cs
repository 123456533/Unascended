using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks that SlabMesher turns slabs into flat-shaded meshes (Step 1, slice 3).
    /// Pure geometry, no scene and no rendering.
    /// </summary>
    public class SlabMesherTests
    {
        // Same baseline shape as TowerBuilderTests (docs/decisions.md).
        private static TowerShape BaselineShape => new TowerShape
        {
            Height = 20f,
            OuterWidth = 6f,
            Sides = 12,
            WallThickness = 1f,
            Layers = 10,
            SlabsPerSideEvenLayers = 1,
            SlabsPerSideOddLayers = 2,
        };

        // Smallest triangle area accepted (square metres). The smallest baseline face is
        // about 0.5 m x 1 m, so anything this small means a collapsed triangle.
        private const float MinTriangleArea = 0.001f;

        private NativeList<Chunk> chunks;
        private NativeList<float3> corners;
        private NativeList<float3> vertices;
        private NativeList<float3> normals;
        private NativeList<int> triangles;

        [SetUp]
        public void SetUp()
        {
            chunks = new NativeList<Chunk>(Allocator.Persistent);
            corners = new NativeList<float3>(Allocator.Persistent);
            vertices = new NativeList<float3>(Allocator.Persistent);
            normals = new NativeList<float3>(Allocator.Persistent);
            triangles = new NativeList<int>(Allocator.Persistent);
            TowerBuilder.Build(BaselineShape, chunks, corners);
        }

        [TearDown]
        public void TearDown()
        {
            chunks.Dispose();
            corners.Dispose();
            vertices.Dispose();
            normals.Dispose();
            triangles.Dispose();
        }

        private void MeshWholeTower()
        {
            for (int i = 0; i < chunks.Length; i++)
                SlabMesher.AppendSlab(corners.AsArray(), chunks[i].CornerStart, vertices, normals, triangles);
        }

        /// <summary>
        /// A 1 x 2 x 3 m box, corners in the slab order from SlabGeometry (bottom ring 0-3, top 4-7).
        /// </summary>
        private static NativeArray<float3> MakeBox(Allocator allocator)
        {
            var box = new NativeArray<float3>(8, allocator);
            box[0] = new float3(0, 0, 0); box[1] = new float3(1, 0, 0);
            box[2] = new float3(1, 0, 3); box[3] = new float3(0, 0, 3);
            box[4] = new float3(0, 2, 0); box[5] = new float3(1, 2, 0);
            box[6] = new float3(1, 2, 3); box[7] = new float3(0, 2, 3);
            return box;
        }

        private static float3 TriangleFront(float3 a, float3 b, float3 c) => math.cross(b - a, c - a);

        /// <summary>
        /// Returns the number of triangles whose front side (Unity's drawn side) does not point
        /// away from the slab's centre, or that are too small to be real.
        /// </summary>
        private static int CountInwardTriangles(
            NativeArray<float3> verts, NativeArray<int> tris, int triStart, int triCount, float3 slabCentre)
        {
            int bad = 0;
            for (int t = triStart; t < triStart + triCount; t++)
            {
                float3 a = verts[tris[t * 3]], b = verts[tris[t * 3 + 1]], c = verts[tris[t * 3 + 2]];
                float3 front = TriangleFront(a, b, c);
                float3 middle = (a + b + c) / 3f;
                float area = math.length(front) * 0.5f;
                if (area < MinTriangleArea || math.dot(front, middle - slabCentre) <= 0f) bad++;
            }
            return bad;
        }

        // ---- Counts ----

        [Test]
        public void OneSlabHasTwentyFourVerticesAndTwelveTriangles()
        {
            SlabMesher.AppendSlab(corners.AsArray(), 0, vertices, normals, triangles);
            Assert.AreEqual(24, vertices.Length, "6 faces x 4 own vertices.");
            Assert.AreEqual(24, normals.Length, "One normal per vertex.");
            Assert.AreEqual(12 * 3, triangles.Length, "6 faces x 2 triangles x 3 indices.");
        }

        [Test]
        public void WholeTowerHasTheRightCounts()
        {
            MeshWholeTower();
            Assert.AreEqual(180 * 24, vertices.Length);
            Assert.AreEqual(180 * 24, normals.Length);
            Assert.AreEqual(180 * 12, triangles.Length / 3, "Triangle count");
            Assert.AreEqual(0, triangles.Length % 3);
        }

        [Test]
        public void EveryIndexPointsAtThatSlabsOwnVertices()
        {
            MeshWholeTower();
            for (int t = 0; t < triangles.Length; t++)
            {
                int slab = t / SlabMesher.IndicesPerSlab;
                int lo = slab * SlabMesher.VerticesPerSlab;
                Assert.That(triangles[t], Is.InRange(lo, lo + SlabMesher.VerticesPerSlab - 1),
                    $"Index {t} of slab {slab} points outside its own vertices.");
            }
        }

        // ---- Faces point outward ----

        [Test]
        public void EveryTriangleInTheTowerFacesOutward()
        {
            MeshWholeTower();
            var verts = vertices.AsArray();
            var tris = triangles.AsArray();
            for (int i = 0; i < chunks.Length; i++)
            {
                float3 centre = SlabGeometry.Centre(corners.AsArray(), chunks[i].CornerStart);
                int bad = CountInwardTriangles(verts, tris, i * SlabMesher.TrianglesPerSlab,
                    SlabMesher.TrianglesPerSlab, centre);
                Assert.AreEqual(0, bad, $"Slab {i} has {bad} triangle(s) facing inward or collapsed.");
            }
        }

        [Test]
        public void OutwardCheckCatchesAFlippedTriangle()
        {
            // Check of the check: swap two corners of one triangle so it faces inward.
            SlabMesher.AppendSlab(corners.AsArray(), 0, vertices, normals, triangles);
            float3 centre = SlabGeometry.Centre(corners.AsArray(), 0);
            Assert.AreEqual(0, CountInwardTriangles(vertices.AsArray(), triangles.AsArray(), 0, 12, centre));

            int swap = triangles[1]; triangles[1] = triangles[2]; triangles[2] = swap;
            Assert.AreEqual(1, CountInwardTriangles(vertices.AsArray(), triangles.AsArray(), 0, 12, centre));
        }

        // ---- Flat shading ----

        [Test]
        public void StoredNormalsAreUnitLengthAndMatchTheirTriangles()
        {
            MeshWholeTower();
            for (int t = 0; t < triangles.Length / 3; t++)
            {
                int i0 = triangles[t * 3], i1 = triangles[t * 3 + 1], i2 = triangles[t * 3 + 2];
                float3 actual = math.normalize(TriangleFront(vertices[i0], vertices[i1], vertices[i2]));
                foreach (int i in new[] { i0, i1, i2 })
                {
                    Assert.AreEqual(1f, math.length(normals[i]), 1e-5f, $"Normal of vertex {i} is not unit length.");
                    Assert.Greater(math.dot(normals[i], actual), 0.9999f,
                        $"Triangle {t}: vertex {i}'s normal does not match the triangle's direction.");
                }
            }
        }

        [Test]
        public void NoVertexIsSharedBetweenFaces()
        {
            // Each face owns 4 vertices; its 2 triangles may use only those 4.
            MeshWholeTower();
            for (int t = 0; t < triangles.Length / 3; t++)
            {
                int face = t / SlabMesher.TrianglesPerFace;   // counts faces across the whole tower
                int lo = face * SlabMesher.VerticesPerFace;
                for (int k = 0; k < 3; k++)
                    Assert.That(triangles[t * 3 + k], Is.InRange(lo, lo + 3),
                        $"Triangle {t} uses a vertex belonging to another face.");
            }
        }

        // ---- Known answer: a plain box ----

        [Test]
        public void BoxHasTheRightAreaAndAxisNormals()
        {
            using var box = MakeBox(Allocator.Temp);
            SlabMesher.AppendSlab(box, 0, vertices, normals, triangles);

            float area = 0f;
            for (int t = 0; t < 12; t++)
                area += 0.5f * math.length(TriangleFront(
                    vertices[triangles[t * 3]], vertices[triangles[t * 3 + 1]], vertices[triangles[t * 3 + 2]]));
            Assert.AreEqual(2f * (1f * 2f + 1f * 3f + 2f * 3f), area, 1e-4f, "Surface area of a 1 x 2 x 3 box is 22.");

            // Faces in SlabGeometry order: bottom, top, then the four sides.
            float3[] expected =
            {
                new float3(0, -1, 0), new float3(0, 1, 0), new float3(0, 0, -1),
                new float3(0, 0, 1), new float3(-1, 0, 0), new float3(1, 0, 0),
            };
            for (int f = 0; f < 6; f++)
                Assert.Less(math.distance(expected[f], normals[f * 4]), 1e-5f, $"Face {f} normal");
            Assert.AreEqual(0, CountInwardTriangles(vertices.AsArray(), triangles.AsArray(), 0, 12, new float3(0.5f, 1f, 1.5f)));
        }

        [Test]
        public void TowerSurfaceAreaMatchesTheFacesItCameFrom()
        {
            // Triangle areas should add up to the area of the slab faces, computed separately
            // from the corners as the half-length of the quad's diagonal cross product.
            MeshWholeTower();
            double meshArea = 0, faceArea = 0;
            for (int t = 0; t < triangles.Length / 3; t++)
                meshArea += 0.5 * math.length(TriangleFront(
                    vertices[triangles[t * 3]], vertices[triangles[t * 3 + 1]], vertices[triangles[t * 3 + 2]]));
            for (int i = 0; i < chunks.Length; i++)
            {
                int s = chunks[i].CornerStart;
                for (int f = 0; f < SlabGeometry.FaceCount; f++)
                {
                    int4 q = SlabGeometry.Face(f);
                    float3 d1 = corners[s + q.z] - corners[s + q.x];
                    float3 d2 = corners[s + q.w] - corners[s + q.y];
                    faceArea += 0.5 * math.length(math.cross(d1, d2));
                }
            }
            Assert.AreEqual(faceArea, meshArea, faceArea * 1e-5, "Mesh area and face area disagree.");
        }

        // ---- Determinism and appending ----

        [Test]
        public void SameInputGivesBitIdenticalMesh()
        {
            MeshWholeTower();
            using var v2 = new NativeList<float3>(Allocator.Temp);
            using var n2 = new NativeList<float3>(Allocator.Temp);
            using var t2 = new NativeList<int>(Allocator.Temp);
            for (int i = 0; i < chunks.Length; i++)
                SlabMesher.AppendSlab(corners.AsArray(), chunks[i].CornerStart, v2, n2, t2);

            Assert.AreEqual(vertices.Length, v2.Length);
            Assert.AreEqual(triangles.Length, t2.Length);
            for (int i = 0; i < vertices.Length; i++)
            {
                Assert.IsTrue(vertices[i].Equals(v2[i]), $"Vertex {i} differs.");
                Assert.IsTrue(normals[i].Equals(n2[i]), $"Normal {i} differs.");
            }
            for (int i = 0; i < triangles.Length; i++)
                Assert.AreEqual(triangles[i], t2[i], $"Index {i} differs.");
        }

        [Test]
        public void SecondSlabIndicesStartAfterTheFirst()
        {
            SlabMesher.AppendSlab(corners.AsArray(), chunks[0].CornerStart, vertices, normals, triangles);
            SlabMesher.AppendSlab(corners.AsArray(), chunks[1].CornerStart, vertices, normals, triangles);
            for (int k = 0; k < SlabMesher.IndicesPerSlab; k++)
                Assert.AreEqual(triangles[k] + SlabMesher.VerticesPerSlab, triangles[SlabMesher.IndicesPerSlab + k]);
        }
    }
}
