using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>One flat face of a convex shape: a loop of corners, its direction, and whether fracture made it.</summary>
    public struct ConvexFace
    {
        /// <summary>Index of the face's first entry in the loop list.</summary>
        public int LoopStart;

        /// <summary>Number of corners around the face (3 or more).</summary>
        public int LoopCount;

        /// <summary>Outward direction, length 1. Stored, not worked out from corners, so tiny faces stay reliable.</summary>
        public float3 Normal;

        /// <summary>True when a cut made this face, false when it is part of the original outside surface.</summary>
        public bool Interior;
    }

    /// <summary>
    /// One convex solid with any number of flat faces (Step 3 slice 3a). "Convex" means no dents:
    /// a straight line between any two points of the shape stays inside it.
    ///
    /// Corners are stored once and faces refer to them by number. Going around a face's loop
    /// a, b, c, the direction cross(b - a, c - a) points outward, the same rule as SlabMesher.
    ///
    /// Positions are doubles (about 16 digits) while cutting, so rounding does not build up over many
    /// cuts. Finished pieces are stored as floats (<see cref="ConvexPieces"/>).
    /// Burst-friendly: structs and NativeLists only. The owner must call Dispose.
    /// </summary>
    public struct ConvexShape : IDisposable
    {
        public NativeList<double3> Corners;
        public NativeList<int> Loops;
        public NativeList<ConvexFace> Faces;

        public ConvexShape(Allocator allocator)
        {
            Corners = new NativeList<double3>(32, allocator);
            Loops = new NativeList<int>(96, allocator);
            Faces = new NativeList<ConvexFace>(16, allocator);
        }

        public void Dispose()
        {
            Corners.Dispose();
            Loops.Dispose();
            Faces.Dispose();
        }

        public void Clear()
        {
            Corners.Clear();
            Loops.Clear();
            Faces.Clear();
        }

        public void CopyFrom(in ConvexShape other)
        {
            Corners.CopyFrom(other.Corners.AsArray());
            Loops.CopyFrom(other.Loops.AsArray());
            Faces.CopyFrom(other.Faces.AsArray());
        }

        /// <summary>Replaces the contents with a slab: 8 corners in <see cref="SlabGeometry"/> order, 6 outside faces.</summary>
        public void SetFromSlab(NativeArray<float3> slabCorners, int start)
        {
            Clear();
            for (int i = 0; i < SlabGeometry.CornerCount; i++) Corners.Add(slabCorners[start + i]);
            double3 centre = Centre();

            for (int f = 0; f < SlabGeometry.FaceCount; f++)
            {
                int4 q = SlabGeometry.Face(f);
                // Direction from the two diagonals, flipped if it points inward (as in SlabMesher).
                double3 normal = math.normalize(math.cross(Corners[q.z] - Corners[q.x], Corners[q.w] - Corners[q.y]));
                if (math.dot(normal, Corners[q.x] - centre) < 0.0)
                {
                    normal = -normal;
                    q = q.xwzy;
                }
                Faces.Add(new ConvexFace { LoopStart = Loops.Length, LoopCount = 4, Normal = (float3)normal, Interior = false });
                for (int k = 0; k < 4; k++) Loops.Add(q[k]);
            }
        }

        /// <summary>Average of the corners. Always inside a convex shape.</summary>
        public double3 Centre()
        {
            double3 sum = double3.zero;
            for (int i = 0; i < Corners.Length; i++) sum += Corners[i];
            return sum / Corners.Length;
        }
    }

    /// <summary>
    /// Cuts convex shapes with a flat plane, keeping one side (Step 3 slice 3a). This runs hundreds of times per hit, so
    /// it reads and writes lists as spans (one check per list, not one per value) and allocates nothing (slice 3f2).
    /// </summary>
    public static class ConvexClipper
    {
        /// <summary>Corners closer to the plane than this (metres) count as exactly on it.</summary>
        public const double OnPlaneTolerance = 1e-6;

        /// <summary>Working space for one cut.</summary>
        private ref struct Work
        {
            public ReadOnlySpan<double3> Source;
            public Span<double> Distances;   // each source corner's distance past the plane
            public Span<int> NewIndex;       // source corner -> corner in the result, or -1
            public Span<int3> CutEdges;      // (from, to, corner in the result) for each edge cut
            public Span<bool> OnPlane;       // for each corner in the result
            public Span<int2> PlaneEdges;    // kept face edges lying on the plane
            public int CutEdgeCount, PlaneEdgeCount;

            public Span<double3> Corners;
            public Span<int> Loops;
            public Span<ConvexFace> Faces;
            public int CornerCount, LoopCount, FaceCount;
        }

        /// <summary>True when some of the shape lies past the plane, so <see cref="Clip"/> would change it.</summary>
        public static bool Cuts(in ConvexShape source, double3 normal, double offset) =>
            Cuts(source.Corners.AsArray().AsReadOnlySpan(), normal, offset);

        internal static bool Cuts(ReadOnlySpan<double3> corners, double3 normal, double offset)
        {
            for (int i = 0; i < corners.Length; i++)
                if (math.dot(normal, corners[i]) - offset > OnPlaneTolerance) return true;
            return false;
        }

        /// <summary>
        /// Writes the part of <paramref name="source"/> where dot(normal, point) is at most
        /// <paramref name="offset"/> into <paramref name="result"/> (a different shape). The opening left
        /// by the cut is closed with a new interior face. Returns false, with an empty result, when
        /// nothing is left. <paramref name="normal"/> must have length 1.
        /// </summary>
        public static bool Clip(in ConvexShape source, double3 normal, double offset, ref ConvexShape result)
        {
            result.Clear();
            ReadOnlySpan<double3> corners = source.Corners.AsArray().AsReadOnlySpan();
            Span<double> distances = stackalloc double[corners.Length];
            bool anyInside = false, anyOutside = false;
            for (int i = 0; i < corners.Length; i++)
            {
                double d = math.dot(normal, corners[i]) - offset;
                if (math.abs(d) <= OnPlaneTolerance) d = 0.0;
                distances[i] = d;
                anyInside |= d < 0.0;
                anyOutside |= d > 0.0;
            }
            if (!anyInside) return false;
            if (!anyOutside)
            {
                result.CopyFrom(source);
                return true;
            }

            ReadOnlySpan<int> loops = source.Loops.AsArray().AsReadOnlySpan();
            ReadOnlySpan<ConvexFace> faces = source.Faces.AsArray().AsReadOnlySpan();
            // Upper limits: an edge gives at most one new corner, and a face at most two extra loop entries.
            int mostCorners = corners.Length + loops.Length, mostLoops = 2 * loops.Length + 2 * faces.Length;
            result.Corners.ResizeUninitialized(mostCorners);
            result.Loops.ResizeUninitialized(mostLoops);
            result.Faces.ResizeUninitialized(faces.Length + 1);
            Span<int> newIndex = stackalloc int[corners.Length];
            newIndex.Fill(-1);
            Span<int3> cutEdges = stackalloc int3[loops.Length];
            Span<bool> onPlane = stackalloc bool[mostCorners];
            Span<int2> planeEdges = stackalloc int2[loops.Length + 2 * faces.Length];
            var work = new Work
            {
                Source = corners, Distances = distances, NewIndex = newIndex, CutEdges = cutEdges, OnPlane = onPlane,
                PlaneEdges = planeEdges, Corners = result.Corners.AsArray().AsSpan(), Loops = result.Loops.AsArray().AsSpan(),
                Faces = result.Faces.AsArray().AsSpan(),
            };
            for (int f = 0; f < faces.Length; f++) ClipFace(ref work, loops, faces[f]);
            AddCap(ref work, normal);
            result.Corners.ResizeUninitialized(work.CornerCount);
            result.Loops.ResizeUninitialized(work.LoopCount);
            result.Faces.ResizeUninitialized(work.FaceCount);
            return true;
        }

        /// <summary>Copies the kept part of one face, adding a new corner wherever an edge crosses the plane.</summary>
        private static void ClipFace(ref Work work, ReadOnlySpan<int> loops, ConvexFace face)
        {
            // A face with no corner strictly on the kept side adds nothing: the new face covers it.
            ReadOnlySpan<int> loop = loops.Slice(face.LoopStart, face.LoopCount);
            bool keep = false;
            for (int k = 0; k < loop.Length; k++) keep |= work.Distances[loop[k]] < 0.0;
            if (!keep) return;

            int start = work.LoopCount;
            for (int k = 0; k < loop.Length; k++)
            {
                int a = loop[k];
                int b = loop[k + 1 < loop.Length ? k + 1 : 0];
                double da = work.Distances[a], db = work.Distances[b];

                if (da <= 0.0) work.Loops[work.LoopCount++] = KeepCorner(ref work, a);
                if (da < 0.0 && db > 0.0) work.Loops[work.LoopCount++] = CutEdge(ref work, a, b);
                else if (da > 0.0 && db < 0.0) work.Loops[work.LoopCount++] = CutEdge(ref work, b, a);
            }

            int count = work.LoopCount - start;
            for (int k = 0; k < count; k++)
            {
                int a = work.Loops[start + k];
                int b = work.Loops[start + (k + 1 < count ? k + 1 : 0)];
                if (work.OnPlane[a] && work.OnPlane[b]) work.PlaneEdges[work.PlaneEdgeCount++] = new int2(a, b);
            }
            face.LoopStart = start;
            face.LoopCount = count;
            work.Faces[work.FaceCount++] = face;
        }

        private static int KeepCorner(ref Work work, int corner)
        {
            if (work.NewIndex[corner] < 0)
            {
                work.NewIndex[corner] = work.CornerCount;
                work.Corners[work.CornerCount] = work.Source[corner];
                work.OnPlane[work.CornerCount++] = work.Distances[corner] == 0.0;
            }
            return work.NewIndex[corner];
        }

        /// <summary>
        /// The corner where an edge crosses the plane. The two faces beside the edge must share one
        /// corner, so it is made once and looked up the second time.
        /// </summary>
        private static int CutEdge(ref Work work, int inside, int outside)
        {
            for (int i = 0; i < work.CutEdgeCount; i++)
            {
                int3 cut = work.CutEdges[i];
                if (cut.x == inside && cut.y == outside) return cut.z;
            }
            double t = work.Distances[inside] / (work.Distances[inside] - work.Distances[outside]);
            int index = work.CornerCount++;
            work.Corners[index] = math.lerp(work.Source[inside], work.Source[outside], t);
            work.OnPlane[index] = true;
            work.CutEdges[work.CutEdgeCount++] = new int3(inside, outside, index);
            return index;
        }

        /// <summary>
        /// Closes the opening. In a closed solid every edge is used by two faces, once in each
        /// direction. Edges on the plane used only once are the rim of the opening, and walking
        /// them backwards gives the new face. No angles or sorting, so rounding cannot reorder it.
        /// </summary>
        private static void AddCap(ref Work work, double3 normal)
        {
            // Drop edges used in both directions: those are already closed. A twin is always later in
            // the list, because an earlier one would have removed them both already.
            Span<int2> edges = work.PlaneEdges.Slice(0, work.PlaneEdgeCount);
            int at = 0;
            while (at < edges.Length)
            {
                int twin = -1;
                for (int i = 0; i < edges.Length && twin < 0; i++)
                    if (edges[i].x == edges[at].y && edges[i].y == edges[at].x) twin = i;
                if (twin < 0)
                {
                    at++;
                    continue;
                }
                edges = Remove(edges, twin);
                edges = Remove(edges, at);
            }
            if (edges.Length == 0) return;

            int start = work.LoopCount;
            int first = edges[0].y;
            int current = first;
            do
            {
                int edge = -1;
                for (int i = 0; i < edges.Length && edge < 0; i++) if (edges[i].y == current) edge = i;
                if (edge < 0 || work.LoopCount - start >= edges.Length)
                    throw new InvalidOperationException("Cut left an opening that is not one closed loop.");
                work.Loops[work.LoopCount++] = current;
                current = edges[edge].x;
            }
            while (current != first);

            if (work.LoopCount - start != edges.Length)
                throw new InvalidOperationException("Cut left more than one opening.");
            work.Faces[work.FaceCount++] = new ConvexFace
            {
                LoopStart = start,
                LoopCount = edges.Length,
                Normal = (float3)normal,
                Interior = true,
            };
        }

        private static Span<int2> Remove(Span<int2> edges, int index)
        {
            edges.Slice(index + 1).CopyTo(edges.Slice(index));
            return edges.Slice(0, edges.Length - 1);
        }
    }
}
