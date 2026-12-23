using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>One chunk that still exists. Its shape sits at the same place in <see cref="LiveChunks.Shapes"/>.</summary>
    public struct LiveChunk
    {
        public int Id;

        /// <summary>Number of the chunk this one was broken from, or <see cref="Chunk.NoParent"/>.</summary>
        public int ParentId;

        public ChunkLevel Level;

        /// <summary>True when the chunk stands on the floor.</summary>
        public bool Anchored;
    }

    /// <summary>
    /// The chunks a structure is made of right now, with their exact shapes (Step 3 slice 3b). This is
    /// what a save will store (Step 6). Breaking a chunk removes it and adds its pieces.
    ///
    /// Chunk numbers count up and are never reused, so an old hit record can never mean a different
    /// chunk. New chunks go at the end, so the list is always in number order.
    /// Pure data, no scene objects. The owner must call Dispose.
    /// </summary>
    public sealed class LiveChunks : IDisposable
    {
        /// <summary>Structures are built standing on this height, in their own coordinates (TowerBuilder).</summary>
        public const float FloorHeight = 0f;

        /// <summary>A face this close to the floor (metres) counts as standing on it.</summary>
        public const float FloorTolerance = 1e-4f;

        private NativeList<LiveChunk> chunks;
        private ConvexPieces shapes;
        private ConvexPieces broken;   // working space for Break
        private ConvexShape shape;     // working space

        // Working space for BreakAround: the slabs one hit reaches, the crack points, and pieces per slab.
        private ConvexPieces inReach;
        private NativeList<int> inReachIds;
        private NativeList<double3> points;
        private NativeList<int> pieceCounts;

        public LiveChunks()
        {
            chunks = new NativeList<LiveChunk>(256, Allocator.Persistent);
            shapes = new ConvexPieces(Allocator.Persistent);
            broken = new ConvexPieces(Allocator.Persistent);
            shape = new ConvexShape(Allocator.Persistent);
            inReach = new ConvexPieces(Allocator.Persistent);
            inReachIds = new NativeList<int>(32, Allocator.Persistent);
            points = new NativeList<double3>(64, Allocator.Persistent);
            pieceCounts = new NativeList<int>(32, Allocator.Persistent);
        }

        public void Dispose()
        {
            if (!chunks.IsCreated) return;
            chunks.Dispose();
            shapes.Dispose();
            broken.Dispose();
            shape.Dispose();
            inReach.Dispose();
            inReachIds.Dispose();
            points.Dispose();
            pieceCounts.Dispose();
        }

        public int Count => chunks.Length;

        /// <summary>The number the next new chunk will get.</summary>
        public int NextId { get; private set; }

        public LiveChunk this[int index] => chunks[index];

        /// <summary>Shapes in the same order as the chunks, in the structure's own coordinates. Read only.</summary>
        public ConvexPieces Shapes => shapes;

        /// <summary>Adds a whole slab. Slabs must be added in number order, starting at 0.</summary>
        public void AddSlab(in Chunk slab, NativeArray<float3> corners)
        {
            if (slab.Id != NextId)
                throw new ArgumentException($"Expected slab {NextId} next, got {slab.Id}.", nameof(slab));
            shape.SetFromSlab(corners, slab.CornerStart);
            shapes.Add(shape);
            chunks.Add(new LiveChunk
            {
                Id = slab.Id,
                ParentId = slab.ParentId,
                Level = slab.Level,
                Anchored = slab.Anchored,
            });
            NextId++;
        }

        /// <summary>Place of a chunk in the list, or -1 if it no longer exists.</summary>
        public int IndexOf(int id)
        {
            int low = 0, high = chunks.Length - 1;
            while (low <= high)
            {
                int middle = (low + high) / 2;
                int found = chunks[middle].Id;
                if (found == id) return middle;
                if (found < id) low = middle + 1;
                else high = middle - 1;
            }
            return -1;
        }

        /// <summary>
        /// Replaces a chunk with evenly sized pieces and returns how many were made. They are the last
        /// ones in the list. A piece is anchored only if the chunk was, and the piece itself stands on
        /// the floor.
        /// </summary>
        public int Break(int id, int pieceCount, uint seed)
        {
            // Fracture first: if it throws, the list is still untouched.
            int index = LoadShape(id);
            VoronoiFracture.Fracture(shape, pieceCount, seed, ref broken);
            return ReplaceWithBroken(index);
        }

        /// <summary>The same, with the smallest pieces near a hit (in the structure's own coordinates).</summary>
        public int Break(int id, float3 hit, in FractureAmounts amounts, uint seed)
        {
            int index = LoadShape(id);
            VoronoiFracture.FractureAround(shape, hit, amounts, seed, ref broken);
            return ReplaceWithBroken(index);
        }

        /// <summary>
        /// Breaks the slab that was hit and every other whole slab within reach, all along the same cracks
        /// (slice 3d1). A slab stays whole when the reach goes less than <paramref name="grazeDepth"/>
        /// metres into it, or when no crack crosses it. The hit is in the structure's own coordinates.
        /// Puts the broken slabs in <paramref name="brokenIds"/>, in number order, and returns how many
        /// pieces were made. They are the last ones in the list, slab after slab in that same order.
        /// </summary>
        public int BreakAround(int hitId, float3 hit, in FractureAmounts amounts, float grazeDepth, uint seed,
            NativeList<int> brokenIds)
        {
            brokenIds.Clear();
            int hitIndex = IndexOf(hitId);
            if (hitIndex < 0) throw new ArgumentException($"Chunk {hitId} does not exist.", nameof(hitId));

            inReach.Clear();
            inReachIds.Clear();
            int hitShape = -1;
            for (int i = 0; i < chunks.Length; i++)
            {
                if (i == hitIndex) hitShape = inReach.Count;
                else if (chunks[i].Level != ChunkLevel.Slab || !Reaches(i, hit, amounts.reach - grazeDepth)) continue;
                shapes.CopyTo(i, ref shape);
                inReach.Add(shape);
                inReachIds.Add(chunks[i].Id);
            }

            // Cut everything first: if it throws, the list is still untouched.
            SpreadFracture.Scatter(inReach, hitShape, hit, amounts, seed, points);
            SpreadFracture.Cut(inReach, points.AsArray(), ref broken, pieceCounts);

            int made = 0, first = 0;
            for (int s = 0; s < inReachIds.Length; s++)
            {
                int count = pieceCounts[s];
                if (count > 1)
                {
                    ReplaceWithBroken(IndexOf(inReachIds[s]), first, count);
                    brokenIds.Add(inReachIds[s]);
                    made += count;
                }
                first += count;
            }
            return made;
        }

        /// <summary>True when a chunk comes closer to a point than this distance.</summary>
        private bool Reaches(int index, double3 point, double distance)
        {
            if (SpreadFracture.Outside(shapes, index, point) >= distance) return false;   // quick, rules out most
            return math.distance(SpreadFracture.ClosestPoint(shapes, index, point), point) < distance;
        }

        private int LoadShape(int id)
        {
            int index = IndexOf(id);
            if (index < 0) throw new ArgumentException($"Chunk {id} does not exist.", nameof(id));
            shapes.CopyTo(index, ref shape);
            return index;
        }

        private int ReplaceWithBroken(int index) => ReplaceWithBroken(index, 0, broken.Count);

        /// <summary>Replaces a chunk with some of the pieces in the working space.</summary>
        private int ReplaceWithBroken(int index, int first, int count)
        {
            LiveChunk parent = chunks[index];
            chunks.RemoveAt(index);
            shapes.RemoveAt(index);
            for (int i = first; i < first + count; i++)
            {
                broken.CopyTo(i, ref shape);
                shapes.Add(shape);
                chunks.Add(new LiveChunk
                {
                    Id = NextId++,
                    ParentId = parent.Id,
                    Level = parent.Level < ChunkLevel.Rubble ? parent.Level + 1 : ChunkLevel.Rubble,
                    Anchored = parent.Anchored && StandsOnFloor(shapes, shapes.Count - 1),
                });
            }
            return count;
        }

        /// <summary>
        /// The piece of a broken chunk that holds a point (or is nearest to it), or -1 if that chunk has
        /// no pieces in the list.
        /// </summary>
        public int PieceAt(int parentId, float3 point)
        {
            int best = -1;
            float bestOutside = float.MaxValue;
            for (int i = 0; i < chunks.Length; i++)
            {
                if (chunks[i].ParentId != parentId) continue;

                // How far the point is in front of the face it is most in front of. 0 or less: inside.
                float outside = float.MinValue;
                ConvexPiece info = shapes.Pieces[i];
                for (int f = 0; f < info.FaceCount; f++)
                {
                    ConvexFace face = shapes.Faces[info.FaceStart + f];
                    float3 onFace = shapes.Corners[info.CornerStart + shapes.Loops[face.LoopStart]];
                    outside = math.max(outside, math.dot(face.Normal, point - onFace));
                }
                if (outside < bestOutside)
                {
                    bestOutside = outside;
                    best = chunks[i].Id;
                }
            }
            return best;
        }

        /// <summary>True when an original outside face of the shape lies flat on the floor.</summary>
        private static bool StandsOnFloor(in ConvexPieces p, int index)
        {
            ConvexPiece info = p.Pieces[index];
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = p.Faces[info.FaceStart + f];
                if (face.Interior || face.Normal.y > -0.999f) continue;
                float height = p.Corners[info.CornerStart + p.Loops[face.LoopStart]].y;
                if (math.abs(height - FloorHeight) <= FloorTolerance) return true;
            }
            return false;
        }
    }
}
