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

        /// <summary>
        /// True for a small piece knocked loose by a hit (Step 4). It holds on to nothing, not even the floor.
        /// </summary>
        public bool Loose;

        /// <summary>Which fallen body the chunk is in (Step 4 slice 4b), or 0 while it is part of the structure.</summary>
        public int Body;

        /// <summary>
        /// Which part of the body it is in after large cracks went through (Step 4 slice 4d). Chunks with different
        /// numbers let go of each other although they still touch. Means nothing between different bodies.
        /// </summary>
        public int Side;
    }

    /// <summary>
    /// The chunks a structure is made of right now, with their exact shapes (Step 3 slice 3b). This is
    /// what a save will store (Step 6). Breaking a chunk removes it and adds its pieces.
    ///
    /// Chunk numbers count up and are never reused, so an old hit record can never mean a different
    /// chunk. New chunks go at the end, so the list is always in number order.
    ///
    /// What fell is kept in a second list of this kind (Step 4 slice 4b), so it breaks by the same rules. Its shapes stay
    /// where they were before they fell, whatever their bodies do since; <see cref="LiveChunk.Body"/> says which
    /// chunks are still together. Chunks taken over keep their numbers. Pieces made there count from
    /// <see cref="FirstFallenId"/>, so breaking them never changes a number in the structure. That list is in order of arrival.
    /// Pure data, no scene objects. The owner must call Dispose.
    /// </summary>
    public sealed class LiveChunks : IDisposable
    {
        /// <summary>Structures are built standing on this height, in their own coordinates (TowerBuilder).</summary>
        public const float FloorHeight = 0f;

        /// <summary>A face this close to the floor (metres) counts as standing on it.</summary>
        public const float FloorTolerance = 1e-4f;

        /// <summary>First number for pieces made by breaking something that fell. No structure gets this many chunks.</summary>
        public const int FirstFallenId = 1000000;

        private NativeList<LiveChunk> chunks;
        private ConvexPieces shapes;

        // Only in a list that takes over chunks: when each number arrived (0, 1, 2...), and the same per place in the list.
        // It only goes up along the list, so a chunk can be looked up fast although the numbers are mixed.
        private NativeHashMap<int, int> arrivalOf;
        private NativeList<int> arrivals;
        private ConvexPieces broken;   // working space for Break
        private ConvexShape shape;     // working space

        // Working space for BreakAround: the slabs one hit reaches, the crack points, and pieces per slab.
        private ConvexPieces inReach;
        private NativeList<int> inReachIds;
        private NativeList<double3> points;
        private NativeList<int> pieceCounts;
        private NativeList<int> piecePoints;
        private NativeList<int> partPoints;   // piecePoints, but only where a part may be joined

        // The same three results before the extra points of slice 3e2.
        private ConvexPieces firstBroken;
        private NativeList<int> firstCounts;
        private NativeList<int> firstPoints;

        // Parts of one piece joined across seams, and which piece each part went to.
        private ConvexPieces joined;
        private NativeList<int> pieceOfPart;

        // Family tree of the breaks: for each broken chunk, where its pieces are in childIds (first, count).
        private NativeHashMap<int, int2> childrenOf;
        private NativeList<int> childIds;

        /// <summary>A list for the chunks that fell off a structure. See <see cref="TakeFrom"/>.</summary>
        public static LiveChunks ForFallen()
        {
            var list = new LiveChunks { NextId = FirstFallenId };
            list.arrivalOf = new NativeHashMap<int, int>(256, Allocator.Persistent);
            list.arrivals = new NativeList<int>(256, Allocator.Persistent);
            return list;
        }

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
            partPoints = new NativeList<int>(256, Allocator.Persistent);
            firstBroken = new ConvexPieces(Allocator.Persistent);
            firstCounts = new NativeList<int>(32, Allocator.Persistent);
            firstPoints = new NativeList<int>(256, Allocator.Persistent);
            joined = new ConvexPieces(Allocator.Persistent);
            pieceOfPart = new NativeList<int>(256, Allocator.Persistent);
            childrenOf = new NativeHashMap<int, int2>(256, Allocator.Persistent);
            childIds = new NativeList<int>(256, Allocator.Persistent);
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
            partPoints.Dispose();
            firstBroken.Dispose();
            firstCounts.Dispose();
            firstPoints.Dispose();
            joined.Dispose();
            pieceOfPart.Dispose();
            childrenOf.Dispose();
            childIds.Dispose();
            if (arrivalOf.IsCreated) arrivalOf.Dispose();
            if (arrivals.IsCreated) arrivals.Dispose();
        }

        public int Count => chunks.Length;

        /// <summary>The number the next new chunk will get.</summary>
        public int NextId { get; private set; }

        public LiveChunk this[int index] => chunks[index];

        /// <summary>Goes up along the list and never changes for a chunk. Its number, or in a list of fallen chunks its arrival.</summary>
        public int OrderOf(int index) => arrivals.IsCreated ? arrivals[index] : chunks[index].Id;

        /// <summary>The <see cref="OrderOf"/> the next chunk will get.</summary>
        public int NextOrder => arrivals.IsCreated ? arrivalOf.Count : NextId;

        /// <summary>The crack points of the latest hit: small pieces first, then leftovers. Read only.</summary>
        public NativeArray<double3> LastPoints => points.AsArray();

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

        /// <summary>Adds a chunk from a save (Step 6), exactly as it was. They must be added in number order.</summary>
        public void AddSaved(in LiveChunk chunk, in ConvexShape savedShape)
        {
            if (arrivals.IsCreated) throw new InvalidOperationException("Fallen chunks are not saved.");
            if (chunk.Id < NextId) throw new ArgumentException($"Chunk {chunk.Id} is not in number order.", nameof(chunk));
            shapes.Add(savedShape);
            chunks.Add(chunk);
            NextId = chunk.Id + 1;
        }

        /// <summary>Sets the number the next new chunk gets, after loading. Numbers of chunks that are gone stay unused.</summary>
        public void ContinueFrom(int nextId)
        {
            if (nextId < NextId) throw new ArgumentException($"Chunk number {nextId} was already used.", nameof(nextId));
            NextId = nextId;
        }

        /// <summary>Place of a chunk in the list, or -1 if it no longer exists.</summary>
        public int IndexOf(int id)
        {
            int order = id;
            if (arrivals.IsCreated && !arrivalOf.TryGetValue(id, out order)) return -1;
            int low = 0, high = chunks.Length - 1;
            while (low <= high)
            {
                int middle = (low + high) / 2;
                int found = OrderOf(middle);
                if (found == order) return middle;
                if (found < order) low = middle + 1;
                else high = middle - 1;
            }
            return -1;
        }

        /// <summary>
        /// Replaces a chunk with evenly sized pieces and returns how many were made. They are the last
        /// ones in the list. A piece is anchored only if the chunk was, and the piece itself stands on
        /// the floor.
        /// </summary>
        /// <param name="loose">True for a pillar that comes loose without cracks: it holds on to nothing any more.</param>
        public int Break(int id, int pieceCount, uint seed, bool loose = false)
        {
            // Fracture first: if it throws, the list is still untouched.
            int index = LoadShape(id);
            VoronoiFracture.Fracture(shape, pieceCount, seed, ref broken);
            LiveChunk parent = RemoveAt(index);
            parent.ParentId = id;
            parent.PartOfWall = false;
            parent.Loose = loose;
            childrenOf.Add(id, new int2(childIds.Length, broken.Count));
            for (int i = 0; i < broken.Count; i++)
            {
                childIds.Add(NextId);
                AddPiece(broken, i, parent);
            }
            return broken.Count;
        }

        /// <summary>
        /// Breaks the chunk that was hit and every other chunk within reach, all along the same cracks (slices
        /// 3d1 and 3e), then joins parts of one piece across the seams between slabs (slice 3d2).
        /// Cracks turn back just before undamaged slabs, so breaks do not end in straight edges (<see cref="SeamTurner"/>).
        /// Old pieces beside the one that was hit are separate bodies: only crack points inside them break them.
        /// Only chunks in the same fallen body take part, or only the structure's own: others are somewhere else by now.
        /// A chunk stays as it is when it is a piece smaller than <paramref name="smallestToBreak"/> metres, when
        /// the reach goes less than <paramref name="grazeDepth"/> metres into it, or when no crack crosses it.
        /// The hit is in the structure's own coordinates. Puts the broken chunks in
        /// <paramref name="brokenIds"/>, in number order, and returns how many pieces were made (0: nothing
        /// broke). They are the last ones in the list, ordered by the first chunk they come from.
        /// </summary>
        /// <param name="only">
        /// For an overloaded pillar (load-bearing failure, slice L2): only the chunk that was hit, these, and what was let go
        /// (<see cref="LetGo"/>) break, so sound wall beside the pillar stays whole. Pieces that are loose already stay
        /// as they are. Leave out for a hit, which breaks everything in reach.
        /// </param>
        /// <param name="leave">With <paramref name="only"/>: chunks that stay whole all the same.</param>
        public int BreakAround(int hitId, float3 hit, in FractureAmounts amounts, float grazeDepth, float smallestToBreak,
            uint seed, NativeList<int> brokenIds, NativeArray<int> only = default, NativeArray<int> leave = default)
        {
            brokenIds.Clear();
            int hitIndex = IndexOf(hitId);
            if (hitIndex < 0) throw new ArgumentException($"Chunk {hitId} does not exist.", nameof(hitId));

            BreakMarkers.Reach.Begin();
            inReach.Clear();
            inReachIds.Clear();
            var taken = new NativeArray<bool>(chunks.Length, Allocator.Temp);
            int hitShape = -1, body = chunks[hitIndex].Body;
            for (int i = 0; i < chunks.Length; i++)
            {
                if (chunks[i].Body != body)
                {
                    taken[i] = true;   // so cracks do not turn back before it either
                    continue;
                }
                // The quick questions first.
                if (only.IsCreated && i != hitIndex && (chunks[i].Loose || leave.Contains(chunks[i].Id) ||
                                                        chunks[i].Side == 0 && !only.Contains(chunks[i].Id))) continue;
                if (i != hitIndex && !Reaches(i, hit, amounts.reach - grazeDepth)) continue;
                if (chunks[i].Level != ChunkLevel.Slab && SizeOf(i) < smallestToBreak) continue;
                if (i == hitIndex) hitShape = inReach.Count;
                shapes.CopyTo(i, ref shape);
                inReach.Add(shape);
                inReachIds.Add(chunks[i].Id);
                taken[i] = true;
            }
            BreakMarkers.Reach.End();
            if (inReach.Count == 0) return 0;
            // The piece that was hit is too small to break, but its neighbours are not: start at the nearest.
            if (hitShape < 0) hitShape = NearestInReach(hit);

            var loose = new NativeArray<bool>(inReach.Count, Allocator.Temp);
            for (int s = 0; s < loose.Length; s++)
                loose[s] = s != hitShape && chunks[IndexOf(inReachIds[s])].Level != ChunkLevel.Slab;

            // Cut everything first: if it throws, the list is still untouched.
            using (BreakMarkers.Scatter.Auto())
                SpreadFracture.Scatter(inReach, hitShape, hit, amounts, seed, points, loose);
            using (BreakMarkers.Cut.Auto())
                SpreadFracture.Cut(inReach, points.AsArray(), ref broken, pieceCounts, piecePoints, loose);

            LabelParts(loose);

            // Turn cracks back where a small piece touches an undamaged slab.
            int oldPoints = points.Length;
            int added;
            using (BreakMarkers.Turn.Auto())
                added = SeamTurner.AddPoints(shapes, chunks, taken, broken, partPoints.AsArray(), amounts.nearPieces, grazeDepth, seed, points);
            if (added > 0)
            {
                (broken, firstBroken) = (firstBroken, broken);
                (pieceCounts, firstCounts) = (firstCounts, pieceCounts);
                (piecePoints, firstPoints) = (firstPoints, piecePoints);
                using (BreakMarkers.CutAgain.Auto())
                    SpreadFracture.CutWithNewPoints(inReach, points.AsArray(), oldPoints, firstBroken, firstCounts, firstPoints,
                        ref broken, pieceCounts, piecePoints, loose);
                LabelParts(loose);
            }
            taken.Dispose();
            for (int s = 0; s < inReachIds.Length; s++) if (pieceCounts[s] > 1) brokenIds.Add(inReachIds[s]);
            using (BreakMarkers.Join.Auto())
                SeamJoiner.Join(broken, partPoints.AsArray(), points.AsArray(), ref joined, pieceOfPart);

            using var listing = BreakMarkers.List.Auto();
            // What each piece comes from. Parts come chunk by chunk, so the first one seen has the lowest number.
            int firstId = NextId, made = joined.Count;
            var from = new NativeArray<LiveChunk>(made, Allocator.Temp);
            for (int i = 0; i < made; i++) from[i] = new LiveChunk { ParentId = Chunk.NoParent, PartOfWall = true, Body = body };
            int part = 0;
            for (int s = 0; s < inReachIds.Length; s++)
            {
                int end = part + pieceCounts[s];
                if (pieceCounts[s] > 1)
                {
                    LiveChunk parent = RemoveAt(IndexOf(inReachIds[s]));
                    childrenOf.Add(parent.Id, new int2(childIds.Length, pieceCounts[s]));
                    for (; part < end; part++)
                    {
                        int piece = pieceOfPart[part];
                        childIds.Add(firstId + piece);
                        LiveChunk origin = from[piece];
                        if (origin.ParentId == Chunk.NoParent) origin.ParentId = parent.Id;
                        if (parent.Level > origin.Level) origin.Level = parent.Level;
                        origin.Anchored |= parent.Anchored;
                        // A piece across the line between what falls and what stands goes with what falls. In a fallen body
                        // all chunks have the same number here.
                        origin.Side = math.max(origin.Side, parent.Side);
                        // The points of the small pieces come first, then those of the leftovers. A leftover of a
                        // small piece is not part of the wall: there were already cracks around it.
                        origin.PartOfWall &= piecePoints[part] >= amounts.nearPieces &&
                                             (parent.Level == ChunkLevel.Slab || parent.PartOfWall);
                        // Small pieces come loose; leftovers stay attached (Step 4). What was loose stays loose.
                        origin.Loose |= parent.Loose || piecePoints[part] < amounts.nearPieces;
                        from[piece] = origin;
                    }
                }
                part = end;
            }
            for (int i = 0; i < made; i++) AddPiece(joined, i, from[i]);
            from.Dispose();
            loose.Dispose();
            return made;
        }

        /// <summary>
        /// Finds the pieces that dissolve after a break (Step 4 slice 4e), the nearest first: loose pieces it made that come
        /// within the radius of the hit, and always the nearest one. Large leftovers never dissolve. With a share
        /// below 1, stops once that share of their volume is reached. Changes nothing.
        /// </summary>
        /// <param name="made">Number of pieces the break made: the last ones in the list.</param>
        public void FindEvaporating(float3 hit, int made, Evaporation evaporation, NativeList<int> ids)
        {
            ids.Clear();
            if (!(evaporation.Share > 0f)) return;
            var near = new NativeList<double2>(made, Allocator.Temp);   // distance, place in the list
            double2 nearest = new double2(double.MaxValue, -1.0);
            for (int i = chunks.Length - made; i < chunks.Length; i++)
            {
                if (!chunks[i].Loose) continue;
                double distance = math.distance(SpreadFracture.ClosestPoint(shapes, i, hit), (double3)hit);
                if (distance < nearest.x) nearest = new double2(distance, i);
                if (distance <= evaporation.Radius) near.Add(new double2(distance, i));
            }
            if (near.Length == 0 && nearest.y >= 0.0) near.Add(nearest);
            near.Sort(new NearestFirst());
            double total = 0.0, gone = 0.0;
            for (int n = 0; n < near.Length; n++) total += VolumeOf((int)near[n].y);
            for (int n = 0; n < near.Length && (evaporation.Share >= 1f || gone < evaporation.Share * total); n++)
            {
                gone += VolumeOf((int)near[n].y);
                ids.Add(chunks[(int)near[n].y].Id);
            }
            near.Dispose();
        }

        private struct NearestFirst : System.Collections.Generic.IComparer<double2>
        {
            public int Compare(double2 a, double2 b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y);
        }

        /// <summary>
        /// Runs a few large cracks through a whole fallen body (Step 4 slice 4d). Every spot belongs to the nearest of a
        /// few points; the cracks lie where that changes, whatever the seams between slabs. Every chunk they cross is
        /// cut, and each chunk gets the number of its part (<see cref="LiveChunk.Side"/>). Loose pieces are left alone.
        /// A chunk stays whole, on the side of its middle, when it is too small to break or when a crack goes less than
        /// <paramref name="grazeDepth"/> into it: that would only make splinters.
        /// Puts the broken chunks in <paramref name="brokenIds"/> and returns how many pieces were made of them.
        /// </summary>
        public int SplitWide(int body, int parts, float grazeDepth, float smallestToBreak, uint seed, NativeList<int> brokenIds)
        {
            using var timing = BreakMarkers.Wide.Auto();
            brokenIds.Clear();
            inReach.Clear();
            inReachIds.Clear();
            for (int i = 0; i < chunks.Length; i++)
            {
                if (chunks[i].Body != body || chunks[i].Loose) continue;
                shapes.CopyTo(i, ref shape);
                inReach.Add(shape);
                inReachIds.Add(chunks[i].Id);
            }
            if (parts < 2 || inReach.Count == 0) return 0;
            SpreadFracture.ScatterWide(inReach, parts, seed, points);
            VoronoiFracture.CheckPoints(points.AsArray());

            // Cut everything first: if it throws, the list is still untouched. pieceCounts is 1 for what stays whole.
            broken.Clear();
            pieceCounts.Clear();
            piecePoints.Clear();
            var near = new NativeList<double3>(parts, Allocator.Temp);   // the points whose cracks cross this chunk
            var nearSides = new NativeList<int>(parts, Allocator.Temp);
            var current = new ConvexShape(Allocator.Temp);
            var next = new ConvexShape(Allocator.Temp);
            for (int s = 0; s < inReach.Count; s++)
            {
                inReach.CopyTo(s, ref shape);
                double3 middle = shape.Centre();
                int own = 0;
                for (int p = 1; p < points.Length; p++)
                    if (math.distancesq(points[p], middle) < math.distancesq(points[own], middle)) own = p;
                near.Clear();
                nearSides.Clear();
                near.Add(points[own]);
                nearSides.Add(own);
                int place = IndexOf(inReachIds[s]);
                bool canBreak = chunks[place].Level == ChunkLevel.Slab || SizeOf(place) >= smallestToBreak;
                for (int p = 0; p < points.Length && canBreak; p++)
                {
                    if (p == own) continue;
                    double3 normal = math.normalize(points[p] - points[own]);
                    if (!ConvexClipper.Cuts(shape, normal, math.dot(normal, (points[p] + points[own]) * 0.5) + grazeDepth)) continue;
                    near.Add(points[p]);
                    nearSides.Add(p);
                }
                int before = broken.Count;
                for (int n = 0; n < near.Length && near.Length > 1; n++)
                {
                    if (!VoronoiFracture.CutCell(shape, near.AsArray(), n, ref current, ref next)) continue;
                    broken.Add(current);
                    piecePoints.Add(nearSides[n]);
                }
                if (broken.Count - before < 2)
                {
                    while (broken.Count > before) broken.RemoveAt(before);
                    piecePoints.Length = before;
                    broken.Add(shape);
                    piecePoints.Add(own);
                }
                pieceCounts.Add(broken.Count - before);
            }
            near.Dispose();
            nearSides.Dispose();
            current.Dispose();
            next.Dispose();

            int part = 0, made = 0;
            for (int s = 0; s < inReachIds.Length; s++)
            {
                int index = IndexOf(inReachIds[s]);
                if (pieceCounts[s] == 1)
                {
                    LiveChunk whole = chunks[index];
                    whole.Side = piecePoints[part++];
                    chunks[index] = whole;
                    continue;
                }
                LiveChunk parent = RemoveAt(index);
                brokenIds.Add(parent.Id);
                childrenOf.Add(parent.Id, new int2(childIds.Length, pieceCounts[s]));
                parent.PartOfWall |= parent.Level == ChunkLevel.Slab;   // drawn without gaps, like other leftovers
                parent.ParentId = parent.Id;
                for (int end = part + pieceCounts[s]; part < end; part++, made++)
                {
                    parent.Side = piecePoints[part];
                    childIds.Add(NextId);
                    AddPiece(broken, part, parent);
                }
            }
            return made;
        }

        /// <summary>
        /// Fills partPoints. What did not break gets -1, so it does not take part in joining. Parts of loose pieces were
        /// cut by their own points only, so they get a number no point has: they stay in the list but match nothing.
        /// </summary>
        private void LabelParts(NativeArray<bool> loose)
        {
            partPoints.Clear();
            for (int s = 0; s < inReachIds.Length; s++)
                for (int i = 0; i < pieceCounts[s]; i++)
                    partPoints.Add(pieceCounts[s] <= 1 ? -1 : loose[s] ? int.MaxValue : piecePoints[partPoints.Length]);
        }

        /// <summary>True when a chunk comes closer to a point than this distance.</summary>
        private bool Reaches(int index, double3 point, double distance)
        {
            // Quick, rules out most: as far in front of any face as that, and it cannot be closer.
            ConvexPiece info = shapes.Pieces[index];
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = shapes.Faces[info.FaceStart + f];
                if (math.dot((double3)face.Normal, point - SeamTurner.Corner(shapes, info, face, 0)) >= distance) return false;
            }
            return math.distance(SpreadFracture.ClosestPoint(shapes, index, point), point) < distance;
        }

        private int LoadShape(int id)
        {
            int index = IndexOf(id);
            if (index < 0) throw new ArgumentException($"Chunk {id} does not exist.", nameof(id));
            shapes.CopyTo(index, ref shape);
            return index;
        }

        /// <summary>
        /// Moves a chunk from a structure to this list of fallen chunks, into a body. It keeps its number and its shape,
        /// which stays in the structure's coordinates as if it had never moved.
        /// </summary>
        public void TakeFrom(LiveChunks structure, int id, int body)
        {
            using var ids = new NativeArray<int>(1, Allocator.Temp) { [0] = id };
            using var bodies = new NativeArray<int>(1, Allocator.Temp) { [0] = body };
            TakeFrom(structure, ids, bodies);
        }

        /// <summary>The same for many chunks, in this order. Much faster than one at a time.</summary>
        /// <param name="bodies">The body of each.</param>
        public void TakeFrom(LiveChunks structure, NativeArray<int> ids, NativeArray<int> bodies)
        {
            if (!arrivals.IsCreated) throw new InvalidOperationException("Only a list of fallen chunks can take over chunks.");
            using NativeArray<bool> gone = structure.Find(ids);
            for (int i = 0; i < ids.Length; i++)
            {
                int index = structure.IndexOf(ids[i]);
                structure.shapes.CopyTo(index, ref shape);
                shapes.Add(shape);
                LiveChunk chunk = structure.chunks[index];
                chunk.Anchored = false;
                chunk.Body = bodies[i];
                AddToList(chunk);
            }
            structure.RemoveWhere(gone, ids.Length);
        }

        /// <summary>
        /// Makes these chunks of a structure let go of all others and of the floor, though they still touch: they are too heavy
        /// for what holds them (<see cref="LoadCheck"/>). Among each other they stay attached, so they fall together, and
        /// so do the pieces they break into.
        /// </summary>
        public void LetGo(NativeArray<int> ids)
        {
            foreach (int id in ids)
            {
                int index = IndexOf(id);
                if (index < 0) throw new ArgumentException($"Chunk {id} does not exist.", nameof(ids));
                LiveChunk chunk = chunks[index];
                chunk.Side = 1;
                chunk.Anchored = false;
                chunks[index] = chunk;
            }
        }

        /// <summary>Puts a fallen chunk in another body, because its body split.</summary>
        public void SetBody(int id, int body)
        {
            int index = IndexOf(id);
            if (index < 0) throw new ArgumentException($"Chunk {id} does not exist.", nameof(id));
            LiveChunk chunk = chunks[index];
            chunk.Body = body;
            chunks[index] = chunk;
        }

        /// <summary>Adds a chunk whose shape was just added.</summary>
        private void AddToList(in LiveChunk chunk)
        {
            chunks.Add(chunk);
            if (!arrivals.IsCreated) return;
            int arrival = arrivalOf.Count;   // numbers stay in the map for good, so this only goes up
            arrivalOf.Add(chunk.Id, arrival);
            arrivals.Add(arrival);
        }

        /// <summary>
        /// Takes chunks out for good. Their numbers are never reused. What falls is moved to the list of fallen chunks
        /// instead (<see cref="TakeFrom"/>).
        /// </summary>
        public void Remove(NativeArray<int> ids)
        {
            using NativeArray<bool> gone = Find(ids);
            RemoveWhere(gone, ids.Length);
        }

        /// <summary>For each place in the list, whether its chunk is one of these. A wrong or repeated number is an error, before anything changes.</summary>
        private NativeArray<bool> Find(NativeArray<int> ids)
        {
            var found = new NativeArray<bool>(chunks.Length, Allocator.Temp);
            foreach (int id in ids)
            {
                int index = IndexOf(id);
                if (index < 0 || found[index]) throw new ArgumentException($"Chunk {id} does not exist.", nameof(ids));
                found[index] = true;
            }
            return found;
        }

        /// <summary>Takes chunks out and closes the gaps: a few one at a time, many in one pass over the whole list.</summary>
        private void RemoveWhere(NativeArray<bool> gone, int howMany)
        {
            if (howMany <= 4)
            {
                for (int i = gone.Length - 1; i >= 0; i--) if (gone[i]) RemoveAt(i);
                return;
            }
            shapes.RemoveWhere(gone);
            int kept = 0;
            for (int i = 0; i < gone.Length; i++)
            {
                if (gone[i]) continue;
                chunks[kept] = chunks[i];
                if (arrivals.IsCreated) arrivals[kept] = arrivals[i];
                kept++;
            }
            chunks.Length = kept;
            if (arrivals.IsCreated) arrivals.Length = kept;
        }

        /// <summary>Volume of a chunk that exists in cubic metres.</summary>
        public double VolumeOf(int index)
        {
            shapes.CopyTo(index, ref shape);
            return SeamJoiner.Volume(shape);
        }

        /// <summary>Over how many square metres a chunk stands on the floor. 0 when it does not.</summary>
        public double FloorArea(int index) => FloorArea(index, out _);

        /// <param name="middle">The middle of where it stands on the floor, or zero when it does not.</param>
        /// <param name="outline">Leave out, or gets the corners of where it stands on the floor added to it.</param>
        public double FloorArea(int index, out double3 middle, NativeList<double3> outline = default)
        {
            ConvexPiece info = shapes.Pieces[index];
            double sum = 0.0;
            middle = double3.zero;
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = shapes.Faces[info.FaceStart + f];
                if (!LiesOnFloor(shapes, info, face)) continue;
                for (int k = 0; k < face.LoopCount && outline.IsCreated; k++) outline.Add(SeamTurner.Corner(shapes, info, face, k));
                double3 area = double3.zero, first = SeamTurner.Corner(shapes, info, face, 0);
                for (int k = 1; k + 1 < face.LoopCount; k++)
                {
                    double3 b = SeamTurner.Corner(shapes, info, face, k), c = SeamTurner.Corner(shapes, info, face, k + 1);
                    double3 triangle = math.cross(b - first, c - first) * 0.5;
                    area += triangle;
                    middle += math.length(triangle) * (first + b + c) / 3.0;
                }
                sum += math.length(area);
            }
            middle = sum > 0.0 ? middle / sum : double3.zero;
            return sum;
        }

        /// <summary>True when a chunk was broken into pieces. False when it is whole, also if it fell.</summary>
        public bool WasBroken(int id) => childrenOf.ContainsKey(id);

        private LiveChunk RemoveAt(int index)
        {
            LiveChunk gone = chunks[index];
            chunks.RemoveAt(index);
            shapes.RemoveAt(index);
            if (arrivals.IsCreated) arrivals.RemoveAt(index);
            return gone;
        }

        /// <summary>
        /// Adds a piece from the working space at the end of the list. <paramref name="origin"/> holds the
        /// parent's number, whether any parent was anchored, their deepest level, the wall and loose marks, and the body.
        /// </summary>
        private void AddPiece(in ConvexPieces from, int piece, in LiveChunk origin)
        {
            from.CopyTo(piece, ref shape);
            shapes.Add(shape);
            AddToList(new LiveChunk
            {
                Id = NextId++,
                ParentId = origin.ParentId,
                Level = origin.Level < ChunkLevel.Rubble ? origin.Level + 1 : ChunkLevel.Rubble,
                // What was let go does not get hold of the floor again, also when it is joined with a piece that stands.
                Anchored = origin.Anchored && (origin.Side == 0 || origin.Body != 0) && StandsOnFloor(shapes, shapes.Count - 1),
                PartOfWall = origin.PartOfWall,
                Loose = origin.Loose,
                Body = origin.Body,
                Side = origin.Side,
            });
        }

        /// <summary>Longest side of a chunk's bounding box in metres, the size the budgets use.</summary>
        public float SizeOf(int index)
        {
            ConvexPiece info = shapes.Pieces[index];
            float3 lo = float.MaxValue, hi = float.MinValue;
            for (int c = 0; c < info.CornerCount; c++)
            {
                lo = math.min(lo, shapes.Corners[info.CornerStart + c]);
                hi = math.max(hi, shapes.Corners[info.CornerStart + c]);
            }
            return math.cmax(hi - lo);
        }

        private int NearestInReach(double3 hit)
        {
            int nearest = 0;
            double best = double.MaxValue;
            for (int s = 0; s < inReach.Count; s++)
            {
                double distance = math.distance(SpreadFracture.ClosestPoint(inReach, s, hit), hit);
                if (distance >= best) continue;
                best = distance;
                nearest = s;
            }
            return nearest;
        }

        /// <summary>
        /// Replaces <paramref name="ids"/> with every piece that exists now and holds some of a broken chunk, in
        /// number order. Pieces of its pieces count too. A piece joined across a seam is in the list of each
        /// slab it comes from.
        /// </summary>
        /// <param name="fallen">The list of fallen chunks, to list pieces in there too, also of chunks that broke there.</param>
        public void PiecesOf(int brokenId, NativeList<int> ids, LiveChunks fallen = null)
        {
            ids.Clear();
            var seen = new NativeHashSet<int>(64, Allocator.Temp);
            var open = new NativeList<int>(64, Allocator.Temp);
            open.Add(brokenId);
            while (open.Length > 0)
            {
                int id = open[open.Length - 1];
                open.Length--;
                NativeList<int> pieces = childIds;
                if (!childrenOf.TryGetValue(id, out int2 children))
                {
                    if (fallen == null || !fallen.childrenOf.TryGetValue(id, out children))
                    {
                        // Never broken, so it is gone only if it fell.
                        if (id != brokenId && (IndexOf(id) >= 0 || fallen != null && fallen.IndexOf(id) >= 0)) ids.Add(id);
                        continue;
                    }
                    pieces = fallen.childIds;
                }
                for (int i = 0; i < children.y; i++)
                {
                    int child = pieces[children.x + i];
                    if (seen.Add(child)) open.Add(child);
                }
            }
            open.Dispose();
            seen.Dispose();
            ids.Sort();
        }

        /// <summary>
        /// The piece of a broken chunk that holds a point (or is nearest to it), or -1 if that chunk has
        /// no pieces. The point is where the spot was before anything fell.
        /// </summary>
        /// <param name="fallen">The list of fallen chunks, to look at pieces in there too.</param>
        public int PieceAt(int parentId, float3 point, LiveChunks fallen = null)
        {
            int best = -1;
            float bestOutside = float.MaxValue;
            var pieces = new NativeList<int>(64, Allocator.Temp);
            PiecesOf(parentId, pieces, fallen);
            for (int o = 0; o < pieces.Length; o++)
            {
                int i = IndexOf(pieces[o]);
                ConvexPieces from = shapes;
                if (i < 0)
                {
                    i = fallen.IndexOf(pieces[o]);
                    from = fallen.shapes;
                }

                // How far the point is in front of the face it is most in front of. 0 or less: inside.
                float outside = float.MinValue;
                ConvexPiece info = from.Pieces[i];
                for (int f = 0; f < info.FaceCount; f++)
                {
                    ConvexFace face = from.Faces[info.FaceStart + f];
                    float3 onFace = from.Corners[info.CornerStart + from.Loops[face.LoopStart]];
                    outside = math.max(outside, math.dot(face.Normal, point - onFace));
                }
                if (outside < bestOutside)
                {
                    bestOutside = outside;
                    best = pieces[o];
                }
            }
            pieces.Dispose();
            return best;
        }

        /// <summary>True when an original outside face of the shape lies flat on the floor.</summary>
        private static bool StandsOnFloor(in ConvexPieces p, int index)
        {
            ConvexPiece info = p.Pieces[index];
            for (int f = 0; f < info.FaceCount; f++) if (LiesOnFloor(p, info, p.Faces[info.FaceStart + f])) return true;
            return false;
        }

        private static bool LiesOnFloor(in ConvexPieces p, ConvexPiece info, ConvexFace face)
        {
            if (face.Interior || face.Normal.y > -0.999f) return false;
            float height = p.Corners[info.CornerStart + p.Loops[face.LoopStart]].y;
            return math.abs(height - FloorHeight) <= FloorTolerance;
        }
    }
}
