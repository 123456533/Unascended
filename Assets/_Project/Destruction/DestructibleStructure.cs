using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>What one break did. <see cref="PieceCount"/> is 0 when nothing broke.</summary>
    public readonly struct BreakResult
    {
        public readonly int PieceCount;

        /// <summary>Number of chunks in the whole structure after the break.</summary>
        public readonly int ChunksNow;

        /// <summary>Time for the whole break: cutting, meshes, colliders and scene objects.</summary>
        public readonly double Milliseconds;

        public BreakResult(int pieceCount, int chunksNow, double milliseconds)
        {
            PieceCount = pieceCount;
            ChunksNow = chunksNow;
            Milliseconds = milliseconds;
        }
    }

    /// <summary>
    /// A structure that can be broken (Step 3 slice 3b). Sits on the Tower object, keeps the list of
    /// chunks that exist now (<see cref="LiveChunks"/>) and one scene object per chunk. A hit on a whole
    /// slab swaps its object for one per piece. Pieces stay in place; falling is Step 4.
    ///
    /// Each piece is drawn slightly smaller so cracks show, but its collider has the exact shape, so
    /// a shot cannot slip through a crack.
    ///
    /// How much a hit breaks depends on its power tier and the material's hardness (slice 3c, amounts in
    /// <see cref="FractureData"/>). For now only the slab that was hit breaks, and pieces do not break again.
    /// </summary>
    public sealed class DestructibleStructure : MonoBehaviour
    {
        private readonly Dictionary<int, GameObject> objects = new Dictionary<int, GameObject>();
        private readonly List<Mesh> pieceMeshes = new List<Mesh>();
        private Material[] outsideAndInterior;
        private Material[] interiorOnly;
        private DestructibleMaterial material;
        private FractureData fracture;

        /// <summary>The chunks that exist now, or null before Init and after Release.</summary>
        public LiveChunks Live { get; private set; }

        /// <summary>Without a material or fracture data the structure stands, but hits break nothing.</summary>
        public void Init(Material outside, Material interior, DestructibleMaterial material, FractureData fracture)
        {
            Release();
            Live = new LiveChunks();
            outsideAndInterior = new[] { outside, interior };
            interiorOnly = new[] { interior };
            this.material = material;
            this.fracture = fracture;
        }

        private void OnDestroy() => Release();

        /// <summary>Frees the chunk list and the piece meshes. Safe to call twice.</summary>
        public void Release()
        {
            Live?.Dispose();
            Live = null;
            objects.Clear();
            for (int i = 0; i < pieceMeshes.Count; i++) DestroySafely(pieceMeshes[i]);
            pieceMeshes.Clear();
        }

        /// <summary>Adds a whole slab and the scene object that shows it.</summary>
        public void AddSlab(in Chunk slab, NativeArray<float3> corners, GameObject slabObject)
        {
            Live.AddSlab(slab, corners);
            objects.Add(slab.Id, slabObject);
        }

        /// <summary>The scene object of a chunk, or null if the chunk does not exist.</summary>
        public GameObject ObjectFor(int chunkId) => objects.TryGetValue(chunkId, out GameObject go) ? go : null;

        /// <summary>
        /// Records a hit and breaks the chunk that was hit. Returns true if it was recorded: floor hits
        /// and unlabelled objects are not, and break nothing.
        /// </summary>
        public static bool ApplyHit(HitLog log, ImpactTarget target, float power, int tier, Vector3 worldPoint,
            Vector3 worldDirection, out HitRecord record, out BreakResult result)
        {
            result = default;
            target = CurrentTarget(target, worldPoint);
            if (!log.TryRecord(target, power, tier, worldPoint, worldDirection, out record)) return false;
            if (target.Structure.TryGetComponent(out DestructibleStructure structure))
                structure.TryBreak(record.SlabId, record.LocalPosition, record.Tier, record.Seed, out result);
            return true;
        }

        /// <summary>
        /// When two hits land on one slab in the same frame, the first one breaks it, so the second is
        /// passed on to the piece now at that spot. Without this, records would depend on the frame rate.
        /// </summary>
        private static ImpactTarget CurrentTarget(ImpactTarget target, Vector3 worldPoint)
        {
            // "is null", not "== null": the label of a slab that just broke counts as null for Unity,
            // but its number can still be read.
            if (target is null || target.IsFloor || target.Structure == null) return target;
            if (!target.Structure.TryGetComponent(out DestructibleStructure structure)) return target;
            if (structure.Live.IndexOf(target.SlabId) >= 0) return target;

            int piece = structure.Live.PieceAt(target.SlabId, target.Structure.InverseTransformPoint(worldPoint));
            GameObject go = structure.ObjectFor(piece);
            return go != null ? go.GetComponent<ImpactTarget>() : null;
        }

        /// <summary>
        /// Breaks a whole slab around a hit (in the structure's own coordinates). Returns false, changing
        /// nothing, for pieces, missing chunks and hits too weak for the material.
        /// </summary>
        public bool TryBreak(int chunkId, float3 hit, int powerTier, uint seed, out BreakResult result)
        {
            result = default;
            if (material == null || fracture == null) return false;
            int depth = FractureData.DepthFor(powerTier, material.HardnessTier, material.Indestructible);
            if (depth < 1) return false;
            int index = Live.IndexOf(chunkId);
            if (index < 0 || Live[index].Level != ChunkLevel.Slab) return false;

            long start = Stopwatch.GetTimestamp();
            int count = Live.Break(chunkId, hit, fracture.AmountsFor(depth), seed);
            RemoveObject(chunkId);
            AddPieceObjects(Live.Count - count);
            // So raycasts made before the next physics step already see the new colliders.
            Physics.SyncTransforms();
            double milliseconds = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;

            result = new BreakResult(count, Live.Count, milliseconds);
            return true;
        }

        private void RemoveObject(int chunkId)
        {
            GameObject go = objects[chunkId];
            objects.Remove(chunkId);
            // Destroy waits until the end of the frame. Switching it off removes its collider now.
            go.SetActive(false);
            DestroySafely(go.GetComponent<MeshFilter>().sharedMesh);
            DestroySafely(go);
        }

        /// <summary>Makes an object for every chunk from this place in the list to the end.</summary>
        private void AddPieceObjects(int firstIndex)
        {
            var vertices = new NativeList<float3>(128, Allocator.Temp);
            var normals = new NativeList<float3>(128, Allocator.Temp);
            var outside = new NativeList<int>(128, Allocator.Temp);
            var interior = new NativeList<int>(128, Allocator.Temp);
            try
            {
                for (int i = firstIndex; i < Live.Count; i++)
                {
                    vertices.Clear();
                    normals.Clear();
                    outside.Clear();
                    interior.Clear();
                    ConvexMesher.Append(Live.Shapes, i, vertices, normals, outside, interior);
                    AddPieceObject(Live[i].Id, Centre(Live.Shapes, i), vertices, normals, outside, interior);
                }
            }
            finally
            {
                vertices.Dispose();
                normals.Dispose();
                outside.Dispose();
                interior.Dispose();
            }
        }

        private void AddPieceObject(int id, float3 centre, NativeList<float3> vertices,
            NativeList<float3> normals, NativeList<int> outside, NativeList<int> interior)
        {
            string pieceName = $"Piece {id:000}";

            // Collider mesh: the exact shape, around the piece's centre.
            for (int v = 0; v < vertices.Length; v++) vertices[v] -= centre;
            var exact = new Mesh { name = pieceName + " collider" };
            exact.SetVertices(vertices.AsArray());
            exact.subMeshCount = 2;
            exact.SetIndices(outside.AsArray(), MeshTopology.Triangles, 0);
            exact.SetIndices(interior.AsArray(), MeshTopology.Triangles, 1);
            pieceMeshes.Add(exact);

            // Drawn mesh: slightly smaller. One part per material, skipping an empty outside part.
            for (int v = 0; v < vertices.Length; v++) vertices[v] *= fracture.PieceDrawnScale;
            bool hasOutside = outside.Length > 0;
            var drawn = new Mesh { name = pieceName };
            drawn.SetVertices(vertices.AsArray());
            drawn.SetNormals(normals.AsArray());
            drawn.subMeshCount = hasOutside ? 2 : 1;
            if (hasOutside) drawn.SetIndices(outside.AsArray(), MeshTopology.Triangles, 0);
            drawn.SetIndices(interior.AsArray(), MeshTopology.Triangles, hasOutside ? 1 : 0);
            drawn.RecalculateBounds();
            pieceMeshes.Add(drawn);

            var go = new GameObject(pieceName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = centre;
            go.AddComponent<MeshFilter>().sharedMesh = drawn;
            go.AddComponent<MeshRenderer>().sharedMaterials = hasOutside ? outsideAndInterior : interiorOnly;
            var pieceCollider = go.AddComponent<MeshCollider>();
            pieceCollider.convex = true;
            pieceCollider.sharedMesh = exact;
            ImpactTarget.AddTo(go, id, transform);
            objects.Add(id, go);
        }

        /// <summary>Average of a chunk's corners. Always inside it.</summary>
        private static float3 Centre(in ConvexPieces shapes, int index)
        {
            ConvexPiece info = shapes.Pieces[index];
            float3 sum = float3.zero;
            for (int i = 0; i < info.CornerCount; i++) sum += shapes.Corners[info.CornerStart + i];
            return sum / info.CornerCount;
        }

        private static void DestroySafely(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
