using System;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unascended.Magic
{
    /// <summary>
    /// Small temporary cubes that mark where icicles hit (Step 2 slice 4a), to help the Play check.
    /// Owner decisions: about 0.3 m wide, bright yellow (not magenta, which looks like Unity's
    /// missing-material pink), at most 50 at a time with the oldest reused. Size and count come
    /// from the caster data file.
    ///
    /// Markers have no collider, so icicles fly through them. Objects are made the first time
    /// they are needed and then reused, so nothing is made or destroyed per frame after that.
    /// Test-only debug aid, not game art.
    /// </summary>
    public sealed class DebugMarkers : IDisposable
    {
        private readonly GameObject[] markers;
        private readonly Material material;
        private readonly Transform parent;
        private readonly Mesh cubeMesh;
        private readonly float size;
        private int next;
        private int count;

        public DebugMarkers(float size, int maxCount, Material material, Transform parent)
        {
            if (!(size > 0f) || float.IsInfinity(size))
                throw new ArgumentException($"Marker size {size} must be above 0 and finite.", nameof(size));
            if (maxCount < 1)
                throw new ArgumentException($"Marker count {maxCount} must be at least 1.", nameof(maxCount));
            this.size = size;
            this.material = material;
            this.parent = parent;
            markers = new GameObject[maxCount];
            cubeMesh = BuildUnitCube();
        }

        /// <summary>Most markers shown at once.</summary>
        public int MaxCount => markers.Length;

        /// <summary>Markers shown now (up to <see cref="MaxCount"/>).</summary>
        public int Count => count;

        /// <summary>Shows a marker centred on <paramref name="point"/>. When all are in use, the oldest moves here.</summary>
        public void Show(Vector3 point)
        {
            GameObject go = markers[next];
            if (go == null)
            {
                go = new GameObject($"Hit marker {next}");
                go.transform.SetParent(parent, false);
                go.transform.localScale = new Vector3(size, size, size);
                go.AddComponent<MeshFilter>().sharedMesh = cubeMesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
                markers[next] = go;
                count++;
            }
            go.transform.position = point;
            next = (next + 1) % markers.Length;
        }

        /// <summary>Destroys every marker and the shared cube mesh.</summary>
        public void Dispose()
        {
            for (int i = 0; i < markers.Length; i++)
            {
                DestroySafely(markers[i]);
                markers[i] = null;
            }
            count = 0;
            next = 0;
            DestroySafely(cubeMesh);
        }

        /// <summary>A 1 m cube centred on the origin, meshed like a slab (flat faces).</summary>
        private static Mesh BuildUnitCube()
        {
            var corners = new NativeArray<float3>(SlabGeometry.CornerCount, Allocator.Temp);
            var vertices = new NativeList<float3>(SlabMesher.VerticesPerSlab, Allocator.Temp);
            var normals = new NativeList<float3>(SlabMesher.VerticesPerSlab, Allocator.Temp);
            var triangles = new NativeList<int>(SlabMesher.IndicesPerSlab, Allocator.Temp);
            try
            {
                // Same corner order as SlabGeometry: a loop around the bottom, then the same loop on top.
                corners[0] = new float3(-0.5f, -0.5f, -0.5f);
                corners[1] = new float3(0.5f, -0.5f, -0.5f);
                corners[2] = new float3(0.5f, -0.5f, 0.5f);
                corners[3] = new float3(-0.5f, -0.5f, 0.5f);
                corners[4] = new float3(-0.5f, 0.5f, -0.5f);
                corners[5] = new float3(0.5f, 0.5f, -0.5f);
                corners[6] = new float3(0.5f, 0.5f, 0.5f);
                corners[7] = new float3(-0.5f, 0.5f, 0.5f);
                SlabMesher.AppendSlab(corners, 0, vertices, normals, triangles);

                var mesh = new Mesh { name = "Hit marker cube (1 m)" };
                mesh.SetVertices(vertices.AsArray());
                mesh.SetNormals(normals.AsArray());
                mesh.SetIndices(triangles.AsArray(), MeshTopology.Triangles, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
            finally
            {
                corners.Dispose();
                vertices.Dispose();
                normals.Dispose();
                triangles.Dispose();
            }
        }

        private static void DestroySafely(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }
    }
}
