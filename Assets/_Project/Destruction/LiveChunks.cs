using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>One chunk that still exists. Its shape sits at the same place in <see cref="LiveChunks.Shapes"/>.</summary>
    public struct LiveChunk
    {
        public int Id;

        /// <summary>
        /// Number of the chunk this one was broken from, or <see cref="Chunk.NoParent"/>. A piece joined across
        /// seams comes from several slabs: this is the lowest one. <see cref="LiveChunks.PiecesOf"/> knows all.
        /// </summary>
        public int ParentId;

        public ChunkLevel Level;

        /// <summary>True when the chunk stands on the floor.</summary>
        public bool Anchored;

        /// <summary>
        /// True for a large leftover of a break: it still looks like part of the wall, so it is drawn without
        /// a gap around it (slice 3d3). Only for drawing. It must never keep a chunk from falling (Step 4).
        /// </summary>
        public bool PartOfWall;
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
        private NativeList<int> piecePoints;

        // Parts of one piece joined across seams, and which piece each part went to.
        private ConvexPieces joined;
        private NativeList<int> pieceOfPart;

        // (broken chunk, piece) for every piece that holds some of that chunk.
        private NativeList<int2> origins;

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
            piecePoints = new NativeList<int>(256, Allocator.Persistent);
            joined = new ConvexPieces(Allocator.Persistent);
            pieceOfPart = new NativeList<int>(256, Allocator.Persistent);
            origins = new NativeList<int2>(256, Allocator.Persistent);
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
            piecePoints.Dispose();
            joined.Dispose();
            pieceOfPart.Dispose();
            origins.Dispose();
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
            LiveChunk parent = RemoveAt(index);
            for (int i = 0; i < broken.Count; i++)
            {
                origins.Add(new int2(id, NextId));
                AddPiece(broken, i, parent, false);
            }
            return broken.Count;
        }

        /// <summary>
        /// Breaks the slab that was hit and every other whole slab within reach, all along the same cracks
        /// (slice 3d1), then joins parts of one piece across the seams between them (slice 3d2).
        /// A slab stays whole when the reach goes less than <paramref name="grazeDepth"/>
        /// metres into it, or when no crack crosses it. The hit is in the structure's own coordinates.
        /// Puts the broken slabs in <paramref name="brokenIds"/>, in number order, and returns how many
        /// pieces were made. They are the last ones in the list, ordered by the first slab they come from.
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
            SpreadFracture.Cut(inReach, points.AsArray(), ref broken, pieceCounts, piecePoints);

            // Whole slabs do not take part in joining.
            int part = 0;
            for (int s = 0; s < inReachIds.Length; s++)
            {
                if (pieceCounts[s] > 1) brokenIds.Add(inReachIds[s]);
                else for (int i = 0; i < pieceCounts[s]; i++) piecePoints[part + i] = -1;
                part += pieceCounts[s];
            }
            SeamJoiner.Join(broken, piecePoints.AsArray(), points.AsArray(), ref joined, pieceOfPart);

            // Parts come slab by slab and pieces in the order of their first part, so a piece is always added
            // while going through the first slab it comes from.
            int firstId = NextId, made = joined.Count;
            part = 0;
            for (int s = 0; s < inReachIds.Length; s++)
            {
                int end = part + pieceCounts[s];
                if (pieceCounts[s] <= 1)
                {
                    part = end;
                    continue;
                }
                LiveChunk parent = RemoveAt(IndexOf(inReachIds[s]));
                for (; part < end; part++)
                {
                    int id = firstId + pieceOfPart[part];
                    origins.Add(new int2(parent.Id, id));
                    // Slabs come in number order, so the bottom layer is first: if any slab a piece comes from
                    // stands on the floor, the first one does.
                    // The points of the small pieces come first, then those of the leftovers.
                    if (id == NextId) AddPiece(joined, pieceOfPart[part], parent, piecePoints[part] >= amounts.nearPieces);
                }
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

        private LiveChunk RemoveAt(int index)
        {
            LiveChunk gone = chunks[index];
            chunks.RemoveAt(index);
            shapes.RemoveAt(index);
            return gone;
        }

        /// <summary>Adds a piece from the working space at the end of the list.</summary>
        private void AddPiece(in ConvexPieces from, int piece, in LiveChunk parent, bool partOfWall)
        {
            from.CopyTo(piece, ref shape);
            shapes.Add(shape);
            chunks.Add(new LiveChunk
            {
                Id = NextId++,
                ParentId = parent.Id,
                Level = parent.Level < ChunkLevel.Rubble ? parent.Level + 1 : ChunkLevel.Rubble,
                Anchored = parent.Anchored && StandsOnFloor(shapes, shapes.Count - 1),
                PartOfWall = partOfWall,
            });
        }

        /// <summary>
        /// Replaces <paramref name="ids"/> with every piece that holds some of a broken chunk, in number
        /// order. A piece joined across a seam is in the list of each slab it comes from.
        /// </summary>
        public void PiecesOf(int brokenId, NativeList<int> ids)
        {
            ids.Clear();
            for (int i = 0; i < origins.Length; i++)
                if (origins[i].x == brokenId && IndexOf(origins[i].y) >= 0) ids.Add(origins[i].y);
            ids.Sort();
        }

        /// <summary>
        /// The piece of a broken chunk that holds a point (or is nearest to it), or -1 if that chunk has
        /// no pieces in the list.
        /// </summary>
        public int PieceAt(int parentId, float3 point)
        {
            int best = -1;
            float bestOutside = float.MaxValue;
            for (int o = 0; o < origins.Length; o++)
            {
                if (origins[o].x != parentId) continue;
                int i = IndexOf(origins[o].y);
                if (i < 0) continue;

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
                    best = origins[o].y;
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
