using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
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

        /// <summary>
        /// Everything that can be hit is drawn exactly once: by itself, or as part of the merged drawing of its body. Looks at what is
        /// switched on in the scene, not at what the tower says. Works at any moment, also while a break is still being built.
        /// Returns the number of merged drawings.
        /// </summary>
        /// <param name="compared">Merged meshes whose triangles were compared before. Each is compared in full once, then only its size.</param>
        public static int AssertEachChunkDrawnOnce(DestructibleStructure tower, HashSet<Mesh> compared, string when)
        {
            var times = new Dictionary<GameObject, int>();
            void Drawn(GameObject chunk) => times[chunk] = times.TryGetValue(chunk, out int before) ? before + 1 : 1;
            int merged = 0;
            foreach (MeshRenderer renderer in Object.FindObjectsByType<MeshRenderer>())
            {
                if (!renderer.enabled || renderer.GetComponent<MeshFilter>() == null) continue;
                if (renderer.TryGetComponent(out ImpactTarget _))
                {
                    Drawn(renderer.gameObject);
                    continue;
                }
                var body = renderer.GetComponentInParent<Rigidbody>();
                if (body == null) continue;   // an icicle or a marker
                merged++;
                CollectionAssert.Contains(tower.Bodies, body, when);
                Assert.IsFalse(renderer.TryGetComponent(out Collider _), $"Only a drawing, {when}");
                Transform t = renderer.transform;
                Assert.IsTrue(t.parent == body.transform && t.localPosition == Vector3.zero && t.localRotation == Quaternion.identity && t.localScale == Vector3.one, when);
                ImpactTarget[] chunks = body.GetComponentsInChildren<ImpactTarget>();
                Assert.Greater(chunks.Length, 1, when);
                foreach (ImpactTarget chunk in chunks)
                {
                    Transform c = chunk.transform;
                    Assert.IsTrue(c.parent == t.parent && c.localRotation == Quaternion.identity && c.localScale == Vector3.one, when);
                    Drawn(chunk.gameObject);
                }
                Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                Mesh[] own = chunks.Select(c => c.GetComponent<MeshFilter>().sharedMesh).ToArray();
                Assert.AreEqual(own.Sum(m => m.vertexCount), mesh.vertexCount, $"Still the same chunks, {when}");
                Assert.AreEqual("Stone", renderer.sharedMaterial.name);
                if (compared.Add(mesh)) AssertExactlyTheTrianglesOf(own, chunks.Select(c => c.transform.localPosition).ToArray(), mesh);
            }
            int solid = 0;
            foreach (ImpactTarget target in Object.FindObjectsByType<ImpactTarget>())
            {
                // The object of a body that just broke keeps its label until the end of the frame, with its collider off.
                if (!target.TryGetComponent(out Collider collider) || !collider.enabled) continue;
                solid++;
                Assert.IsTrue(times.TryGetValue(target.gameObject, out int count) && count == 1, $"{target.name} is drawn {count} times, {when}");
            }
            Assert.AreEqual(times.Count, solid, $"Nothing is drawn that is not there, {when}");
            foreach (LiveChunks list in new[] { tower.Live, tower.Fallen })
                for (int i = 0; i < list.Count; i++)
                {
                    GameObject go = tower.ObjectFor(list[i].Id);
                    Assert.IsTrue(go != null ? times.ContainsKey(go) : tower.IsBuilding, $"Chunk {list[i].Id} is not drawn, {when}");
                }
            Assert.AreEqual(merged, tower.MergedNow, when);
            return merged;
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
