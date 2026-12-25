using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// Draws the baseline tower and its floor in the scene (Step 1 slice 4 of
    /// docs/design/baseline-test.md). When Play starts, it reads the tower data, builds the slabs
    /// with <see cref="TowerBuilder"/>, meshes each one with <see cref="SlabMesher"/>, and makes one
    /// GameObject per slab under a "Tower" parent, plus one floor object.
    ///
    /// Each slab object sits at its slab's centre and its mesh is stored relative to that centre,
    /// so later physics can spin a piece around its own middle.
    ///
    /// Slice 4a (Step 2): each slab gets a convex MeshCollider built from its own mesh (a slab is
    /// convex, so the collider is exactly its shape), and the floor gets a BoxCollider of its size.
    /// Each collider has an <see cref="ImpactTarget"/> next to it naming its slab number, or the floor.
    /// No Rigidbody: the tower does not move yet.
    ///
    /// Step 3 slice 3b: the Tower object gets a <see cref="DestructibleStructure"/>, which swaps a slab that
    /// is hit for its pieces. Step 4 slice 4a2: it also lets fall what the floor no longer holds up.
    ///
    /// Runs once at start, not every frame, so the small allocations here are fine.
    /// </summary>
    public sealed class TowerSpawner : MonoBehaviour
    {
        [Tooltip("The tower to build (Data/Towers/BaselineTower).")]
        [SerializeField] private TowerData tower;

        [Tooltip("Render material for all stone, whole and broken (Art/Materials/Stone). Its image holds both colours.")]
        [SerializeField] private Material slabMaterial;

        // Not used since draw-call slice D2: one material draws both colours. Kept only because the setup of some tests still fills it
        // in, which the owner wanted unchanged in that slice (Revisit list in docs/decisions.md).
        [HideInInspector, SerializeField] private Material interiorMaterial;

        [Tooltip("Render material for the floor (placeholder, darker than the stone).")]
        [SerializeField] private Material floorMaterial;

        [Tooltip("Floor size in metres along X and Z. Temporary: moves into a data file later (docs/decisions.md).")]
        [SerializeField] private Vector2 floorSize = new Vector2(40f, 40f);

        [Tooltip("Floor thickness in metres. The floor's top is at y = 0, where the tower stands.")]
        [SerializeField] private float floorThickness = 1f;

        [Tooltip("How much hits break, by strength (Data/Fracture/BaselineFracture).")]
        [SerializeField] private FractureData fracture;

        [Tooltip("Limits, such as the size at which pieces stop breaking (Data/Budgets/BaselineBudgets).")]
        [SerializeField] private DestructionBudgets budgets;

        private readonly List<Mesh> spawnedMeshes = new List<Mesh>();

        /// <summary>Parent object of all slab objects, or null before spawning.</summary>
        public Transform TowerRoot { get; private set; }

        /// <summary>The breakable tower: its current chunks and their objects. Null before spawning.</summary>
        public DestructibleStructure Structure { get; private set; }

        /// <summary>The floor object, or null before spawning.</summary>
        public Transform Floor { get; private set; }

        /// <summary>Number of whole slabs made by the last spawn or load.</summary>
        public int SlabCount { get; private set; }

        private void Start()
        {
            Spawn();
            WarmUp();
        }

        private void OnDestroy() => Clear();

        /// <summary>
        /// Removes anything spawned before, then builds the tower and floor. Safe to call again.
        /// </summary>
        public void Spawn()
        {
            Clear();

            if (tower == null)
            {
                Debug.LogError("TowerSpawner: no tower data set. Drag BaselineTower into the Tower field.", this);
                return;
            }
            if (slabMaterial == null) Debug.LogWarning("TowerSpawner: no slab material set. Stone will draw pink.", this);
            if (floorMaterial == null) Debug.LogWarning("TowerSpawner: no floor material set. The floor will draw pink.", this);

            if (fracture == null) Debug.LogWarning("TowerSpawner: no fracture data set. Hits will break nothing.", this);
            if (budgets == null) Debug.LogWarning("TowerSpawner: no budgets set. Hits will break nothing.", this);

            SpawnTower();
            SpawnFloor();

            // Tell the physics system where the new colliders are now, so raycasts made before the
            // next physics step (and in Edit mode tests, where physics never steps) see them.
            Physics.SyncTransforms();
        }

        /// <summary>Name of the tower's data file. A save must be of the same one (Step 6 slice 6d).</summary>
        public string StructureName => tower != null ? tower.name : "";

        /// <summary>What a save stores of the tower as it stands now (Step 6). Needs a spawned tower.</summary>
        /// <param name="hits">Only its counters are saved, not the hits.</param>
        public StructureSnapshot TakeSnapshot(HitLog hits) =>
            StructureSnapshot.Take(Structure.Live, Structure.Holds, StructureName, hits.SaveSeed, hits.NextNumber);

        /// <summary>
        /// Replaces the tower with the one from a save, directly from its chunks and attachments. The caller goes on with the
        /// save's hit counters. All debris goes with the old tower, and none
        /// comes back (owner decision 2026-12-24).
        /// </summary>
        public void Load(StructureSnapshot snapshot)
        {
            Clear();
            MakeStructure();
            Structure.AddSaved(snapshot);
            foreach (SavedChunk chunk in snapshot.chunks) if (chunk.level == (int)ChunkLevel.Slab) SlabCount++;
            SpawnFloor();
            Physics.SyncTransforms();
        }

        private void MakeStructure()
        {
            var root = new GameObject("Tower");
            TowerRoot = root.transform;
            TowerRoot.SetParent(transform, false);
            Structure = root.AddComponent<DestructibleStructure>();
            Structure.Init(slabMaterial, tower.Material, fracture, budgets);
            Structure.Height = tower.Height;
            Structure.GivesWayInNextFrame = Application.isPlaying;
        }

        /// <summary>
        /// Practice breaks before the first picture is drawn (Step 3 slice 3f1). C# code is compiled the first time it
        /// runs, which made the first real break freeze the game for about 100 ms. Breaks the tower as strongly as
        /// possible, once whole and once where it is already broken, then builds it again from scratch. Nothing is
        /// recorded and no chunk numbers are used up, so real hits give the same pieces as without this.
        /// </summary>
        public void WarmUp()
        {
            if (Structure == null || fracture == null || budgets == null || tower.Material == null) return;
            PractiseChecks(out _, out _);
            Spawn();
            Practise();
            Spawn();
        }

        /// <summary>The practice of <see cref="WarmUp"/>. Leaves the tower broken. Only separate so tests can look at it.</summary>
        public void Practise()
        {
            int strongest = tower.Material.HardnessTier + fracture.DepthCount - 1;
            int slab = SlabCount / 2;
            float3 spot = Structure.ObjectFor(slab).transform.localPosition;
            if (!Structure.TryBreak(slab, spot, strongest, 1u, out _)) return;   // indestructible: nothing to practise
            Structure.FinishBuilding();
            // The small pieces fell, so the second hit goes to a leftover beside the hole.
            LiveChunks live = Structure.Live;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                if (live[i].Level == ChunkLevel.Slab) continue;
                spot = Structure.ObjectFor(live[i].Id).transform.localPosition;
                if (Structure.TryBreak(live[i].Id, spot, strongest, 2u, out _, new Evaporation(1f, 0.5f))) break;
            }
            Structure.FinishBuilding();
            // And one on something that fell (Step 4 slice 4b).
            for (int i = 0; i < Structure.Fallen.Count; i++)
            {
                int id = Structure.Fallen[i].Id;
                if (Structure.TryBreak(id, Structure.Fallen.Shapes.Corners[Structure.Fallen.Shapes.Pieces[i].CornerStart], strongest, 3u, out _)) break;
            }
            Structure.FinishBuilding();
            // And a whole hit, with its shove (slice 4f). The list of hits is only for this.
            int last = live[live.Count - 1].Id;
            Transform chunk = Structure.ObjectFor(last).transform;
            DestructibleStructure.ApplyHit(new HitLog(1u), chunk.GetComponent<ImpactTarget>(), 1f, strongest, chunk.position,
                Vector3.forward, out _, out _, 1f, 1f, new Evaporation(1f, 0.5f));
            Structure.FinishBuilding();
            // And removing debris (Step 5 slice 5f): one more break while no bodies are allowed, so all of them go, old and new.
            Structure.MostBodies = 0;
            for (int i = 0; i < live.Count; i++)
            {
                if (live[i].Level != ChunkLevel.Slab) continue;
                spot = Structure.ObjectFor(live[i].Id).transform.localPosition;
                if (Structure.TryBreak(live[i].Id, spot, strongest, 5u, out _)) break;
            }
            Structure.FinishBuilding();
            Structure.WarmUpDissolving();
            // And large cracks, through everything that stands.
            using (var cracked = new NativeList<int>(Allocator.Temp))
                Structure.Live.SplitWide(0, fracture.MostSplitParts, fracture.GrazeDepth, budgets.SmallestToBreak, 4u, cracked);
        }

        /// <summary>
        /// Practice for load-bearing failure (slice L4), on a whole tower. Takes slabs away as if they had never been there, so that
        /// the upper part loses its balance, and then the lower part gets too heavy for what is left under it. Everything that
        /// follows in the frame of a real collapse is practised with it. Leaves the tower broken.
        /// </summary>
        /// <param name="tipped">Number of parts that lost their balance.</param>
        /// <param name="gaveWay">Number of overloaded pillars.</param>
        public void PractiseChecks(out int tipped, out int gaveWay)
        {
            TowerShape shape = TowerShape.FromData(tower);
            // Just under half of the sides stay, all next to each other. The hit is at the top.
            int cut = shape.Layers * 2 / 3;
            tipped = HitWithout(shape, cut, side => side >= (shape.Sides - 1) / 2, shape.Layers - 1).TippedCount;
            // Two pillars on opposite sides stay.
            gaveWay = HitWithout(shape, 0, side => side % (shape.Sides / 2) != 0, cut / 2).GaveWayCount;
        }

        /// <summary>Takes some sides of a layer away, then hits the first slab of another layer as weakly as still breaks it.</summary>
        private BreakResult HitWithout(in TowerShape shape, int layer, System.Predicate<int> isGone, int hitLayer)
        {
            int FirstSlab(in TowerShape s, int of)
            {
                int first = 0;
                for (int l = 0; l < of; l++) first += s.Sides * s.SlabsPerSide(l);
                return first;
            }
            int perSide = shape.SlabsPerSide(layer), start = FirstSlab(shape, layer);
            using var gone = new NativeList<int>(Allocator.Temp);
            for (int i = 0; i < shape.Sides * perSide; i++)
            {
                if (!isGone(i / perSide) || Structure.Live.IndexOf(start + i) < 0) continue;
                gone.Add(start + i);
                Structure.ObjectFor(start + i).SetActive(false);
            }
            Structure.Live.Remove(gone.AsArray());
            int target = FirstSlab(shape, hitLayer);
            GameObject slab = Structure.ObjectFor(target);
            if (slab == null) return default;
            Structure.TryBreak(target, slab.transform.localPosition, tower.Material.HardnessTier, 6u, out _);
            Structure.FinishBuilding();
            return Structure.LastHitBreak;
        }

        /// <summary>Destroys the spawned objects and their meshes.</summary>
        public void Clear()
        {
            // Not "!= null": when Play stops, the object may already be gone but still needs releasing.
            if (!ReferenceEquals(Structure, null)) Structure.Release();
            Structure = null;
            RemoveNow(TowerRoot);
            RemoveNow(Floor);
            for (int i = 0; i < spawnedMeshes.Count; i++)
            {
                if (spawnedMeshes[i] != null) DestroySafely(spawnedMeshes[i]);
            }
            spawnedMeshes.Clear();
            TowerRoot = null;
            Floor = null;
            SlabCount = 0;
        }

        private void SpawnTower()
        {
            TowerShape shape = TowerShape.FromData(tower);
            var chunks = new NativeList<Chunk>(shape.TotalSlabCount, Allocator.Temp);
            var corners = new NativeList<float3>(shape.TotalSlabCount * SlabGeometry.CornerCount, Allocator.Temp);
            var vertices = new NativeList<float3>(SlabMesher.VerticesPerSlab, Allocator.Temp);
            var normals = new NativeList<float3>(SlabMesher.VerticesPerSlab, Allocator.Temp);
            var triangles = new NativeList<int>(SlabMesher.IndicesPerSlab, Allocator.Temp);
            var colours = new NativeArray<float2>(SlabMesher.VerticesPerSlab, Allocator.Temp);
            for (int v = 0; v < colours.Length; v++) colours[v] = StoneColours.Outside;   // a whole slab has no broken faces
            try
            {
                TowerBuilder.Build(shape, chunks, corners);
                NativeArray<float3> cornerArray = corners.AsArray();

                MakeStructure();

                for (int i = 0; i < chunks.Length; i++)
                {
                    Chunk chunk = chunks[i];
                    float3 centre = SlabGeometry.Centre(cornerArray, chunk.CornerStart);
                    vertices.Clear();
                    normals.Clear();
                    triangles.Clear();
                    SlabMesher.AppendSlab(cornerArray, chunk.CornerStart, vertices, normals, triangles);

                    Mesh mesh = MakeMesh($"Slab {chunk.Id:000}", vertices, normals, triangles, centre);
                    mesh.SetUVs(0, colours);
                    GameObject slab = MakeObject($"Slab {chunk.Id:000}", TowerRoot, centre, mesh, slabMaterial);

                    // Convex: PhysX wraps the mesh's 8 corners, which for a convex slab is the slab itself.
                    var slabCollider = slab.AddComponent<MeshCollider>();
                    slabCollider.convex = true;
                    slabCollider.sharedMesh = mesh;
                    ImpactTarget.AddTo(slab, chunk.Id, TowerRoot);
                    Structure.AddSlab(chunk, cornerArray, slab);
                }
                Structure.FindAttachments();
                SlabCount = chunks.Length;
            }
            finally
            {
                chunks.Dispose();
                corners.Dispose();
                vertices.Dispose();
                normals.Dispose();
                triangles.Dispose();
                colours.Dispose();
            }
        }

        private void SpawnFloor()
        {
            if (!(floorSize.x > 0f) || !(floorSize.y > 0f) || !(floorThickness > 0f))
            {
                Debug.LogError("TowerSpawner: floor size and thickness must be above 0. No floor made.", this);
                return;
            }

            float hx = floorSize.x * 0.5f;
            float hz = floorSize.y * 0.5f;
            float bottom = -floorThickness;

            // A box is a slab with square corners, so the slab mesher can mesh it too.
            // Corner order follows SlabGeometry: a loop around the bottom, then the same loop on top.
            var corners = new NativeArray<float3>(SlabGeometry.CornerCount, Allocator.Temp);
            var vertices = new NativeList<float3>(SlabMesher.VerticesPerSlab, Allocator.Temp);
            var normals = new NativeList<float3>(SlabMesher.VerticesPerSlab, Allocator.Temp);
            var triangles = new NativeList<int>(SlabMesher.IndicesPerSlab, Allocator.Temp);
            try
            {
                corners[0] = new float3(-hx, bottom, -hz);
                corners[1] = new float3(hx, bottom, -hz);
                corners[2] = new float3(hx, bottom, hz);
                corners[3] = new float3(-hx, bottom, hz);
                corners[4] = new float3(-hx, 0f, -hz);
                corners[5] = new float3(hx, 0f, -hz);
                corners[6] = new float3(hx, 0f, hz);
                corners[7] = new float3(-hx, 0f, hz);

                float3 centre = SlabGeometry.Centre(corners, 0);
                SlabMesher.AppendSlab(corners, 0, vertices, normals, triangles);
                Mesh mesh = MakeMesh("Floor", vertices, normals, triangles, centre);
                GameObject floor = MakeObject("Floor", transform, centre, mesh, floorMaterial);
                // The object sits at the floor's centre, so the box is centred on it.
                floor.AddComponent<BoxCollider>().size = new Vector3(floorSize.x, floorThickness, floorSize.y);
                ImpactTarget.AddTo(floor, ImpactTarget.FloorId, null);
                Floor = floor.transform;
            }
            finally
            {
                corners.Dispose();
                vertices.Dispose();
                normals.Dispose();
                triangles.Dispose();
            }
        }

        /// <summary>Copies mesh lists into a Unity mesh, with positions made relative to <paramref name="centre"/>.</summary>
        private Mesh MakeMesh(string meshName, NativeList<float3> vertices, NativeList<float3> normals,
            NativeList<int> triangles, float3 centre)
        {
            for (int v = 0; v < vertices.Length; v++) vertices[v] -= centre;

            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(vertices.AsArray());
            mesh.SetNormals(normals.AsArray());
            mesh.SetIndices(triangles.AsArray(), MeshTopology.Triangles, 0);
            mesh.RecalculateBounds();
            spawnedMeshes.Add(mesh);
            return mesh;
        }

        private static GameObject MakeObject(string objectName, Transform parent, float3 localPosition,
            Mesh mesh, Material material)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>Destroy waits until the end of the frame. Switching off removes colliders and drawing now.</summary>
        private static void RemoveNow(Transform target)
        {
            if (target == null) return;
            target.gameObject.SetActive(false);
            DestroySafely(target.gameObject);
        }

        private static void DestroySafely(Object target)
        {
            // Destroy waits until the end of the frame and only works in Play mode.
            // Edit mode (including tests) needs DestroyImmediate.
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
