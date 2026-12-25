using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>Two chunks that hold on to each other. A is always the earlier one in the chunk list.</summary>
    public struct Attachment
    {
        public int A, B;

        /// <summary>How much they touch, in square metres.</summary>
        public float Area;
    }

    /// <summary>
    /// The attachment graph (Step 4 slice 4a1): which chunks of a structure hold on to which, and what falls when
    /// support is gone. Two chunks are attached when they touch over a large enough area. Loose pieces are attached to
    /// nothing. <see cref="LiveChunk.PartOfWall"/> is only for drawing and is never read here.
    ///
    /// Pure data, no scene objects. Used by <see cref="DestructibleStructure"/>. The owner must call Dispose.
    /// </summary>
    public sealed class Attachments : IDisposable
    {
        private readonly float leastArea;
        private NativeList<Attachment> list;
        private int nextOrder;   // chunks from this one on (LiveChunks.OrderOf) have not been looked at yet

        // Working space.
        private NativeList<double3> polygon, next;
        private NativeList<int> group;   // for each chunk, a chunk of the same group with a lower or equal place

        /// <param name="leastArea">See <see cref="DestructibleMaterial.LeastHoldingArea"/>.</param>
        public Attachments(float leastArea)
        {
            if (!(leastArea > 0f)) throw new ArgumentOutOfRangeException(nameof(leastArea), leastArea, "Must be above 0.");
            this.leastArea = leastArea;
            list = new NativeList<Attachment>(1024, Allocator.Persistent);
            polygon = new NativeList<double3>(16, Allocator.Persistent);
            next = new NativeList<double3>(16, Allocator.Persistent);
            group = new NativeList<int>(256, Allocator.Persistent);
        }

        public void Dispose()
        {
            if (!list.IsCreated) return;
            list.Dispose();
            polygon.Dispose();
            next.Dispose();
            group.Dispose();
        }

        /// <summary>All attachments. Read only.</summary>
        public NativeArray<Attachment> All => list.AsArray();

        /// <summary>
        /// Catches up with the chunk list: drops attachments of chunks that are gone and finds those of new chunks.
        /// New chunks go at the end, so everything not seen before is there. Two old chunks are
        /// never compared again: their shapes can't have changed. Chunks in different fallen bodies, or on different sides of
        /// a large crack, hold nothing together.
        /// </summary>
        public void Update(LiveChunks live)
        {
            int kept = 0;
            for (int i = 0; i < list.Length; i++)
            {
                Attachment a = list[i];
                int first = live.IndexOf(a.A), second = live.IndexOf(a.B);
                if (first >= 0 && second >= 0 && live[first].Side == live[second].Side) list[kept++] = a;
            }
            list.Length = kept;

            int firstNew = live.Count;
            while (firstNew > 0 && live.OrderOf(firstNew - 1) >= nextOrder) firstNew--;
            nextOrder = live.NextOrder;
            if (firstNew == live.Count) return;

            ConvexPieces shapes = live.Shapes;
            var boxes = new NativeArray<double3x2>(live.Count, Allocator.Temp);
            for (int i = 0; i < boxes.Length; i++) if (!live[i].Loose) boxes[i] = SeamTurner.Box(shapes, i);
            for (int i = firstNew; i < live.Count; i++)
            {
                if (live[i].Loose) continue;
                for (int j = 0; j < i; j++)
                {
                    if (live[j].Loose || live[j].Body != live[i].Body || live[j].Side != live[i].Side ||
                        !SeamTurner.Meet(boxes[i], boxes[j])) continue;
                    double area = TouchingArea(shapes, j, i);
                    if (area >= leastArea) list.Add(new Attachment { A = live[j].Id, B = live[i].Id, Area = (float)area });
                }
            }
            boxes.Dispose();
        }

        /// <summary>
        /// Takes over the attachments from a save (Step 6 slice 6b) as they are, instead of finding them again from the shapes.
        /// Call when the chunk list holds all its saved chunks. From then on only new chunks are compared.
        /// </summary>
        public void SetSaved(NativeArray<Attachment> saved, LiveChunks live)
        {
            foreach (Attachment a in saved)
            {
                int first = live.IndexOf(a.A), second = live.IndexOf(a.B);
                if (first < 0 || second <= first)
                    throw new ArgumentException($"Chunks {a.A} and {a.B} cannot hold on to each other.", nameof(saved));
            }
            list.Clear();
            list.AddRange(saved);
            nextOrder = live.NextOrder;
        }

        /// <summary>
        /// Takes over the attachments of chunks that just fell (Step 4 slice 4b), so they need not be found again. Call after
        /// <see cref="LiveChunks.TakeFrom"/> and before <paramref name="structure"/> is updated.
        /// </summary>
        /// <param name="fallen">The list these attachments belong to.</param>
        public void TakeFrom(Attachments structure, LiveChunks fallen)
        {
            // Attached chunks always fall together, so looking at one of the two is enough.
            foreach (Attachment a in structure.list) if (fallen.IndexOf(a.A) >= 0) list.Add(a);
            nextOrder = fallen.NextOrder;
        }

        /// <summary>
        /// Finds what nothing holds up. Starts from the chunks standing on the floor and follows the attachments. The
        /// chunks not reached fall, one group per connected cluster; every loose piece is a group of its own.
        /// Call <see cref="Update"/> first. In a fallen body nothing is held up, so all of it is listed: more than one
        /// group means it splits.
        /// </summary>
        /// <param name="ids">Gets the chunks that fall, group after group, in number order inside each group.</param>
        /// <param name="groups">Gets the place in <paramref name="ids"/> where each group starts (x) and its size (y).
        /// Groups are ordered by their first chunk in the list.</param>
        /// <param name="body">0 for the structure, or which fallen body to look at. The others are left out.</param>
        public void FindFalling(LiveChunks live, NativeList<int> ids, NativeList<int2> groups, int body = 0)
        {
            ids.Clear();
            groups.Clear();
            int count = live.Count;
            group.ResizeUninitialized(count);
            for (int i = 0; i < count; i++) group[i] = i;
            for (int i = 0; i < list.Length; i++)
            {
                int a = GroupOf(live.IndexOf(list[i].A)), b = GroupOf(live.IndexOf(list[i].B));
                group[math.max(a, b)] = math.min(a, b);
            }

            // Per group, counted at its first chunk: how many chunks, or held up (or in another body).
            const int heldUp = -1;
            var sizes = new NativeArray<int>(count, Allocator.Temp);
            for (int i = 0; i < count; i++)
            {
                int first = GroupOf(i);
                if (live[i].Body != body || live[i].Anchored && !live[i].Loose) sizes[first] = heldUp;
                else if (sizes[first] != heldUp) sizes[first]++;
            }

            // Reserve a stretch of ids for each group, then fill them all in one pass.
            var places = new NativeArray<int>(count, Allocator.Temp);
            int total = 0;
            for (int i = 0; i < count; i++)
            {
                if (group[i] != i || sizes[i] == heldUp) continue;
                groups.Add(new int2(total, sizes[i]));
                places[i] = total;
                total += sizes[i];
            }
            ids.ResizeUninitialized(total);
            for (int i = 0; i < count; i++)
            {
                int first = GroupOf(i);
                if (sizes[first] != heldUp) ids[places[first]++] = live[i].Id;
            }
            sizes.Dispose();
            places.Dispose();
        }

        /// <summary>The first chunk of a chunk's group. Shortens the path on the way, so later calls are quick.</summary>
        private int GroupOf(int index)
        {
            while (group[index] != index)
            {
                group[index] = group[group[index]];
                index = group[index];
            }
            return index;
        }

        /// <summary>The area over which two shapes touch, in square metres. 0 when they only meet at an edge or not at all.</summary>
        public double TouchingArea(in ConvexPieces shapes, int first, int second) => TouchingArea(shapes, first, second, out _);

        /// <param name="middle">The middle of where they touch, or zero when they do not.</param>
        /// <param name="outline">Leave out, or gets the corners of every face over which they touch added to it.</param>
        public double TouchingArea(in ConvexPieces shapes, int first, int second, out double3 middle, NativeList<double3> outline = default)
        {
            ConvexPiece a = shapes.Pieces[first], b = shapes.Pieces[second];
            double sum = 0.0;
            middle = double3.zero;
            for (int f = 0; f < a.FaceCount; f++)
            {
                ConvexFace face = shapes.Faces[a.FaceStart + f];
                for (int g = 0; g < b.FaceCount; g++)
                {
                    ConvexFace other = shapes.Faces[b.FaceStart + g];
                    double3 normal = other.Normal;
                    if (math.dot((double3)face.Normal, normal) > -0.99999) continue;   // not facing each other
                    double gap = math.dot(normal, SeamTurner.Corner(shapes, a, face, 0) - SeamTurner.Corner(shapes, b, other, 0));
                    if (math.abs(gap) > SeamTurner.TouchTolerance) continue;

                    // What is left of one face inside the other shape's outline is where they touch.
                    polygon.Clear();
                    for (int k = 0; k < face.LoopCount; k++) polygon.Add(SeamTurner.Corner(shapes, a, face, k));
                    for (int h = 0; h < b.FaceCount && polygon.Length > 2; h++)
                        if (h != g) SeamTurner.Trim(shapes, b, shapes.Faces[b.FaceStart + h], ref polygon, ref next);
                    if (outline.IsCreated && polygon.Length > 2) outline.AddRange(polygon.AsArray());
                    double3 area = double3.zero;
                    for (int k = 1; k + 1 < polygon.Length; k++)
                    {
                        double3 triangle = math.cross(polygon[k] - polygon[0], polygon[k + 1] - polygon[0]) * 0.5;
                        area += triangle;
                        middle += math.length(triangle) * (polygon[0] + polygon[k] + polygon[k + 1]) / 3.0;
                    }
                    sum += math.length(area);
                }
            }
            middle = sum > 0.0 ? middle / sum : double3.zero;
            return sum;
        }
    }
}
