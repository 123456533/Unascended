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
    /// Cuts convex shapes with a flat plane, keeping one side (Step 3 slice 3a). Holds working lists
    /// that are reused from cut to cut, so cutting allocates nothing once they have grown.
    /// </summary>
    public struct ConvexClipper : IDisposable
    {
        /// <summary>Corners closer to the plane than this (metres) count as exactly on it.</summary>
        public const double OnPlaneTolerance = 1e-6;

        private NativeList<double> distances;   // each source corner's distance past the plane
        private NativeList<int> newIndex;       // source corner -> corner in the result, or -1
        private NativeList<int3> cutEdges;      // (from, to, corner in the result) for each edge cut
        private NativeList<bool> onPlane;       // for each corner in the result
        private NativeList<int2> planeEdges;    // kept face edges lying on the plane

        public ConvexClipper(Allocator allocator)
        {
            distances = new NativeList<double>(32, allocator);
            newIndex = new NativeList<int>(32, allocator);
            cutEdges = new NativeList<int3>(32, allocator);
            onPlane = new NativeList<bool>(32, allocator);
            planeEdges = new NativeList<int2>(32, allocator);
        }

        public void Dispose()
        {
            distances.Dispose();
            newIndex.Dispose();
            cutEdges.Dispose();
            onPlane.Dispose();
            planeEdges.Dispose();
        }

        /// <summary>True when some of the shape lies past the plane, so <see cref="Clip"/> would change it.</summary>
        public static bool Cuts(in ConvexShape source, double3 normal, double offset)
        {
            for (int i = 0; i < source.Corners.Length; i++)
                if (math.dot(normal, source.Corners[i]) - offset > OnPlaneTolerance) return true;
            return false;
        }

        /// <summary>
        /// Writes the part of <paramref name="source"/> where dot(normal, point) is at most
        /// <paramref name="offset"/> into <paramref name="result"/> (a different shape). The opening left
        /// by the cut is closed with a new interior face. Returns false, with an empty result, when
        /// nothing is left. <paramref name="normal"/> must have length 1.
        /// </summary>
        public bool Clip(in ConvexShape source, double3 normal, double offset, ref ConvexShape result)
        {
            result.Clear();
            distances.Clear();
            newIndex.Clear();
            cutEdges.Clear();
            onPlane.Clear();
            planeEdges.Clear();

            bool anyInside = false, anyOutside = false;
            for (int i = 0; i < source.Corners.Length; i++)
            {
                double d = math.dot(normal, source.Corners[i]) - offset;
                if (math.abs(d) <= OnPlaneTolerance) d = 0.0;
                distances.Add(d);
                newIndex.Add(-1);
                anyInside |= d < 0.0;
                anyOutside |= d > 0.0;
            }
            if (!anyInside) return false;
            if (!anyOutside)
            {
                result.CopyFrom(source);
                return true;
            }

            for (int f = 0; f < source.Faces.Length; f++) ClipFace(source, source.Faces[f], ref result);
            AddCap(normal, ref result);
            return true;
        }

        /// <summary>Copies the kept part of one face, adding a new corner wherever an edge crosses the plane.</summary>
        private void ClipFace(in ConvexShape source, ConvexFace face, ref ConvexShape result)
        {
            // A face with no corner strictly on the kept side adds nothing: the new face covers it.
            bool keep = false;
            for (int k = 0; k < face.LoopCount; k++) keep |= distances[source.Loops[face.LoopStart + k]] < 0.0;
            if (!keep) return;

            int start = result.Loops.Length;
            for (int k = 0; k < face.LoopCount; k++)
            {
                int a = source.Loops[face.LoopStart + k];
                int b = source.Loops[face.LoopStart + (k + 1) % face.LoopCount];
                double da = distances[a], db = distances[b];

                if (da <= 0.0) result.Loops.Add(KeepCorner(source, a, ref result));
                if (da < 0.0 && db > 0.0) result.Loops.Add(CutEdge(source, a, b, ref result));
                else if (da > 0.0 && db < 0.0) result.Loops.Add(CutEdge(source, b, a, ref result));
            }

            int count = result.Loops.Length - start;
            for (int k = 0; k < count; k++)
            {
                int a = result.Loops[start + k];
                int b = result.Loops[start + (k + 1) % count];
                if (onPlane[a] && onPlane[b]) planeEdges.Add(new int2(a, b));
            }
            face.LoopStart = start;
            face.LoopCount = count;
            result.Faces.Add(face);
        }

        private int KeepCorner(in ConvexShape source, int corner, ref ConvexShape result)
        {
            if (newIndex[corner] < 0)
            {
                newIndex[corner] = result.Corners.Length;
                result.Corners.Add(source.Corners[corner]);
                onPlane.Add(distances[corner] == 0.0);
            }
            return newIndex[corner];
        }

        /// <summary>
        /// The corner where an edge crosses the plane. The two faces beside the edge must share one
        /// corner, so it is made once and looked up the second time.
        /// </summary>
        private int CutEdge(in ConvexShape source, int inside, int outside, ref ConvexShape result)
        {
            for (int i = 0; i < cutEdges.Length; i++)
            {
                if (cutEdges[i].x == inside && cutEdges[i].y == outside) return cutEdges[i].z;
            }
            double t = distances[inside] / (distances[inside] - distances[outside]);
            int index = result.Corners.Length;
            result.Corners.Add(math.lerp(source.Corners[inside], source.Corners[outside], t));
            onPlane.Add(true);
            cutEdges.Add(new int3(inside, outside, index));
            return index;
        }

        /// <summary>
        /// Closes the opening. In a closed solid every edge is used by two faces, once in each
        /// direction. Edges on the plane used only once are the rim of the opening, and walking
        /// them backwards gives the new face. No angles or sorting, so rounding cannot reorder it.
        /// </summary>
        private void AddCap(double3 normal, ref ConvexShape result)
        {
            // Drop edges used in both directions: those are already closed. A twin is always later in
            // the list, because an earlier one would have removed them both already.
            int at = 0;
            while (at < planeEdges.Length)
            {
                int twin = FindPlaneEdge(planeEdges[at].yx);
                if (twin < 0)
                {
                    at++;
                    continue;
                }
                planeEdges.RemoveAt(twin);
                planeEdges.RemoveAt(at);
            }
            if (planeEdges.Length == 0) return;

            int start = result.Loops.Length;
            int first = planeEdges[0].y;
            int current = first;
            do
            {
                int edge = -1;
                for (int i = 0; i < planeEdges.Length; i++)
                {
                    if (planeEdges[i].y == current) { edge = i; break; }
                }
                if (edge < 0 || result.Loops.Length - start >= planeEdges.Length)
                    throw new InvalidOperationException("Cut left an opening that is not one closed loop.");
                result.Loops.Add(current);
                current = planeEdges[edge].x;
            }
            while (current != first);

            if (result.Loops.Length - start != planeEdges.Length)
                throw new InvalidOperationException("Cut left more than one opening.");
            result.Faces.Add(new ConvexFace
            {
                LoopStart = start,
                LoopCount = planeEdges.Length,
                Normal = (float3)normal,
                Interior = true,
            });
        }

        private int FindPlaneEdge(int2 edge)
        {
            for (int i = 0; i < planeEdges.Length; i++)
            {
                if (planeEdges[i].x == edge.x && planeEdges[i].y == edge.y) return i;
            }
            return -1;
        }
    }
}
