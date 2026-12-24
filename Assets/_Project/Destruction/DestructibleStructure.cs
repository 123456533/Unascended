using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>What one break did. <see cref="PieceCount"/> is 0 when nothing broke.</summary>
    public struct BreakResult
    {
        public int PieceCount;

        /// <summary>Number of chunks that broke: the one that was hit and others within reach.</summary>
        public int BrokenCount;

        /// <summary>Number of chunks in the whole structure after the break.</summary>
        public int ChunksNow;

        /// <summary>Time for the whole break so far: cutting, meshes, colliders and scene objects.</summary>
        public double Milliseconds;

        /// <summary>Number of frames that time was spread over, and the most spent in one of them.</summary>
        public int Frames;
        public double LongestFrame;
    }

    /// <summary>
    /// A structure that can be broken (Step 3 slices 3b to 3e). Sits on the Tower object, keeps the list
    /// of chunks that exist now (<see cref="LiveChunks"/>) and one scene object per chunk. A hit breaks
    /// the chunk it lands on and others within reach, and swaps their objects for one per piece. Pieces break
    /// again by the same rules until they are too small. Pieces stay in place; falling is Step 4.
    ///
    /// The hit decides everything at once: the chunk list is complete when TryBreak returns. Only making the
    /// scene objects is spread over frames, chunk by chunk, because a strong hit makes many. Until its
    /// turn a broken chunk keeps its old object, which has exactly the outline of its pieces together, so
    /// shots hit the same spots and the result does not depend on the frame rate. A piece that crosses a seam
    /// gets its object with the first of its slabs, and may overlap the old object of another for a few frames.
    /// A piece can break again before it ever got an object: then the old object is swapped for the newest pieces.
    ///
    /// Small pieces are drawn slightly smaller so cracks show. Large leftovers still look like part of the wall
    /// and are drawn at full size, so the slab edges around them do not show. Every collider has the exact
    /// shape, so a shot cannot slip through a crack. Amounts come from <see cref="FractureData"/>.
    /// </summary>
    public sealed class DestructibleStructure : MonoBehaviour
    {
        private readonly Dictionary<int, GameObject> objects = new Dictionary<int, GameObject>();
        private readonly HashSet<Mesh> pieceMeshes = new HashSet<Mesh>();
        private readonly List<int> waiting = new List<int>();   // broken chunks that still have their old object
        private NativeList<int> brokenIds;
        private NativeList<int> pieceIds;   // working space
        private int workFrame = -1;
        private double workMilliseconds;   // spent in frame workFrame
        private BreakResult lastBreak;
        private Material[] outsideAndInterior;
        private Material[] interiorOnly;
        private DestructibleMaterial material;
        private FractureData fracture;
        private DestructionBudgets budgets;

        /// <summary>The chunks that exist now, or null before Init and after Release.</summary>
        public LiveChunks Live { get; private set; }

        /// <summary>Without a material, fracture data or budgets the structure stands, but hits break nothing.</summary>
        public void Init(Material outside, Material interior, DestructibleMaterial material, FractureData fracture,
            DestructionBudgets budgets)
        {
            Release();
            Live = new LiveChunks();
            brokenIds = new NativeList<int>(32, Allocator.Persistent);
            pieceIds = new NativeList<int>(32, Allocator.Persistent);
            outsideAndInterior = new[] { outside, interior };
            interiorOnly = new[] { interior };
            this.material = material;
            this.fracture = fracture;
            this.budgets = budgets;
        }

        private void OnDestroy() => Release();

        /// <summary>Frees the chunk list and the piece meshes. Safe to call twice.</summary>
        public void Release()
        {
            Live?.Dispose();
            Live = null;
            if (brokenIds.IsCreated) brokenIds.Dispose();
            if (pieceIds.IsCreated) pieceIds.Dispose();
            waiting.Clear();
            lastBreak = default;
            objects.Clear();
            foreach (Mesh mesh in pieceMeshes) DestroySafely(mesh);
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
        /// A chunk that is already broken can still be hit: by a second shot in the same frame, or while its
        /// pieces wait for their objects. The hit is passed on to the piece now at that spot. Without this,
        /// records would depend on the frame rate.
        /// </summary>
        private static ImpactTarget CurrentTarget(ImpactTarget target, Vector3 worldPoint)
        {
            // "is null", not "== null": the label of a slab that just broke counts as null for Unity,
            // but its number can still be read.
            if (target is null || target.IsFloor || target.Structure == null) return target;
            if (!target.Structure.TryGetComponent(out DestructibleStructure structure)) return target;
            if (structure.Live.IndexOf(target.SlabId) >= 0) return target;

            int piece = structure.Live.PieceAt(target.SlabId, target.Structure.InverseTransformPoint(worldPoint));
            structure.EnsureObject(piece);
            GameObject go = structure.ObjectFor(piece);
            return go != null ? go.GetComponent<ImpactTarget>() : null;
        }

        /// <summary>
        /// Breaks a chunk and others within reach (hit in the structure's own coordinates). Returns false,
        /// changing nothing, for missing chunks, hits too weak for the material, and when everything in reach is
        /// too small to break.
        /// </summary>
        public bool TryBreak(int chunkId, float3 hit, int powerTier, uint seed, out BreakResult result)
        {
            result = default;
            if (material == null || fracture == null || budgets == null) return false;
            int depth = FractureData.DepthFor(powerTier, material.HardnessTier, material.Indestructible);
            if (depth < 1) return false;
            if (Live.IndexOf(chunkId) < 0) return false;

            long start = Stopwatch.GetTimestamp();
            EnsureObject(chunkId);
            int count = Live.BreakAround(chunkId, hit, fracture.AmountsFor(depth), fracture.GrazeDepth,
                budgets.SmallestToBreak, seed, brokenIds);
            if (count == 0) return false;
            // One without an object comes from a chunk that is still waiting, and is covered by that one's turn.
            for (int i = 0; i < brokenIds.Length; i++)
                if (brokenIds[i] != chunkId && objects.ContainsKey(brokenIds[i])) waiting.Add(brokenIds[i]);
            // The chunk that was hit goes first and right away, so a hit shows at once.
            if (Live.IndexOf(chunkId) < 0) SwapForPieces(chunkId);
            Physics.SyncTransforms();
            lastBreak = new BreakResult { PieceCount = count, BrokenCount = brokenIds.Length, ChunksNow = Live.Count };
            AddWork(start);

            result = lastBreak;
            return true;
        }

        /// <summary>The latest break. Its times grow until every piece has its object.</summary>
        public BreakResult LastBreak => lastBreak;

        /// <summary>Number of broken chunks still waiting to be swapped for their pieces.</summary>
        public int WaitingCount => waiting.Count;

        private void Update() => ContinueBuilding(Time.frameCount);

        /// <summary>
        /// Swaps waiting chunks for their pieces until this frame's time is used up, counting what hits already
        /// used in the same frame. A new frame always does at least one, so it finishes even on a slow computer.
        /// </summary>
        public void ContinueBuilding(int frame)
        {
            while (waiting.Count > 0 && (frame != workFrame || workMilliseconds < fracture.BuildMillisecondsPerFrame))
                SwapNextWaiting(frame);
        }

        /// <summary>Swaps every waiting chunk now, however long it takes.</summary>
        public void FinishBuilding()
        {
            while (waiting.Count > 0) SwapNextWaiting(Time.frameCount);
        }

        private void SwapNextWaiting(int frame)
        {
            long start = Stopwatch.GetTimestamp();
            SwapForPieces(waiting[0]);
            // So raycasts made before the next physics step already see the new colliders.
            Physics.SyncTransforms();
            AddWork(start, frame);
        }

        private void AddWork(long start) => AddWork(start, Time.frameCount);

        private void AddWork(long start, int frame)
        {
            double milliseconds = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            if (frame != workFrame) workMilliseconds = 0.0;
            if (frame != workFrame || lastBreak.Frames == 0) lastBreak.Frames++;
            workFrame = frame;
            workMilliseconds += milliseconds;
            lastBreak.Milliseconds += milliseconds;
            lastBreak.LongestFrame = math.max(lastBreak.LongestFrame, workMilliseconds);
        }

        /// <summary>Makes sure a chunk that exists has its object now, by swapping the old one it comes from.</summary>
        private void EnsureObject(int chunkId)
        {
            if (objects.ContainsKey(chunkId)) return;
            for (int i = 0; i < waiting.Count; i++)
            {
                Live.PiecesOf(waiting[i], pieceIds);
                if (!pieceIds.AsArray().Contains(chunkId)) continue;
                SwapForPieces(waiting[i]);
                Physics.SyncTransforms();
                return;
            }
        }

        private void SwapForPieces(int brokenId)
        {
            using var timing = BreakMarkers.Objects.Auto();
            waiting.Remove(brokenId);
            RemoveObject(brokenId);
            Live.PiecesOf(brokenId, pieceIds);
            AddPieceObjects(pieceIds);
        }

        private void RemoveObject(int chunkId)
        {
            GameObject go = objects[chunkId];
            objects.Remove(chunkId);
            // Destroy waits until the end of the frame. Switching it off removes its collider now.
            go.SetActive(false);
            // A slab uses one mesh for both. A piece has two.
            Mesh drawn = go.GetComponent<MeshFilter>().sharedMesh, exact = go.GetComponent<MeshCollider>().sharedMesh;
            pieceMeshes.Remove(drawn);
            pieceMeshes.Remove(exact);
            DestroySafely(drawn);
            if (exact != drawn) DestroySafely(exact);
            DestroySafely(go);
        }

        /// <summary>Makes an object for each of these pieces that has none yet.</summary>
        private void AddPieceObjects(NativeList<int> ids)
        {
            var vertices = new NativeList<float3>(128, Allocator.Temp);
            var normals = new NativeList<float3>(128, Allocator.Temp);
            var outside = new NativeList<int>(128, Allocator.Temp);
            var interior = new NativeList<int>(128, Allocator.Temp);
            try
            {
                foreach (int id in ids)
                {
                    if (objects.ContainsKey(id)) continue;   // made with another slab it comes from
                    int i = Live.IndexOf(id);
                    vertices.Clear();
                    normals.Clear();
                    outside.Clear();
                    interior.Clear();
                    ConvexMesher.Append(Live.Shapes, i, vertices, normals, outside, interior);
                    AddPieceObject(id, Centre(Live.Shapes, i), Live[i].PartOfWall ? 1f : fracture.PieceDrawnScale, vertices, normals, outside, interior);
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

        private void AddPieceObject(int id, float3 centre, float drawnScale, NativeList<float3> vertices,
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

            // Drawn mesh: slightly smaller, except leftovers. One part per material, skipping an empty outside part.
            for (int v = 0; v < vertices.Length; v++) vertices[v] *= drawnScale;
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
