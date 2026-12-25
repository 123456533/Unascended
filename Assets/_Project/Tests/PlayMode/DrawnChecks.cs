using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>Checks on what is drawn (draw-call slice D3), shared by the EditMode and the PlayMode tests.</summary>
    public static class DrawnChecks
    {
        /// <summary>
        /// The merged mesh has exactly the triangles of these chunks: each one once, none missing and none extra, in the same
        /// place to the last bit, with the same colour and direction. Whatever order they are in.
        /// </summary>
        public static void AssertExactlyTheTrianglesOf(IReadOnlyList<Mesh> chunks, IReadOnlyList<Vector3> places, Mesh merged)
        {
            var expected = new Dictionary<(Vector3, Vector3, Vector3, Vector2), List<Vector3>>();
            int count = 0;
            for (int i = 0; i < chunks.Count; i++)
                foreach ((var key, Vector3 normal) in Triangles(chunks[i], places[i]))
                {
                    if (!expected.TryGetValue(key, out List<Vector3> normals)) expected.Add(key, normals = new List<Vector3>());
                    normals.Add(normal);
                    count++;
                }
            Assert.AreEqual(1, merged.subMeshCount);
            Assert.AreEqual(3 * count, merged.GetIndexCount(0), "Number of triangles");
            foreach ((var key, Vector3 normal) in Triangles(merged, Vector3.zero))
            {
                if (!expected.TryGetValue(key, out List<Vector3> normals)) Assert.Fail($"A triangle of no chunk, at {key.Item1}");
                int match = normals.FindIndex(n => Vector3.Distance(n, normal) < 1e-5f);
                Assert.GreaterOrEqual(match, 0, "Drawn twice, or facing another way");
                normals.RemoveAt(match);
            }
            Assert.IsTrue(expected.Values.All(n => n.Count == 0), "A triangle is missing");
            Bounds bounds = merged.bounds;
            bounds.Expand(1e-3f);
            Assert.IsTrue(merged.vertices.All(bounds.Contains), "Unity would stop drawing it while it is still in view");
        }

        /// <summary>Every triangle, starting at its first corner in some fixed order, so only the winding matters.</summary>
        private static IEnumerable<((Vector3, Vector3, Vector3, Vector2) key, Vector3 normal)> Triangles(Mesh mesh, Vector3 place)
        {
            Vector3[] corners = mesh.vertices, normals = mesh.normals;
            Vector2[] colours = mesh.uv;
            int[] triangles = mesh.triangles;
            Assert.AreEqual(corners.Length, normals.Length, mesh.name);
            Assert.AreEqual(corners.Length, colours.Length, mesh.name);
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                Assert.IsTrue(normals[a] == normals[b] && normals[a] == normals[c] && colours[a] == colours[b] && colours[a] == colours[c], "Flat and in one colour");
                // Adding 0 turns -0 into 0, which would otherwise count as another place.
                Vector3 Place(int v) => corners[v] + place + Vector3.zero;
                yield return ((Place(a), Place(b), Place(c), colours[a]), normals[a]);
            }
        }
    }
}
