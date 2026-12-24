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
    /// again by the same rules until they are too small.
    ///
    /// After a break, everything the floor no longer holds up falls (Step 4 slice 4a2): each connected group as one
    /// rigid body, each small loose piece on its own. It leaves the chunk list at the hit. Loose pieces are slippery, or
    /// they would stay wedged and big groups would jam on them. A hit also shoves the loose pieces around it, with the
    /// momentum (weight times speed) of the projectile.
    /// The bodies are let go only when every piece has its object: before that, new pieces would overlap
    /// old objects and be thrown apart. Landing breaks nothing yet, and hits on fallen chunks only shove them.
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

        // What fell and still waits for its body: chunk numbers, group after group.
        private struct FallingGroup
        {
            public int Start, Count;
            public bool Loose;     // one small piece knocked loose by a hit
        }

        // The shove of one hit, in world coordinates. Waits until the pieces it knocked loose have bodies.
        private struct Blow
        {
            public Vector3 Point, Direction;
            public float Mass, Speed, Reach;
            public Rigidbody Hit;   // the falling or fallen body that was hit, or null
        }

        private Attachments holds;
        private NativeList<int> fallIds;   // working space
        private NativeList<int2> fallGroups;   // working space
        private readonly List<int> fallingIds = new List<int>();
        private readonly List<FallingGroup> falling = new List<FallingGroup>();
        private readonly List<Rigidbody> bodies = new List<Rigidbody>();
        private readonly List<Rigidbody> looseBodies = new List<Rigidbody>();
        private readonly List<Blow> blows = new List<Blow>();
        private readonly List<Rigidbody> shoved = new List<Rigidbody>();   // working space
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
            fallIds = new NativeList<int>(256, Allocator.Persistent);
            fallGroups = new NativeList<int2>(64, Allocator.Persistent);
            if (material != null) holds = new Attachments(material.LeastHoldingArea);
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
            if (brokenIds.IsCreated) brokenIds.Dispose();
            if (pieceIds.IsCreated) pieceIds.Dispose();
            holds?.Dispose();
            holds = null;
            if (fallIds.IsCreated) fallIds.Dispose();
            if (fallGroups.IsCreated) fallGroups.Dispose();
            fallingIds.Clear();
            falling.Clear();
            bodies.Clear();
            looseBodies.Clear();
            blows.Clear();
            slipperyPieces.Clear();
            DestroySafely(slippery);
            slippery = null;
            if (fallenRoot != null)
            {
                fallenRoot.gameObject.SetActive(false);   // Destroy waits until the end of the frame
                DestroySafely(fallenRoot.gameObject);
            }
            fallenRoot = null;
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

        /// <summary>Works out which slabs hold on to which. Call once after adding them, so the first hit need not do it.</summary>
        public void FindAttachments() => holds?.Update(Live);

        /// <summary>Everything that fell, one body per group. Chunk objects are its children, or the body itself.</summary>
        public IReadOnlyList<Rigidbody> Bodies => bodies;

        /// <summary>The scene object of a chunk, or null if the chunk does not exist or has fallen.</summary>
        public GameObject ObjectFor(int chunkId) => objects.TryGetValue(chunkId, out GameObject go) ? go : null;

        /// <summary>
        /// Records a hit, breaks the chunk that was hit and shoves loose pieces around it. Returns true if it was
        /// recorded: floor hits and unlabelled objects are not, and do nothing.
        /// </summary>
        /// <param name="mass">Weight of the projectile in kilograms, for the shove. 0: no shove.</param>
        /// <param name="speed">Its speed in metres per second.</param>
        public static bool ApplyHit(HitLog log, ImpactTarget target, float power, int tier, Vector3 worldPoint,
            Vector3 worldDirection, out HitRecord record, out BreakResult result, float mass = 0f, float speed = 0f)
        {
            result = default;
            target = CurrentTarget(target, worldPoint);
            if (!log.TryRecord(target, power, tier, worldPoint, worldDirection, out record)) return false;
            if (target.Structure.TryGetComponent(out DestructibleStructure structure))
            {
                Rigidbody body = target.GetComponentInParent<Rigidbody>();
                structure.TryBreak(record.SlabId, record.LocalPosition, record.Tier, record.Seed, out result);
                structure.Shove(worldPoint, worldDirection.normalized, tier, mass, speed, body);
            }
            return true;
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
            if (!structure.Live.WasBroken(target.SlabId)) return target;   // it stands, or it fell

            int piece = structure.Live.PieceAt(target.SlabId, target.Structure.InverseTransformPoint(worldPoint));
            structure.EnsureObject(piece);
            GameObject go = structure.ObjectFor(piece);
            return go != null ? go.GetComponent<ImpactTarget>() : null;
        }

        /// <summary>
        /// Breaks a chunk and others within reach (hit in the structure's own coordinates), and lets
        /// everything fall that has lost its support. Returns false, changing nothing, for missing and fallen chunks,
        /// hits too weak for the material, and when everything in reach is too small to break.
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
            int largest = TakeOutWhatFalls();
            // The chunk that was hit goes first and right away, so a hit shows at once.
            if (Live.WasBroken(chunkId)) SwapForPieces(chunkId);
            Physics.SyncTransforms();
            lastBreak = new BreakResult
            {
                PieceCount = count, BrokenCount = brokenIds.Length, ChunksNow = Live.Count,
                FallenCount = fallIds.Length, LargestFall = largest,
            };
            AddWork(start);

            result = lastBreak;
            return true;
        }

        /// <summary>The latest break. Its times grow until every piece has its object.</summary>
        public BreakResult LastBreak => lastBreak;

        /// <summary>Number of broken chunks still waiting to be swapped for their pieces.</summary>
        public int WaitingCount => waiting.Count;

        /// <summary>True while a break still has objects to make or bodies to let go.</summary>
        public bool IsBuilding => waiting.Count > 0 || falling.Count > 0 || blows.Count > 0;

        private void Update() => ContinueBuilding(Time.frameCount);

        private void FixedUpdate() => TendLoosePieces(Time.fixedDeltaTime);

        /// <summary>
        /// Gives loose pieces normal friction again a moment after they got away from where they broke off, so they do not
        /// slide across the ground (owner decision 2026-12-24). Pieces still wedged in place stay slippery. Works on any
        /// ground. A piece that stays wedged gets a gentle tug toward an open side now and then, a few times
        /// (owner decision 2026-12-24). Call once per physics step.
        /// </summary>
        public void TendLoosePieces(float seconds)
        {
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
        /// even on a slow computer.
        /// </summary>
        public void ContinueBuilding(int frame)
        {
            while (IsBuilding && (frame != workFrame || workMilliseconds < fracture.BuildMillisecondsPerFrame))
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
            if (waiting.Count > 0) SwapForPieces(waiting[0]);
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
        /// Takes everything out of the chunk list that the floor no longer holds up, and notes it for <see cref="LetGo"/>.
        /// Returns the number of chunks in the biggest group.
        /// </summary>
        private int TakeOutWhatFalls()
        {
            using var timing = BreakMarkers.Fall.Auto();
            holds.Update(Live);
            holds.FindFalling(Live, fallIds, fallGroups);
            int largest = 0;
            foreach (int2 g in fallGroups)
            {
                bool loose = Live[Live.IndexOf(fallIds[g.x])].Loose;   // a loose piece is always a group of its own
                falling.Add(new FallingGroup
                {
                    Start = fallingIds.Count, Count = g.y, Loose = loose,
                });
                for (int i = 0; i < g.y; i++) fallingIds.Add(fallIds[g.x + i]);
                largest = math.max(largest, g.y);
            }
            Live.Remove(fallIds.AsArray());
            return largest;
        }

        /// <summary>Turns every group that fell into a rigid body. From here on Unity's physics moves it.</summary>
        private void LetGo()
        {
            using var timing = BreakMarkers.LetGo.Auto();
            if (fallenRoot == null)
            {
                fallenRoot = new GameObject(name + " (fallen)").transform;
                fallenRoot.SetParent(transform.parent, false);
                fallenRoot.SetLocalPositionAndRotation(transform.localPosition, transform.localRotation);
            }
            foreach (FallingGroup group in falling)
            {
                double volume = 0.0;
                Vector3 centre = Vector3.zero;
                for (int i = group.Start; i < group.Start + group.Count; i++)
                {
                    volume += Live.FallenVolume(Live.FallenIndexOf(fallingIds[i]));
                    centre += objects[fallingIds[i]].transform.localPosition / group.Count;
                }

                GameObject go = objects[fallingIds[group.Start]];
                if (group.Count > 1) go = new GameObject($"Fallen group of {group.Count}");
                go.transform.SetParent(fallenRoot, false);
                go.transform.localPosition = centre;
                for (int i = group.Start; i < group.Start + group.Count; i++)
                {
                    Transform chunk = objects[fallingIds[i]].transform;
                    objects.Remove(fallingIds[i]);
                    if (group.Count == 1) break;
                    Vector3 at = chunk.localPosition - centre;
                    chunk.SetParent(go.transform, false);
                    chunk.localPosition = at;
                }

                // Unity works out the balance point from the colliders.
                var body = go.AddComponent<Rigidbody>();
                body.mass = (float)(volume * material.Density);
                body.interpolation = RigidbodyInterpolation.Interpolate;   // physics runs at 50 steps per second; this hides it
                bodies.Add(body);
                if (!group.Loose) continue;
                looseBodies.Add(body);
                go.GetComponent<Collider>().sharedMaterial = slippery;
                slipperyPieces.Add(new SlipperyPiece { Body = body, Start = go.transform.position });
            }
            falling.Clear();
            fallingIds.Clear();
            Live.ForgetFallen();
            ApplyBlows();
        }

        private void Shove(Vector3 point, Vector3 direction, int tier, float mass, float speed, Rigidbody hit)
        {
            if (!(mass > 0f) || !(speed > 0f) || fracture == null) return;
            bool wait = IsBuilding;
            blows.Add(new Blow
            {
                Point = point, Direction = direction, Mass = mass, Speed = speed, Hit = hit,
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
            Physics.SyncTransforms();
            foreach (Blow blow in blows)
            {
                shoved.Clear();
                float sum = 0f;
                foreach (Rigidbody piece in looseBodies)
                {
                    float distance = Vector3.Distance(piece.worldCenterOfMass, blow.Point);
                    if (distance > blow.Reach && piece != blow.Hit) continue;
                    shoved.Add(piece);
                    sum += piece.mass * Share(distance);
                }
                if (blow.Hit != null && !shoved.Contains(blow.Hit))
                {
                    shoved.Add(blow.Hit);
                    sum += blow.Hit.mass * Share(Vector3.Distance(blow.Hit.worldCenterOfMass, blow.Point));
                }
                if (blow.Hit == null) sum += WallWithin(blow);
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
                Live.PiecesOf(waiting[i], pieceIds, withFallen: true);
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
            Live.PiecesOf(brokenId, pieceIds, withFallen: true);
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
                    bool fell = i < 0;
                    if (fell) i = Live.FallenIndexOf(id);
                    ConvexPieces shapes = fell ? Live.FallenShapes : Live.Shapes;
                    bool fullSize = fell ? Live.Fallen[i].PartOfWall : Live[i].PartOfWall;
                    vertices.Clear();
                    normals.Clear();
                    outside.Clear();
                    interior.Clear();
                    ConvexMesher.Append(shapes, i, vertices, normals, outside, interior);
                    AddPieceObject(id, Centre(shapes, i), fullSize ? 1f : fracture.PieceDrawnScale, vertices, normals, outside, interior);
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
