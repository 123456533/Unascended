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

        /// <summary>Number of chunks still standing after the break. What fell is not counted.</summary>
        public int ChunksNow;

        /// <summary>Number of chunks that fell, and how many of them are in the biggest group.</summary>
        public int FallenCount, LargestFall;

        /// <summary>When something that fell was hit: how many bodies it is now. 0 for a hit on the structure.</summary>
        public int BodiesNow;

        /// <summary>When it broke by landing: how strongly, from 1. 0 for a hit.</summary>
        public int LandingDepth;

        /// <summary>Number of pieces that dissolved (slice 4e), and their volume in cubic metres.</summary>
        public int EvaporatedCount;
        public double EvaporatedVolume;

        /// <summary>Number of pieces that broke off but dissolved because they were too small (Step 5 slice 5d). Not in the counts of what fell.</summary>
        public int TooSmallCount;

        /// <summary>
        /// Number of overloaded chunks that gave way under the weight above them (load-bearing failure, slice L1). What broke because
        /// of them is also in <see cref="BrokenCount"/> and <see cref="PieceCount"/>.
        /// </summary>
        public int GaveWayCount;

        /// <summary>Number of parts that lost their balance and tip over (slice L3). They are in the counts of what fell too.</summary>
        public int TippedCount;

        /// <summary>At how many spots they cracked (slice L2), into how many pieces, and how many chunks came loose whole.</summary>
        public PillarBreakResult Pillars;

        /// <summary>How many parts large cracks split the body into (slice 4d). 0 or 1: none.</summary>
        public int LargeParts;

        /// <summary>Time for the whole break so far: cutting, meshes, colliders and scene objects.</summary>
        public double Milliseconds;

        /// <summary>Number of frames that time was spread over, and the most spent in one of them.</summary>
        public int Frames;
        public double LongestFrame;
    }

    /// <summary>How much debris there is now (Step 5 slice 5a). A body is one object that Unity's physics moves.</summary>
    public struct DebrisCount
    {
        /// <summary>Bodies, resting ones included, and how many of them are moving (Unity has not put them to rest).</summary>
        public int Bodies, Moving;

        /// <summary>Chunks in all those bodies together. A big group is one body with many chunks.</summary>
        public int Chunks;
    }

    /// <summary>Debris that dissolved instead of staying (Step 5 slice 5d). What spells evaporate is not counted here.</summary>
    public struct DissolvedDebris
    {
        public int Chunks;

        /// <summary>Cubic metres.</summary>
        public double Volume;
    }

    /// <summary>
    /// A structure that can be broken (Step 3 slices 3b to 3e). Sits on the Tower object, keeps the list
    /// of chunks that exist now (<see cref="LiveChunks"/>) and one scene object per chunk. A hit breaks
    /// the chunk it lands on and others within reach, and swaps their objects for one per piece. Pieces break
    /// again by the same rules until they are too small.
    ///
    /// After a break, everything the floor no longer holds up falls (Step 4 slice 4a2): each connected group as one
    /// rigid body, each small loose piece on its own. It leaves the chunk list at the hit. Loose pieces are slippery, or
    /// they would stay wedged and big groups would jam on them. A hit also shoves the loose pieces around it, with the
    /// momentum (weight times speed) of the projectile.
    /// The bodies are let go only when every piece has its object: before that, new pieces would overlap
    /// old objects and be thrown apart. Hard landings break them again (slice 4c, DestructibleStructure.Landing.cs).
    ///
    /// What still hangs together must also carry its own weight (load-bearing failure, slice L1, <see cref="LoadCheck"/>). An
    /// overloaded pillar cracks like from a hit (<see cref="PillarBreak"/>) and the part above it falls, within the same hit. Only hits ask this, never
    /// loading, and debris lying on the structure adds no weight: how it lands is not repeatable.
    /// It must also keep its balance (slice L3, <see cref="BalanceCheck"/>): a part whose center of mass is not over what
    /// holds it lets go there and tips over.
    ///
    /// What fell breaks by the same rules (Step 4 slice 4b). It is kept in a second chunk list, <see cref="Fallen"/>, with
    /// the shapes where they were before they fell. A hit on a moved and turned body is turned back to there, so all the
    /// breaking code is shared and a hit record says exactly which spot was hit. Pieces ride along on their body until all have
    /// their objects. Then what no longer holds together goes on as separate bodies, each with the speed it had as
    /// part of the whole. Bodies that went over the edge of the floor are removed.
    ///
    /// There are never more bodies than <see cref="MostBodies"/> (Step 5 slice 5b). All bodies are made in one place,
    /// <see cref="LetGo"/>, which makes room first (<see cref="DebrisCap"/>). This only touches what fell, never what stands.
    /// Removed debris dissolves into particles (slice 5d, <see cref="DissolveEffect"/>). Single pieces under the smallest size
    /// (<see cref="DestructionBudgets.MinChunkSize"/>) dissolve as they break off and never become bodies.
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
    /// A fallen body of several chunks is drawn as one mesh while nothing happens to it (slice D3, DestructibleStructure.Merging.cs),
    /// and so is each section of what stands (slice D4, DestructibleStructure.Sections.cs).
    /// </summary>
    public sealed partial class DestructibleStructure : MonoBehaviour
    {
        private readonly Dictionary<int, GameObject> objects = new Dictionary<int, GameObject>();
        private readonly HashSet<Mesh> pieceMeshes = new HashSet<Mesh>();
        private readonly List<int> waiting = new List<int>();   // broken chunks that still have their old object
        private NativeList<int> brokenIds;
        private NativeList<int> pieceIds;   // working space
        private NativeList<int> splitIds;   // working space
        private NativeList<int> removedIds;   // chunks of bodies that are removed together
        private bool removeTogether;
        private ConvexPieces evaporated;
        private float3 breakPoint;          // of the latest break, among the shapes
        private int tooSmallCount;          // of the latest look at what broke off
        private bool wakeAround;            // something too small dissolved, and its old object may still be there
        private readonly List<FallenBody> tooSmall = new List<FallenBody>();   // working space
        private ConvexPieces dissolvedShapes;   // working space
        private DissolveEffect dissolving;      // draws removed debris, null until there is some
        private float evaporatedWeight;     // of the latest break, each piece counted less the further away, like in ApplyBlows

        // One thing that fell: chunks that hold on to each other, or one loose piece.
        private sealed class FallenBody
        {
            public int Number;             // LiveChunk.Body of its chunks
            public bool Loose;             // one small piece knocked loose by a hit
            public bool Slippery;          // for a loose piece: whether it starts slippery
            public Rigidbody Rb;           // null until it is let go
            public LandingSensor Sensor;   // on the same object
            public FallenBody Source;      // until then: the body it splits off from, or null for the structure
            public Vector3 Centre;         // where the Rigidbody's origin is among the shapes in the chunk list
            public bool Gone;              // everything it was made of is in other bodies now, or was removed
            public float Mass;             // kilograms, worked out when it is let go or splits
            public readonly List<int> Chunks = new List<int>();
            public GameObject Merged;      // draws all chunks at once (slice D3), or null while each draws itself
            public float MergeAt;          // earliest time for that
            public bool Tips;             // it lost its balance (see NoteTipping)

            // How it moved just before it split, in world coordinates.
            public Vector3 Velocity, Turning, BalancePoint;
        }

        // The shove of one hit, in world coordinates. Waits until the pieces it knocked loose have bodies.
        private struct Blow
        {
            public Vector3 Point, Direction;
            public float Mass, Speed, Reach;
            public float Absorbed;        // weight that takes a share of the force but does not fly: pieces that dissolved
            public FallenBody Carrier;    // when set, Point is among the shapes in the chunk list and moves along with this body
            public FallenBody[] Targets;  // what is left of the falling or fallen body that was hit, or null for the structure
        }

        private Attachments holds;
        private NativeList<int> fallIds;   // working space
        private NativeList<int2> fallGroups;   // working space
        private Attachments fallenHolds;
        private LoadCheck load;
        private BalanceCheck balance;
        private NativeList<int> tooHeavy, pillars, pillarsBroken, tipping, crushed;   // working space
        private readonly Dictionary<int, FallenBody> fallenBodies = new Dictionary<int, FallenBody>();
        private readonly List<FallenBody> falling = new List<FallenBody>();     // wait for their Rigidbody
        private readonly List<FallenBody> splitting = new List<FallenBody>();   // have one, and lost or swapped chunks
        private readonly List<FallenBody> remains = new List<FallenBody>();     // of the body hit last, without loose pieces
        private int nextBody = 1;
        private readonly List<Rigidbody> bodies = new List<Rigidbody>();
        private readonly List<Rigidbody> looseBodies = new List<Rigidbody>();
        private readonly List<Blow> blows = new List<Blow>();
        private readonly List<Rigidbody> shoved = new List<Rigidbody>();   // working space
        private readonly List<CapCandidate> candidates = new List<CapCandidate>();   // working space
        private readonly List<int> tooMany = new List<int>();   // working space
        private PhysicsMaterial slippery;

        // A loose piece that is still slippery.
        private struct SlipperyPiece
        {
            public Rigidbody Body;
            public Vector3 Start;       // where it was let go
            public float SecondsAway;   // since it got far enough from there
            public float SecondsStuck;  // since it was let go or last tugged, while still close to there
            public int Tugs;
            public Vector3 Shot;        // direction of the hit that knocked it loose, zero if that hit had no force
        }

        private readonly List<SlipperyPiece> slipperyPieces = new List<SlipperyPiece>();
        private Transform fallenRoot;
        private int workFrame = -1;
        private double workMilliseconds;   // spent in frame workFrame
        private BreakResult lastBreak, lastHitBreak;

        // The second half of a hit on the structure: what is too heavy or off balance now still has to give way.
        private struct GivingWay
        {
            public bool Waits;
            public uint Seed;
            public int Blow;   // place in blows of this hit's shove, if it has one
        }

        private GivingWay giving;
        private Material stone;   // draws every chunk, old and new faces (StoneColours)
        private DestructibleMaterial material;
        private FractureData fracture;
        private DestructionBudgets budgets;

        /// <summary>The chunks that exist now, or null before Init and after Release.</summary>
        public LiveChunks Live { get; private set; }

        /// <summary>
        /// Everything that fell and still exists, with the shapes where they were before they fell. Null like <see cref="Live"/>.
        /// </summary>
        public LiveChunks Fallen { get; private set; }

        /// <summary>Without a material, fracture data or budgets the structure stands, but hits break nothing.</summary>
        public void Init(Material stone, DestructibleMaterial material, FractureData fracture,
            DestructionBudgets budgets)
        {
            Release();
            Live = new LiveChunks();
            Fallen = LiveChunks.ForFallen();
            brokenIds = new NativeList<int>(32, Allocator.Persistent);
            pieceIds = new NativeList<int>(32, Allocator.Persistent);
            splitIds = new NativeList<int>(64, Allocator.Persistent);
            removedIds = new NativeList<int>(256, Allocator.Persistent);
            evaporated = new ConvexPieces(Allocator.Persistent);
            dissolvedShapes = new ConvexPieces(Allocator.Persistent);
            this.stone = stone;
            this.material = material;
            this.fracture = fracture;
            this.budgets = budgets;
            MostBodies = budgets != null ? budgets.MaxLivePhysicsChunks : 0;
            sectionHeight = fracture != null ? fracture.MergeSectionHeight : 0f;
            fallIds = new NativeList<int>(256, Allocator.Persistent);
            fallGroups = new NativeList<int2>(64, Allocator.Persistent);
            load = new LoadCheck();
            balance = new BalanceCheck();
            tipping = new NativeList<int>(256, Allocator.Persistent);
            crushed = new NativeList<int>(32, Allocator.Persistent);
            tooHeavy = new NativeList<int>(256, Allocator.Persistent);
            pillars = new NativeList<int>(32, Allocator.Persistent);
            pillarsBroken = new NativeList<int>(32, Allocator.Persistent);
            if (material != null)
            {
                holds = new Attachments(material.LeastHoldingArea);
                fallenHolds = new Attachments(material.LeastHoldingArea);
            }
            if (fracture != null)
                slippery = new PhysicsMaterial("Loose pieces")
                {
                    staticFriction = fracture.LooseFriction, dynamicFriction = fracture.LooseFriction,
                    frictionCombine = PhysicsMaterialCombine.Minimum,   // slippery against everything
                };
        }

        private void OnDestroy() => Release();

        /// <summary>Frees the chunk list and the piece meshes. Safe to call twice.</summary>
        public void Release()
        {
            Live?.Dispose();
            Live = null;
            Fallen?.Dispose();
            Fallen = null;
            if (brokenIds.IsCreated) brokenIds.Dispose();
            if (pieceIds.IsCreated) pieceIds.Dispose();
            if (splitIds.IsCreated) splitIds.Dispose();
            if (removedIds.IsCreated) removedIds.Dispose();
            if (evaporated.Pieces.IsCreated) evaporated.Dispose();
            if (dissolvedShapes.Pieces.IsCreated) dissolvedShapes.Dispose();
            dissolving?.Dispose();
            dissolving = null;
            Dissolved = default;
            wakeAround = false;
            holds?.Dispose();
            holds = null;
            fallenHolds?.Dispose();
            fallenHolds = null;
            if (fallIds.IsCreated) fallIds.Dispose();
            if (fallGroups.IsCreated) fallGroups.Dispose();
            load?.Dispose();
            load = null;
            balance?.Dispose();
            balance = null;
            if (tipping.IsCreated) tipping.Dispose();
            if (crushed.IsCreated) crushed.Dispose();
            if (tooHeavy.IsCreated) tooHeavy.Dispose();
            if (pillars.IsCreated) pillars.Dispose();
            if (pillarsBroken.IsCreated) pillarsBroken.Dispose();
            fallenBodies.Clear();
            falling.Clear();
            splitting.Clear();
            remains.Clear();
            nextBody = 1;
            bodies.Clear();
            looseBodies.Clear();
            toMerge.Clear();
            MergedNow = MergesSoFar = 0;
            ReleaseSections();
            blows.Clear();
            slipperyPieces.Clear();
            tippingBodies.Clear();
            TipPushes = 0;
            landings.Clear();
            BodiesFromLandings = 0;
            anyLanding = false;
            wide = default;
            giving = default;
            DestroySafely(slippery);
            slippery = null;
            if (fallenRoot != null)
            {
                fallenRoot.gameObject.SetActive(false);   // Destroy waits until the end of the frame
                DestroySafely(fallenRoot.gameObject);
            }
            fallenRoot = null;
            waiting.Clear();
            lastBreak = lastHitBreak = default;
            objects.Clear();
            foreach (Mesh mesh in pieceMeshes) DestroySafely(mesh);
            pieceMeshes.Clear();
        }

        /// <summary>Adds a whole slab and the scene object that shows it.</summary>
        public void AddSlab(in Chunk slab, NativeArray<float3> corners, GameObject slabObject)
        {
            Live.AddSlab(slab, corners);
            objects.Add(slab.Id, slabObject);
            MergeSectionLater(slabObject);
        }

        /// <summary>
        /// Fills a new structure from a save (Step 6) and makes the objects. Call right after <see cref="Init"/>. Nothing is broken
        /// or dropped here, and there is no debris: only what stood is in a save.
        /// </summary>
        public void AddSaved(StructureSnapshot snapshot)
        {
            snapshot.CopyTo(Live, holds);
            using var ids = new NativeList<int>(Live.Count, Allocator.Temp);
            for (int i = 0; i < Live.Count; i++) ids.Add(Live[i].Id);
            AddPieceObjects(ids);
        }

        /// <summary>Which standing chunks hold on to which, or null without a material. Read only.</summary>
        public Attachments Holds => holds;

        /// <summary>Works out which slabs hold on to which. Call once after adding them, so the first hit need not do it.</summary>
        public void FindAttachments() => holds?.Update(Live);

        /// <summary>Everything that fell, one body per group. Chunk objects are its children, or the body itself.</summary>
        public IReadOnlyList<Rigidbody> Bodies => bodies;

        /// <summary>Counts the debris now. Allocates nothing.</summary>
        public DebrisCount CountDebris()
        {
            var count = new DebrisCount { Bodies = bodies.Count, Chunks = Fallen != null ? Fallen.Count : 0 };
            foreach (Rigidbody body in bodies) if (!body.IsSleeping()) count.Moving++;
            return count;
        }

        /// <summary>
        /// The most bodies there can be at once, from the budgets file. 0 without one. Tests set their own; a change counts
        /// from the next time bodies are made.
        /// </summary>
        public int MostBodies { get; set; }

        /// <summary>Height of the untouched structure in metres, only for <see cref="BaseShareNeeded"/>.</summary>
        public float Height { get; set; }

        /// <summary>
        /// Share of the base that must be left to hold the untouched structure up, from the material's values as they are now.
        /// For tuning them during Play. 0 without a material.
        /// </summary>
        public double BaseShareNeeded => material == null ? 0.0
            : LoadCheck.ShareNeeded(Height, material.Density, Physics.gravity.magnitude, material.LoadStrength);

        /// <summary>How many bodies all landings so far added by breaking bodies into more, before the cap. For measuring.</summary>
        public int BodiesFromLandings { get; private set; }

        /// <summary>All debris that dissolved so far. With what stands, fell and evaporated it adds up to the whole tower.</summary>
        public DissolvedDebris Dissolved { get; private set; }

        /// <summary>Particles of removed debris drawn now. For measuring.</summary>
        public int DebrisParticles => dissolving != null ? dissolving.Count : 0;

        /// <summary>Large removed pieces that are still splitting before they dissolve. Only drawn, never bodies.</summary>
        public int DebrisSplitting => dissolving != null ? dissolving.SplittingCount : 0;

        /// <summary>The scene object of a chunk, standing or fallen, or null if it does not exist or has none yet.</summary>
        public GameObject ObjectFor(int chunkId) => objects.TryGetValue(chunkId, out GameObject go) ? go : null;

        /// <summary>
        /// Records a hit, breaks the chunk that was hit and shoves loose pieces around it. Returns true if it was
        /// recorded: floor hits and unlabelled objects are not, and do nothing.
        /// </summary>
        /// <param name="mass">Weight of the projectile in kilograms, for the shove. 0: no shove.</param>
        /// <param name="speed">Its speed in metres per second.</param>
        /// <param name="evaporation">What dissolves. Leave out for nothing.</param>
        public static bool ApplyHit(HitLog log, ImpactTarget target, float power, int tier, Vector3 worldPoint,
            Vector3 worldDirection, out HitRecord record, out BreakResult result, float mass = 0f, float speed = 0f,
            Evaporation evaporation = default)
        {
            result = default;
            DestructibleStructure structure = null;
            // First finish the hit before, so what this one meets does not depend on the frame rate.
            if (!(target is null) && !target.IsFloor && target.Structure != null && target.Structure.TryGetComponent(out structure)) structure.FinishGivingWay();
            structure = null;
            target = CurrentTarget(target, worldPoint);
            FallenBody body = null;
            if (target != null && target.Structure != null && target.Structure.TryGetComponent(out structure))
                body = structure.BodyOf(target.SlabId);
            FallenBody carrier = Carrier(body);
            Pose? pose = carrier != null ? PoseOf(carrier) : null;
            if (!log.TryRecord(target, power, tier, worldPoint, worldDirection, out record, pose, evaporation)) return false;
            if (structure == null) return true;
            if (body != null) structure.DrawSingly(body);
            else structure.DrawSectionSingly(record.SlabId);
            bool broke = structure.TryBreak(record.SlabId, record.LocalPosition, record.Tier, record.Seed, out result, evaporation);
            FallenBody[] targets = body == null ? null : broke ? structure.remains.ToArray() : new[] { body };
            structure.Shove(worldPoint, worldDirection.normalized, tier, mass, speed, targets, carrier, record.LocalPosition);
            return true;
        }

        /// <summary>The fallen body a chunk is in, or null if it stands or does not exist.</summary>
        private FallenBody BodyOf(int chunkId)
        {
            int index = Fallen.IndexOf(chunkId);
            return index < 0 ? null : fallenBodies[Fallen[index].Body];
        }

        /// <summary>The body whose Rigidbody moves this one's chunks now, or null if they are still in place on the structure.</summary>
        private static FallenBody Carrier(FallenBody body) => body == null || body.Rb != null ? body : body.Source;

        /// <summary>
        /// Where the structure would be now if it had moved along with this body, which must have its Rigidbody. Uses the
        /// position in the physics, which raycasts meet too, not the smoothed one that is drawn.
        /// </summary>
        private static Pose PoseOf(FallenBody body)
        {
            Quaternion turn = body.Rb.rotation;
            return new Pose(body.Rb.position - turn * body.Centre, turn);
        }

        /// <summary>
        /// Finds the first chunk on a line that still stands, looking past fallen chunks and everything else. Only for
        /// debug tools and tests: it is slow, and it needs <see cref="IsBuilding"/> to be false.
        /// </summary>
        public bool RaycastStanding(Vector3 from, Vector3 direction, float distance, out RaycastHit nearest)
        {
            nearest = default;
            bool found = false;
            foreach (RaycastHit hit in Physics.RaycastAll(from, direction, distance))
            {
                if (found && hit.distance >= nearest.distance) continue;
                if (!hit.collider.TryGetComponent(out ImpactTarget target) || target.Structure != transform) continue;
                if (Live.IndexOf(target.SlabId) < 0) continue;
                nearest = hit;
                found = true;
            }
            return found;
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
            int id = target.SlabId;
            if (!structure.Live.WasBroken(id) && !structure.Fallen.WasBroken(id)) return target;

            // All its pieces are still where it was, so any of them tells where that is.
            structure.Live.PiecesOf(id, structure.pieceIds, structure.Fallen);
            if (structure.pieceIds.Length == 0) return target;
            FallenBody carrier = Carrier(structure.BodyOf(structure.pieceIds[0]));
            Vector3 point = target.Structure.InverseTransformPoint(worldPoint);
            if (carrier != null)
            {
                Pose pose = PoseOf(carrier);
                point = Quaternion.Inverse(pose.rotation) * (worldPoint - pose.position);
            }
            int piece = structure.Live.PieceAt(id, point, structure.Fallen);
            structure.EnsureObject(piece);
            GameObject go = structure.ObjectFor(piece);
            return go != null ? go.GetComponent<ImpactTarget>() : null;
        }

        /// <summary>
        /// Breaks a chunk and others within reach (hit in the structure's own coordinates), and lets
        /// everything fall that has lost its support. For a fallen chunk only its own body breaks, and splits where nothing
        /// holds it together any more; the hit is where that spot was before it fell. Returns false, changing nothing,
        /// for missing chunks, hits too weak for the material, and when everything in reach is too small to break.
        /// </summary>
        public bool TryBreak(int chunkId, float3 hit, int powerTier, uint seed, out BreakResult result, Evaporation evaporation = default)
        {
            result = default;
            FinishGivingWay();
            if (landingParts == 0) lastHitBreak = default;
            evaporatedWeight = 0f;
            breakPoint = hit;
            tooSmallCount = 0;
            if (evaporated.Pieces.IsCreated) evaporated.Clear();
            if (material == null || fracture == null || budgets == null) return false;
            int depth = FractureData.DepthFor(powerTier, material.HardnessTier, material.Indestructible);
            if (depth < 1) return false;
            FallenBody body = BodyOf(chunkId);
            LiveChunks list = body != null ? Fallen : Live;
            if (list.IndexOf(chunkId) < 0) return false;

            long start = Stopwatch.GetTimestamp();
            if (body != null) DrawSingly(body);
            EnsureObject(chunkId);
            int count = list.BreakAround(chunkId, hit, fracture.AmountsFor(depth), fracture.GrazeDepth,
                budgets.SmallestToBreak, seed, brokenIds);
            // Large cracks and what they split follow in the next steps, and with them the objects.
            bool crackWide = body != null && landingParts > 1;
            AddWaiting(brokenIds, crackWide ? Chunk.NoParent : chunkId);
            double evaporatedVolume = Evaporate(list, body, hit, count, evaporation);
            if (count == 0 && !crackWide) return false;
            int largest = 0, fell = 0, bodiesNow = 0;
            if (crackWide)
            {
                StopLandings(body);
                wide = new WideCracks { Body = body, Parts = landingParts, Seed = seed };
                bodiesNow = 1;
            }
            else if (body != null) bodiesNow = Split(body);
            else
            {
                largest = TakeOutWhatFalls();
                fell = fallIds.Length - tooSmallCount;
                giving = new GivingWay { Waits = true, Seed = seed, Blow = blows.Count };
            }
            lastBreak = new BreakResult
            {
                PieceCount = count, BrokenCount = brokenIds.Length, ChunksNow = Live.Count,
                FallenCount = fell, LargestFall = largest, BodiesNow = bodiesNow,
                EvaporatedCount = evaporated.Count, EvaporatedVolume = evaporatedVolume, TooSmallCount = tooSmallCount,
            };
            if (landingParts == 0) lastHitBreak = lastBreak;
            if (!GivesWayInNextFrame) ContinueGivingWay();
            // The chunk that was hit goes first and right away, so a hit shows at once.
            if (!crackWide && list.WasBroken(chunkId)) SwapForPieces(chunkId);
            Physics.SyncTransforms();
            AddWork(start);

            result = lastBreak;
            return true;
        }

        /// <summary>
        /// The pieces the latest hit dissolved, for the spell to draw. Among the shapes in the chunk list:
        /// <see cref="EvaporatedPose"/> says where that is in the world. Read only, valid until the next hit.
        /// </summary>
        public ConvexPieces Evaporated => evaporated;

        /// <summary>See <see cref="Evaporated"/>.</summary>
        public Pose EvaporatedPose { get; private set; }

        /// <summary>
        /// Takes out the pieces that dissolve. Call right after the break and before finding what falls, so whatever
        /// only they held up falls too, by the normal rule. They never get an object. Returns their volume.
        /// </summary>
        private double Evaporate(LiveChunks list, FallenBody body, float3 hit, int made, Evaporation evaporation)
        {
            using var timing = BreakMarkers.Evaporate.Auto();
            list.FindEvaporating(hit, made, evaporation, pieceIds);
            if (pieceIds.Length == 0) return 0.0;
            FallenBody carrier = Carrier(body);
            EvaporatedPose = carrier != null ? PoseOf(carrier) : new Pose(transform.position, transform.rotation);
            var shape = new ConvexShape(Allocator.Temp);
            double volume = 0.0;
            foreach (int id in pieceIds)
            {
                int index = list.IndexOf(id);
                list.Shapes.CopyTo(index, ref shape);
                evaporated.Add(shape);
                double one = list.VolumeOf(index);
                volume += one;
                evaporatedWeight += (float)one * material.Density * Share(math.distance(Centre(list.Shapes, index), hit));
            }
            shape.Dispose();
            list.Remove(pieceIds.AsArray());
            return volume;
        }

        private static readonly Collider[] around = new Collider[256];

        /// <summary>Wakes bodies that lie on a chunk which is about to go. Unity lets still bodies sleep, and they would hang in the air.</summary>
        private static void WakeWhatRestsOn(GameObject chunk)
        {
            Bounds bounds = chunk.GetComponent<Collider>().bounds;
            int count = Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents + 0.1f * Vector3.one, around);
            for (int i = 0; i < count; i++)
                if (around[i].attachedRigidbody != null) around[i].attachedRigidbody.WakeUp();
        }

        /// <summary>
        /// Notes broken chunks to be swapped for their pieces, except the one that was hit, which goes right away. One
        /// without an object comes from a chunk that is still waiting, and is covered by that one's turn. All of them draw
        /// themselves from now on.
        /// </summary>
        private void AddWaiting(NativeList<int> ids, int hitId)
        {
            for (int i = 0; i < ids.Length; i++)
            {
                DrawSectionSingly(ids[i]);
                if (ids[i] != hitId && objects.ContainsKey(ids[i])) waiting.Add(ids[i]);
            }
        }

        /// <summary>The latest break. Its times grow until every piece has its object.</summary>
        public BreakResult LastBreak => lastBreak;

        /// <summary>
        /// What the latest hit did, landings left out, default when it broke nothing. Without its times. Complete once
        /// <see cref="IsBuilding"/> is false.
        /// </summary>
        public BreakResult LastHitBreak => lastHitBreak;

        /// <summary>
        /// True: what is too heavy or off balance after a hit gives way in a frame of its own, because together with the hit it is
        /// too much for one frame (slice L4). The results of <see cref="TryBreak"/> then do not include it yet. Set in Play mode.
        /// Either way the same hits leave the same structure.
        /// </summary>
        public bool GivesWayInNextFrame { get; set; }

        /// <summary>Finishes the hit before, if what gives way after it is still to come. Before anything else can be hit or broken.</summary>
        private void FinishGivingWay()
        {
            if (!giving.Waits) return;
            long start = Stopwatch.GetTimestamp();
            ContinueGivingWay();
            Physics.SyncTransforms();
            AddWork(start);
        }

        /// <summary>The second half of a hit: see <see cref="GiveWay"/>. Adds to its results.</summary>
        private void ContinueGivingWay()
        {
            if (!giving.Waits) return;
            GivingWay now = giving;
            giving = default;
            float weightBefore = evaporatedWeight;
            int broke = 0, tipped = 0;
            var cracked = new PillarBreakResult();
            int gaveWay = GiveWay(now.Seed, ref cracked, ref broke, ref lastBreak.FallenCount, ref lastBreak.LargestFall, ref tipped);
            lastBreak.PieceCount += cracked.Pieces + cracked.Whole;
            lastBreak.BrokenCount += broke;
            lastBreak.GaveWayCount = gaveWay;
            lastBreak.TippedCount = tipped;
            lastBreak.Pillars = cracked;
            lastBreak.ChunksNow = Live.Count;
            lastBreak.TooSmallCount = tooSmallCount;
            lastHitBreak = lastBreak;
            // What dissolved just now takes its share of the shove too, which may have been noted already.
            if (now.Blow >= blows.Count) return;
            Blow blow = blows[now.Blow];
            blow.Absorbed += evaporatedWeight - weightBefore;
            blows[now.Blow] = blow;
        }

        /// <summary>Number of broken chunks still waiting to be swapped for their pieces.</summary>
        public int WaitingCount => waiting.Count;

        /// <summary>True while a break still has objects to make or bodies to let go.</summary>
        public bool IsBuilding => giving.Waits || wide.Body != null || waiting.Count > 0 || falling.Count > 0 || splitting.Count > 0 || blows.Count > 0;

        private void Update()
        {
            do ContinueBuilding(Time.frameCount);
            while (BreakNextLanding(Time.frameCount));
            MergeNext(Time.frameCount, Time.time);
            dissolving?.Tick(Time.deltaTime, stone);
        }

        private void FixedUpdate()
        {
            using var timing = BreakMarkers.Tend.Auto();
            TendLoosePieces(Time.fixedDeltaTime);
            RemoveLostBody();
            RememberMotion(Time.fixedDeltaTime);
        }

        /// <summary>
        /// Removes one body that went over the edge of the floor and is far below it by now, with everything that belongs to
        /// it. One at a time, so many falling together cost little each. Call once per physics step.
        /// </summary>
        public void RemoveLostBody()
        {
            if (IsBuilding || budgets == null) return;
            FallenBody lost = null;
            foreach (KeyValuePair<int, FallenBody> b in fallenBodies)
            {
                if (transform.InverseTransformPoint(b.Value.Rb.worldCenterOfMass).y > -budgets.RemoveBelowDepth) continue;
                lost = b.Value;
                break;
            }
            if (lost == null) return;
            RemoveBody(lost);
        }

        /// <summary>
        /// Removes something that fell for good: its chunks, their objects and meshes, and its Rigidbody if it has one yet. A
        /// landing it was waiting to carry out is dropped with it.
        /// </summary>
        private void RemoveBody(FallenBody body)
        {
            RemoveMerged(body);
            foreach (int id in body.Chunks) if (objects.ContainsKey(id)) RemoveObject(id);   // one that just broke off has none yet
            var ids = new NativeArray<int>(body.Chunks.Count, Allocator.Temp);
            for (int i = 0; i < ids.Length; i++) ids[i] = body.Chunks[i];
            if (removeTogether) removedIds.AddRange(ids);
            else Fallen.Remove(ids);
            ids.Dispose();
            fallenBodies.Remove(body.Number);
            if (body.Rb == null)
            {
                falling.Remove(body);
                return;
            }
            ForgetLoose(body.Rb);
            // What just split off still needs its old body, for its place and speed. LetGo removes that at the end.
            if (splitting.Contains(body)) body.Gone = true;
            else RemoveRigidbody(body);
        }

        /// <summary>
        /// Removes debris, the smallest first, until everything that is about to become a body fits under the cap (Step 5
        /// slice 5b). New pieces small enough to go never become bodies.
        /// </summary>
        private void MakeRoom()
        {
            // Everything that fell is in this list, with or without a Rigidbody. Emptied old bodies are not: they have no colliders.
            if (fallenBodies.Count <= MostBodies) return;
            using var timing = BreakMarkers.MakeRoom.Auto();
            candidates.Clear();
            foreach (KeyValuePair<int, FallenBody> b in fallenBodies)
                candidates.Add(new CapCandidate(b.Key, b.Value.Mass));
            DebrisCap.Choose(candidates, MostBodies, tooMany);
            // First wake what rests on them, while they are all still there to be found.
            foreach (int number in tooMany)
                foreach (int id in fallenBodies[number].Chunks) WakeWhatRestsOn(objects[id]);
            // Taking hundreds of chunks out of the list one by one is slow, so all of them go at the end.
            removedIds.Clear();
            removeTogether = true;
            foreach (int number in tooMany) DissolveBody(fallenBodies[number]);
            removeTogether = false;
            Fallen.Remove(removedIds.AsArray());
        }

        /// <summary>
        /// Removes something that fell and draws it as particles (Step 5 slice 5d). They start where the body is now and keep
        /// its speed. Large chunks split a few times first (<see cref="DissolveSplitter"/>).
        /// </summary>
        private void DissolveBody(FallenBody body)
        {
            dissolvedShapes.Clear();
            DissolvedDebris total = Dissolved;
            var shape = new ConvexShape(Allocator.Temp);
            foreach (int id in body.Chunks)
            {
                int index = Fallen.IndexOf(id);
                Fallen.Shapes.CopyTo(index, ref shape);
                dissolvedShapes.Add(shape);
                total.Chunks++;
                total.Volume += Fallen.VolumeOf(index);
            }
            shape.Dispose();
            Dissolved = total;

            FallenBody carrier = Carrier(body);
            MakeDissolving();
            if (carrier != null) dissolving.Show(dissolvedShapes, PoseOf(carrier), new DissolveMotion(carrier.Rb));
            else dissolving.Show(dissolvedShapes, new Pose(transform.position, transform.rotation));
            RemoveBody(body);
        }

        private void MakeDissolving() =>
            dissolving ??= new DissolveEffect("Dissolving debris", fracture.DissolveLook, transform.parent);

        /// <summary>Practises drawing removed debris, large chunks that split first included. See <see cref="TowerSpawner.WarmUp"/>.</summary>
        public void WarmUpDissolving()
        {
            MakeDissolving();
            dissolving.WarmUp();
        }

        /// <summary>
        /// Dissolves every single piece that just broke off and is smaller than the smallest chunk allowed, instead of making it
        /// a body (Step 5 slice 5d). Done at the break and not when bodies are made, so later hits meet the same
        /// pieces at any frame rate. Small chunks that hold on to others stay.
        /// </summary>
        private void DissolveTooSmall()
        {
            tooSmall.Clear();
            foreach (FallenBody body in falling) if (IsTooSmall(body)) tooSmall.Add(body);
            foreach (FallenBody body in splitting) if (!body.Gone && IsTooSmall(body)) tooSmall.Add(body);
            tooSmallCount = tooSmall.Count;
            foreach (FallenBody body in tooSmall)
            {
                int id = body.Chunks[0], index = Fallen.IndexOf(id);
                wakeAround = true;
                if (objects.TryGetValue(id, out GameObject go)) WakeWhatRestsOn(go);
                // It takes its share of the force along, like what evaporates, so the others do not fly faster.
                evaporatedWeight += (float)Fallen.VolumeOf(index) * material.Density *
                                    Share(math.distance(Centre(Fallen.Shapes, index), breakPoint));
                remains.Remove(body);
                DissolveBody(body);
            }
        }

        private bool IsTooSmall(FallenBody body) =>
            body.Chunks.Count == 1 && Fallen.SizeOf(Fallen.IndexOf(body.Chunks[0])) < budgets.MinChunkSize;

        /// <summary>Stops treating a body as a loose piece, because it broke or is removed.</summary>
        private void ForgetLoose(Rigidbody body)
        {
            looseBodies.Remove(body);
            for (int i = slipperyPieces.Count - 1; i >= 0; i--) if (slipperyPieces[i].Body == body) slipperyPieces.RemoveAt(i);
        }

        private void RemoveRigidbody(FallenBody body)
        {
            bodies.Remove(body.Rb);
            body.Rb.gameObject.SetActive(false);   // Destroy waits until the end of the frame
            DestroySafely(body.Rb.gameObject);
            body.Rb = null;
        }

        /// <summary>
        /// Gives loose pieces normal friction again a moment after they got away from where they broke off, so they do not
        /// slide across the ground (owner decision 2026-12-24). Pieces still wedged in place stay slippery. Works on any
        /// ground. A piece that stays wedged gets a gentle tug toward an open side now and then, a few times
        /// (owner decision 2026-12-24). Also keeps what tips over going (<see cref="PushTipping"/>). Call once per physics step.
        /// </summary>
        public void TendLoosePieces(float seconds)
        {
            PushTipping(seconds);
            for (int i = slipperyPieces.Count - 1; i >= 0; i--)
            {
                SlipperyPiece piece = slipperyPieces[i];
                float far = fracture.GripAfterDistance;
                if (piece.SecondsAway <= 0f && (piece.Body.position - piece.Start).sqrMagnitude < far * far)
                {
                    if (piece.Tugs >= fracture.MostTugs) continue;
                    piece.SecondsStuck += seconds;
                    if (piece.SecondsStuck >= fracture.TugAfterSeconds)
                    {
                        piece.SecondsStuck = 0f;
                        piece.Tugs++;
                        Tug(piece);
                    }
                    slipperyPieces[i] = piece;
                    continue;
                }
                piece.SecondsAway += seconds;
                slipperyPieces[i] = piece;
                if (piece.SecondsAway < fracture.GripAfterSeconds) continue;
                piece.Body.GetComponent<Collider>().sharedMaterial = null;   // Unity's normal friction
                slipperyPieces[i] = slipperyPieces[slipperyPieces.Count - 1];
                slipperyPieces.RemoveAt(slipperyPieces.Count - 1);
            }
        }

        private void Tug(in SlipperyPiece piece)
        {
            if (piece.Shot == Vector3.zero || !IsWedged(piece.Body, piece.Shot)) return;
            // Eight ways around, starting with back toward the shooter. Each tug takes the next open one, which wiggles it.
            Vector3 up = Physics.gravity.sqrMagnitude > 0f ? -Physics.gravity.normalized : Vector3.up;
            int open = 0;
            for (int i = 0; i < 8; i++) if (!IsBlocked(piece.Body, WayAround(i, piece.Shot, up))) open++;
            if (open == 0) return;
            int pick = (piece.Tugs - 1) % open;
            for (int i = 0; i < 8; i++)
            {
                Vector3 way = WayAround(i, piece.Shot, up);
                if (IsBlocked(piece.Body, way) || pick-- > 0) continue;
                piece.Body.linearVelocity = way * fracture.TugSpeed;
                return;
            }
        }

        /// <summary>Way 0 is straight back, then 45 degrees to one side and the other, and so on; way 7 is along the shot.</summary>
        private static Vector3 WayAround(int i, Vector3 shot, Vector3 up) =>
            Quaternion.AngleAxis((i % 2 == 0 ? -45f : 45f) * ((i + 1) / 2), up) * -shot;

        /// <summary>True when a piece has something right above it or on both sides. One that only lies on a ledge has not.</summary>
        private static bool IsWedged(Rigidbody piece, Vector3 shot)
        {
            Vector3 up = Physics.gravity.sqrMagnitude > 0f ? -Physics.gravity.normalized : Vector3.up;
            if (IsTouching(piece, up)) return true;
            Vector3 side = Vector3.Cross(up, shot).normalized;
            return side != Vector3.zero && IsTouching(piece, side) && IsTouching(piece, -side);
        }

        /// <summary>True when anything else is within 10 cm of a piece's edge on this side.</summary>
        private static bool IsTouching(Rigidbody piece, Vector3 direction)
        {
            Vector3 half = piece.GetComponent<Collider>().bounds.extents;
            float toEdge = math.abs(half.x * direction.x) + math.abs(half.y * direction.y) + math.abs(half.z * direction.z);
            int count = Physics.RaycastNonAlloc(piece.worldCenterOfMass, direction, behind, toEdge + 0.1f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (behind[i].rigidbody != piece) return true;
            return false;
        }

        /// <summary>
        /// Swaps waiting chunks for their pieces until this frame's time is used up, counting what hits already
        /// used in the same frame, then lets go what falls. A new frame always does at least one step, so it finishes
        /// even on a slow computer. Letting go is one step that cannot be cut up and can take as long as all others in a
        /// frame together, so letting go many bodies waits for a frame of its own. So does what gives way after a hit.
        /// </summary>
        public void ContinueBuilding(int frame)
        {
            while (IsBuilding && (frame != workFrame ||
                                  !giving.Waits && workMilliseconds < fracture.BuildMillisecondsPerFrame &&
                                  (wide.Body != null || waiting.Count > 0 || falling.Count <= fracture.MostBodiesInBusyFrame)))
                DoNextStep(frame);
        }

        /// <summary>Swaps every waiting chunk and lets go what falls now, however long it takes.</summary>
        public void FinishBuilding()
        {
            while (IsBuilding) DoNextStep(Time.frameCount);
        }

        private void DoNextStep(int frame)
        {
            long start = Stopwatch.GetTimestamp();
            if (giving.Waits) ContinueGivingWay();
            else if (wide.Body != null) ContinueWideCracks();
            else if (waiting.Count > 0) SwapForPieces(waiting[0]);
            else LetGo();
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

        /// <summary>
        /// Moves everything that the floor no longer holds up to the fallen chunks, and notes it for <see cref="LetGo"/>.
        /// Returns the number of chunks in the biggest group.
        /// </summary>
        private int TakeOutWhatFalls()
        {
            using var timing = BreakMarkers.Fall.Auto();
            holds.Update(Live);
            holds.FindFalling(Live, fallIds, fallGroups);
            foreach (int id in fallIds) DrawSectionSingly(id);
            int largest = 0;
            var bodyOf = new NativeArray<int>(fallIds.Length, Allocator.Temp);
            foreach (int2 g in fallGroups)
            {
                bool loose = Live[Live.IndexOf(fallIds[g.x])].Loose;   // a loose piece is always a group of its own
                FallenBody body = AddBody(null, loose, slippery: loose);
                for (int i = 0; i < g.y; i++)
                {
                    bodyOf[g.x + i] = body.Number;
                    body.Chunks.Add(fallIds[g.x + i]);
                }
                largest = math.max(largest, g.y);
            }
            Fallen.TakeFrom(Live, fallIds.AsArray(), bodyOf);
            bodyOf.Dispose();
            fallenHolds.TakeFrom(holds, Fallen);
            DissolveTooSmall();
            return largest;
        }

        /// <summary>Stands in for part of a hit's seed, so pillars do not repeat the pattern of the hit. Any number will do.</summary>
        private const uint PillarSeed = 0x4C4F4144u;

        /// <summary>
        /// Drops whatever is too heavy for the connections under it (<see cref="LoadCheck"/>), and looks again until the rest
        /// holds. The same for whatever has lost its balance (<see cref="BalanceCheck"/>), once the weight is carried: that lets go
        /// of what holds it, and physics tips it over. The pillars crack at the overloaded connections and the stones at the edge
        /// something tips over crack too (<see cref="PillarBreak"/>), at no more spots per hit than the fracture data allows. Every
        /// round takes chunks out of the structure for good, so it ends. Call right after
        /// <see cref="TakeOutWhatFalls"/>. Adds to the numbers of the break and returns how many pillars gave way.
        /// </summary>
        private int GiveWay(uint seed, ref PillarBreakResult cracked, ref int broke, ref int fell, ref int largest, ref int tipped)
        {
            int gaveWay = 0, small = tooSmallCount;
            while (true)
            {
                // What falls, what gives way under it, and where.
                NativeArray<int> falls, breaks;
                NativeArray<OverloadedSpot> spots;
                bool overloaded;
                using (BreakMarkers.Load.Auto())
                    overloaded = load.Find(Live, holds, material.Density, material.LoadStrength, Physics.gravity.magnitude, tooHeavy, pillars);
                if (overloaded)
                {
                    (falls, breaks, spots) = (tooHeavy.AsArray(), pillars.AsArray(), load.Spots);
                    gaveWay += pillars.Length;
                }
                else
                {
                    int parts;
                    using (BreakMarkers.Balance.Auto())
                        parts = balance.Find(Live, holds, fracture.BalanceStep, fracture.BalanceLeastVolume, tipping, crushed);
                    if (parts == 0) break;
                    (falls, breaks, spots) = (tipping.AsArray(), crushed.AsArray(), balance.Spots);
                    tipped += parts;
                }
                using (BreakMarkers.Pillars.Auto())
                {
                    PillarBreakResult round = PillarBreak.Break(Live, falls, breaks, spots, fracture.PillarCracks,
                        fracture.GrazeDepth, budgets.SmallestToBreak, seed ^ PillarSeed, cracked.Spots, fracture.MostPillarSpots - cracked.Spots, pillarsBroken);
                    cracked.Spots += round.Spots;
                    cracked.Pieces += round.Pieces;
                    cracked.Whole += round.Whole;
                }
                broke += pillarsBroken.Length;
                AddWaiting(pillarsBroken, Chunk.NoParent);
                largest = math.max(largest, TakeOutWhatFalls());
                if (!overloaded) NoteTipping();
                fell += fallIds.Length - tooSmallCount;
                small += tooSmallCount;
            }
            tooSmallCount = small;
            return gaveWay;
        }

        private FallenBody AddBody(FallenBody source, bool loose, bool slippery)
        {
            var body = new FallenBody { Number = nextBody++, Source = source, Loose = loose, Slippery = slippery };
            fallenBodies.Add(body.Number, body);
            falling.Add(body);
            return body;
        }

        /// <summary>
        /// Works out what a fallen body is after a hit broke some of its chunks: every loose piece and every group that still
        /// holds together is a body of its own. The heaviest group stays the old body. The Rigidbodies follow in
        /// <see cref="LetGo"/>. Returns the number of bodies.
        /// </summary>
        private int Split(FallenBody body)
        {
            using var timing = BreakMarkers.Fall.Auto();
            fallenHolds.Update(Fallen);
            fallenHolds.FindFalling(Fallen, fallIds, fallGroups, body.Number);
            int keep = -1;
            double heaviest = 0.0;
            for (int g = 0; g < fallGroups.Length; g++)
            {
                if (Fallen[Fallen.IndexOf(fallIds[fallGroups[g].x])].Loose) continue;
                double volume = 0.0;
                for (int i = 0; i < fallGroups[g].y; i++) volume += Fallen.VolumeOf(Fallen.IndexOf(fallIds[fallGroups[g].x + i]));
                if (volume <= heaviest) continue;
                heaviest = volume;
                keep = g;
            }

            StopLandings(body);
            // Pieces of a loose piece that lies about already have nothing to slide out of. Nor has what breaks by landing.
            bool slip = landingParts == 0 &&
                (!body.Loose || (body.Rb == null ? body.Slippery : body.Rb.GetComponent<Collider>().sharedMaterial != null));
            FallenBody source = body.Rb != null ? body : body.Source;
            body.Chunks.Clear();
            remains.Clear();
            for (int g = 0; g < fallGroups.Length; g++)
            {
                int2 group = fallGroups[g];
                bool loose = Fallen[Fallen.IndexOf(fallIds[group.x])].Loose;
                FallenBody part = g == keep ? body : AddBody(source, loose, loose && slip);
                for (int i = 0; i < group.y; i++)
                {
                    int id = fallIds[group.x + i];
                    if (part != body) Fallen.SetBody(id, part.Number);
                    part.Chunks.Add(id);
                }
                if (!loose) remains.Add(part);
            }
            if (body.Rb != null && !splitting.Contains(body)) splitting.Add(body);
            if (keep < 0)
            {
                body.Gone = true;
                fallenBodies.Remove(body.Number);
                falling.Remove(body);
                if (body.Loose && body.Rb != null) ForgetLoose(body.Rb);
            }
            DissolveTooSmall();
            int now = fallGroups.Length - tooSmallCount;
            if (landingParts > 0) BodiesFromLandings += now - 1;
            return now;
        }

        /// <summary>
        /// Turns every group that fell or split off into a rigid body. From here on Unity's physics moves it. What splits off a
        /// moving body goes on with the speed that part of it had, so nothing speeds up or slows down by splitting.
        /// </summary>
        private void LetGo()
        {
            using var timing = BreakMarkers.LetGo.Auto();
            if (fallenRoot == null)
            {
                fallenRoot = new GameObject(name + " (fallen)").transform;
                fallenRoot.SetParent(transform.parent, false);
                fallenRoot.SetLocalPositionAndRotation(transform.localPosition, transform.localRotation);
            }
            // A moving body went on moving since it was hit, and the spot that was hit with it.
            for (int i = 0; i < blows.Count; i++)
            {
                Blow blow = blows[i];
                if (blow.Carrier == null) continue;
                Pose pose = PoseOf(blow.Carrier);
                blow.Point = pose.position + pose.rotation * blow.Point;
                blow.Carrier = null;
                blows[i] = blow;
            }
            Physics.SyncTransforms();
            foreach (FallenBody body in splitting)
            {
                body.Velocity = body.Rb.linearVelocity;
                body.Turning = body.Rb.angularVelocity;
                body.BalancePoint = body.Rb.worldCenterOfMass;
                body.Mass = MassOf(body);
            }
            foreach (FallenBody body in falling) body.Mass = MassOf(body);
            MakeRoom();

            foreach (FallenBody body in falling)
            {
                // Chunk objects sit relative to the origin of what they are on now.
                Vector3 origin = body.Source != null ? body.Source.Centre : Vector3.zero, centre = Vector3.zero;
                foreach (int id in body.Chunks) centre += (objects[id].transform.localPosition + origin) / body.Chunks.Count;

                GameObject go = objects[body.Chunks[0]];
                if (body.Chunks.Count > 1)
                {
                    go = new GameObject($"Fallen group of {body.Chunks.Count}");
                    // Put together while switched off, so Unity makes its colliders once, for the finished body, and not
                    // again at every step. That saves about 20 ms for 500 chunks (slice L4).
                    go.SetActive(false);
                }
                go.transform.SetParent(fallenRoot, false);
                if (body.Source == null) go.transform.localPosition = centre;
                else
                {
                    Pose pose = PoseOf(body.Source);
                    go.transform.SetPositionAndRotation(pose.position + pose.rotation * centre, pose.rotation);
                }
                for (int i = 0; i < body.Chunks.Count && body.Chunks.Count > 1; i++)
                {
                    Transform chunk = objects[body.Chunks[i]].transform;
                    Vector3 at = chunk.localPosition + origin - centre;
                    chunk.SetParent(go.transform, false);
                    chunk.localPosition = at;
                }

                // Unity works out the balance point from the colliders.
                body.Centre = centre;
                body.Rb = go.AddComponent<Rigidbody>();
                // Not again for every collider while they are switched on, but once at the end.
                body.Rb.automaticCenterOfMass = body.Rb.automaticInertiaTensor = false;
                body.Rb.mass = body.Mass;
                body.Rb.interpolation = RigidbodyInterpolation.Interpolate;   // physics runs at 50 steps per second; this hides it
                go.SetActive(true);
                body.Rb.automaticCenterOfMass = body.Rb.automaticInertiaTensor = true;
                bodies.Add(body.Rb);
                AddSensor(body);
                if (!body.Loose) continue;
                looseBodies.Add(body.Rb);
                if (!body.Slippery) continue;
                go.GetComponent<Collider>().sharedMaterial = slippery;
                slipperyPieces.Add(new SlipperyPiece { Body = body.Rb, Start = go.transform.position });
            }

            Physics.SyncTransforms();
            foreach (FallenBody body in falling)
            {
                if (body.Source != null) MoveOn(body, body.Source);
                body.Source = null;
                MergeLater(body);
            }
            foreach (FallenBody body in splitting)
            {
                if (body.Gone)
                {
                    RemoveRigidbody(body);
                    continue;
                }
                body.Rb.mass = body.Mass;
                StartPause(body);
                MoveOn(body, body);
                body.Rb.WakeUp();
                MergeLater(body);
            }
            falling.Clear();
            splitting.Clear();
            wakeAround = false;
            ApplyBlows();
        }

        private float MassOf(FallenBody body)
        {
            double volume = 0.0;
            foreach (int id in body.Chunks) volume += Fallen.VolumeOf(Fallen.IndexOf(id));
            return (float)(volume * material.Density);
        }

        /// <summary>Gives a body the speed that this part of the whole had: parts further from its balance point swing faster.</summary>
        private static void MoveOn(FallenBody part, FallenBody whole)
        {
            part.Rb.linearVelocity = whole.Velocity + Vector3.Cross(whole.Turning, part.Rb.worldCenterOfMass - whole.BalancePoint);
            part.Rb.angularVelocity = whole.Turning;
        }

        /// <param name="targets">What is left of the fallen body that was hit, or null for a hit on the structure.</param>
        /// <param name="carrier">The body the point moves along with until the shove, or null.</param>
        /// <param name="shapePoint">The point among the shapes in the chunk list.</param>
        private void Shove(Vector3 point, Vector3 direction, int tier, float mass, float speed, FallenBody[] targets,
            FallenBody carrier, Vector3 shapePoint)
        {
            if (!(mass > 0f) || !(speed > 0f) || fracture == null) return;
            bool wait = IsBuilding;
            blows.Add(new Blow
            {
                Point = wait && carrier != null ? shapePoint : point, Carrier = wait ? carrier : null,
                Direction = direction, Mass = mass, Speed = speed, Targets = targets, Absorbed = evaporatedWeight,
                Reach = fracture.AmountsFor(math.max(1, tier)).reach,
            });
            if (!wait) ApplyBlows();
        }

        /// <summary>
        /// Shares the momentum of each hit among the loose pieces and the standing wall within its reach, the nearest the
        /// fastest, but none faster than <see cref="FractureData.FastestShove"/>. The wall does not move: its share is
        /// absorbed (owner decision 2026-12-24). A shot at something that already fell loses nothing to the wall. A piece with something solid close behind it is thrown back toward the shooter instead (owner
        /// decision 2026-12-24). A bigger falling group is shoved only when it was hit itself.
        /// </summary>
        private void ApplyBlows()
        {
            if (blows.Count == 0) return;
            using var timing = BreakMarkers.Shove.Auto();
            Physics.SyncTransforms();
            foreach (Blow blow in blows)
            {
                shoved.Clear();
                float sum = blow.Absorbed;
                foreach (Rigidbody piece in looseBodies)
                {
                    float distance = Vector3.Distance(piece.worldCenterOfMass, blow.Point);
                    if (distance > blow.Reach) continue;
                    shoved.Add(piece);
                    sum += piece.mass * Share(distance);
                }
                if (blow.Targets == null) sum += WallWithin(blow);
                else foreach (FallenBody target in blow.Targets)
                {
                    if (target.Rb == null || shoved.Contains(target.Rb)) continue;
                    shoved.Add(target.Rb);
                    sum += target.Rb.mass * Share(Vector3.Distance(target.Rb.worldCenterOfMass, blow.Point));
                }
                for (int i = 0; i < slipperyPieces.Count; i++)
                {
                    SlipperyPiece piece = slipperyPieces[i];
                    if (piece.Shot != Vector3.zero) continue;
                    piece.Shot = blow.Direction;
                    slipperyPieces[i] = piece;
                }
                foreach (Rigidbody piece in shoved)
                {
                    float share = Share(Vector3.Distance(piece.worldCenterOfMass, blow.Point));
                    float speed = math.min(blow.Speed, blow.Mass * blow.Speed * share / sum);
                    Vector3 way = IsBlocked(piece, blow.Direction) ? -blow.Direction : blow.Direction;
                    // Several hits in a row do not add up to more than the limit either.
                    float room = math.max(0f, fracture.FastestShove - Vector3.Dot(piece.linearVelocity, way));
                    piece.linearVelocity += math.min(speed, room) * way;
                }
            }
            blows.Clear();
        }

        /// <summary>Weight of the standing chunks within reach of a hit, each counted less the further its middle is.</summary>
        private float WallWithin(in Blow blow)
        {
            float sum = 0f;
            for (int i = 0; i < Live.Count; i++)
            {
                if (!objects.TryGetValue(Live[i].Id, out GameObject go) || !go.TryGetComponent(out Collider wall)) continue;
                Bounds bounds = wall.bounds;
                if (bounds.SqrDistance(blow.Point) > blow.Reach * blow.Reach) continue;
                if (Vector3.Distance(wall.ClosestPoint(blow.Point), blow.Point) > blow.Reach) continue;
                sum += (float)Live.VolumeOf(i) * material.Density * Share(Vector3.Distance(bounds.center, blow.Point));
            }
            return sum;
        }

        /// <summary>How much of a hit's speed a piece gets: 1 at the hit, a quarter 1 m away.</summary>
        private static float Share(float distance) => 1f / ((1f + distance) * (1f + distance));

        /// <summary>True when standing wall, the floor or a bigger group is close behind a piece. Other loose pieces give way.</summary>
        private bool IsBlocked(Rigidbody piece, Vector3 direction)
        {
            int count = Physics.RaycastNonAlloc(piece.worldCenterOfMass, direction, behind, fracture.BlockedWithin,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Rigidbody other = behind[i].rigidbody;
                if (other == null || other != piece && !looseBodies.Contains(other)) return true;
            }
            return false;
        }

        private static readonly RaycastHit[] behind = new RaycastHit[32];

        /// <summary>Makes sure a chunk that exists has its object now, by swapping the old one it comes from.</summary>
        private void EnsureObject(int chunkId)
        {
            if (objects.ContainsKey(chunkId)) return;
            for (int i = 0; i < waiting.Count; i++)
            {
                Live.PiecesOf(waiting[i], pieceIds, Fallen);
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
            if (evaporated.Count > 0 || wakeAround) WakeWhatRestsOn(objects[brokenId]);
            RemoveObject(brokenId);
            Live.PiecesOf(brokenId, pieceIds, Fallen);
            AddPieceObjects(pieceIds);
        }

        private void RemoveObject(int chunkId)
        {
            GameObject go = objects[chunkId];
            objects.Remove(chunkId);
            // A slab uses one mesh for both. A piece has two.
            Mesh drawn = go.GetComponent<MeshFilter>().sharedMesh, exact = go.GetComponent<MeshCollider>().sharedMesh;
            // Destroy waits until the end of the frame. Switching it off removes its collider now.
            if (!go.TryGetComponent(out Rigidbody _)) go.SetActive(false);
            else
            {
                // A chunk that is a body by itself. The body goes on without it and carries its pieces until they are let go.
                go.name = "Broken body";
                go.GetComponent<MeshCollider>().enabled = false;
                go.GetComponent<MeshRenderer>().enabled = false;
                DestroySafely(go.GetComponent<MeshRenderer>());
                DestroySafely(go.GetComponent<MeshFilter>());
                DestroySafely(go.GetComponent<MeshCollider>());
                DestroySafely(go.GetComponent<ImpactTarget>());
                go = null;
            }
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
            var colours = new NativeList<float2>(128, Allocator.Temp);
            try
            {
                foreach (int id in ids)
                {
                    if (objects.ContainsKey(id)) continue;   // made with another slab it comes from
                    LiveChunks list = Live.IndexOf(id) >= 0 ? Live : Fallen;
                    int i = list.IndexOf(id);
                    ConvexPieces shapes = list.Shapes;
                    bool slab = list[i].Level == ChunkLevel.Slab;   // only from a save: breaking never makes one
                    bool fullSize = slab || list[i].PartOfWall;
                    FallenBody carrier = Carrier(BodyOf(id));
                    vertices.Clear();
                    normals.Clear();
                    outside.Clear();
                    interior.Clear();
                    colours.Clear();
                    ConvexMesher.Append(shapes, i, vertices, normals, outside, interior);
                    ConvexMesher.AppendColours(shapes, i, colours);
                    AddPieceObject(id, slab, carrier, Centre(shapes, i), fullSize ? 1f : fracture.PieceDrawnScale, vertices, normals, colours, outside, interior);
                }
            }
            finally
            {
                vertices.Dispose();
                normals.Dispose();
                outside.Dispose();
                interior.Dispose();
                colours.Dispose();
            }
        }

        private void AddPieceObject(int id, bool slab, FallenBody carrier, float3 centre, float drawnScale, NativeList<float3> vertices,
            NativeList<float3> normals, NativeList<float2> colours, NativeList<int> outside, NativeList<int> interior)
        {
            string pieceName = $"{(slab ? "Slab" : "Piece")} {id:000}";

            // Collider mesh: the exact shape, around the piece's centre. A slab is drawn exactly, so one mesh does both.
            for (int v = 0; v < vertices.Length; v++) vertices[v] -= centre;
            Mesh exact = null;
            if (!slab)
            {
                exact = new Mesh { name = pieceName + " collider" };
                exact.SetVertices(vertices.AsArray());
                exact.subMeshCount = 2;
                exact.SetIndices(outside.AsArray(), MeshTopology.Triangles, 0);
                exact.SetIndices(interior.AsArray(), MeshTopology.Triangles, 1);
                pieceMeshes.Add(exact);
            }

            // Drawn mesh: slightly smaller, except leftovers. One part, because one material draws both colours (StoneColours).
            for (int v = 0; v < vertices.Length; v++) vertices[v] *= drawnScale;
            var drawn = new Mesh { name = pieceName };
            drawn.SetVertices(vertices.AsArray());
            drawn.SetNormals(normals.AsArray());
            drawn.SetUVs(0, colours.AsArray());
            outside.AddRange(interior.AsArray());
            drawn.SetIndices(outside.AsArray(), MeshTopology.Triangles, 0);
            drawn.RecalculateBounds();
            pieceMeshes.Add(drawn);

            var go = new GameObject(pieceName);
            go.transform.SetParent(carrier != null ? carrier.Rb.transform : transform, false);
            go.transform.localPosition = carrier != null ? (Vector3)centre - carrier.Centre : centre;
            go.AddComponent<MeshFilter>().sharedMesh = drawn;
            go.AddComponent<MeshRenderer>().sharedMaterial = stone;
            var pieceCollider = go.AddComponent<MeshCollider>();
            pieceCollider.convex = true;
            pieceCollider.sharedMesh = slab ? drawn : exact;
            ImpactTarget.AddTo(go, id, transform);
            objects.Add(id, go);
            if (carrier == null && Live.IndexOf(id) >= 0) MergeSectionLater(go);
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
