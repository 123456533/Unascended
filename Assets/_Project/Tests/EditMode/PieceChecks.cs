using System.Collections.Generic;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Tests
{
    /// <summary>
    /// Geometry checks for fracture pieces, shared by the fracture tests (Step 3 slice 3a). They look
    /// only at the finished pieces and do not reuse any fracture code.
    /// </summary>
    public static class PieceChecks
    {
        // Pieces are stored as floats, up to 20 m from the origin, where rounding is about 0.000002 m.
        public const double DistanceTolerance = 2e-5;

        /// <summary>
        /// Null if the piece is a closed convex solid, else what is wrong. Closed: every edge is used
        /// by exactly two faces, once in each direction. Convex: no corner is in front of any face.
        /// </summary>
        public static string Problem(in ConvexPieces p, int piece)
        {
            ConvexPiece info = p.Pieces[piece];
            var edges = new HashSet<int2>();
            var used = new HashSet<int>();
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = p.Faces[info.FaceStart + f];
                if (face.LoopCount < 3) return $"face {f} has {face.LoopCount} corners";
                double3 normal = face.Normal;
                if (math.abs(math.length(normal) - 1.0) > 1e-5) return $"face {f}: direction is not length 1";

                double3 first = Corner(p, info, face, 0);
                for (int k = 0; k < face.LoopCount; k++)
                {
                    int a = p.Loops[face.LoopStart + k];
                    int b = p.Loops[face.LoopStart + (k + 1) % face.LoopCount];
                    if (a < 0 || a >= info.CornerCount) return $"face {f} uses corner {a}, which does not exist";
                    used.Add(a);
                    if (!edges.Add(new int2(a, b))) return $"edge {a}-{b} is used twice in the same direction";
                    double off = math.dot(normal, Corner(p, info, face, k) - first);
                    if (math.abs(off) > DistanceTolerance) return $"face {f} is not flat (off by {off} m)";
                }
                for (int c = 0; c < info.CornerCount; c++)
                {
                    double off = math.dot(normal, p.Corners[info.CornerStart + c] - first);
                    if (off > DistanceTolerance) return $"corner {c} sticks out past face {f} by {off} m";
                }
                // The corner order must agree with the stored direction. Skip faces too small to tell.
                double3 area = AreaVector(p, info, face);
                if (math.length(area) > 1e-6 && math.dot(math.normalize(area), normal) < 0.99)
                    return $"face {f}: corner order does not match its direction";
            }
            foreach (int2 e in edges)
            {
                if (!edges.Contains(e.yx)) return $"edge {e.x}-{e.y} has a face on one side only (a hole)";
            }
            if (used.Count != info.CornerCount) return "has corners that no face uses";
            // Euler's rule for a closed solid without holes: corners - edges + faces = 2.
            if (info.CornerCount - edges.Count / 2 + info.FaceCount != 2) return "is not one simple solid";
            return null;
        }

        /// <summary>Volume in cubic metres, adding up signed four-cornered solids from the first corner.</summary>
        public static double Volume(in ConvexPieces p, int piece)
        {
            ConvexPiece info = p.Pieces[piece];
            double3 origin = p.Corners[info.CornerStart];
            double sum = 0.0;
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = p.Faces[info.FaceStart + f];
                double3 a = Corner(p, info, face, 0) - origin;
                for (int k = 1; k + 1 < face.LoopCount; k++)
                {
                    sum += math.dot(a, math.cross(Corner(p, info, face, k) - origin,
                        Corner(p, info, face, k + 1) - origin)) / 6.0;
                }
            }
            return sum;
        }

        public static double TotalVolume(in ConvexPieces p)
        {
            double sum = 0.0;
            for (int i = 0; i < p.Count; i++) sum += Volume(p, i);
            return sum;
        }

        /// <summary>Total area, in square metres, of all interior faces or of all outside faces.</summary>
        public static double Area(in ConvexPieces p, bool interior)
        {
            double sum = 0.0;
            for (int i = 0; i < p.Count; i++)
            {
                ConvexPiece info = p.Pieces[i];
                for (int f = 0; f < info.FaceCount; f++)
                {
                    ConvexFace face = p.Faces[info.FaceStart + f];
                    if (face.Interior == interior) sum += math.length(AreaVector(p, info, face));
                }
            }
            return sum;
        }

        /// <summary>
        /// The smallest distance between two parallel planes that hold the piece between them, trying the
        /// direction of each of its faces.
        /// </summary>
        public static double Thickness(in ConvexPieces p, int piece)
        {
            ConvexPiece info = p.Pieces[piece];
            double thickness = double.MaxValue;
            for (int f = 0; f < info.FaceCount; f++)
            {
                Project(p, info, p.Faces[info.FaceStart + f].Normal, out double lo, out double hi);
                thickness = math.min(thickness, hi - lo);
            }
            return thickness;
        }

        /// <summary>
        /// True if two pieces share some volume (touching does not count). Separating-axis test: two
        /// convex solids are apart exactly when, along some direction, their shadows do not overlap.
        /// It is enough to try each face direction and each cross of two edge directions.
        /// </summary>
        public static bool Overlap(in ConvexPieces p, int pieceA, int pieceB)
        {
            ConvexPiece a = p.Pieces[pieceA], b = p.Pieces[pieceB];
            for (int f = 0; f < a.FaceCount; f++)
                if (Separates(p, a, b, p.Faces[a.FaceStart + f].Normal)) return false;
            for (int f = 0; f < b.FaceCount; f++)
                if (Separates(p, a, b, p.Faces[b.FaceStart + f].Normal)) return false;

            List<double3> edgesA = EdgeDirections(p, a), edgesB = EdgeDirections(p, b);
            foreach (double3 ea in edgesA)
            {
                foreach (double3 eb in edgesB)
                {
                    double3 axis = math.cross(ea, eb);
                    double length = math.length(axis);
                    if (length < 1e-4) continue;   // nearly parallel edges
                    if (Separates(p, a, b, axis / length)) return false;
                }
            }
            return true;
        }

        private static bool Separates(in ConvexPieces p, ConvexPiece a, ConvexPiece b, double3 axis)
        {
            Project(p, a, axis, out double loA, out double hiA);
            Project(p, b, axis, out double loB, out double hiB);
            return math.min(hiA, hiB) - math.max(loA, loB) <= DistanceTolerance;
        }

        private static void Project(in ConvexPieces p, ConvexPiece piece, double3 axis, out double lo, out double hi)
        {
            lo = double.MaxValue;
            hi = double.MinValue;
            for (int c = 0; c < piece.CornerCount; c++)
            {
                double x = math.dot(p.Corners[piece.CornerStart + c], axis);
                lo = math.min(lo, x);
                hi = math.max(hi, x);
            }
        }

        private static List<double3> EdgeDirections(in ConvexPieces p, ConvexPiece info)
        {
            var directions = new List<double3>();
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = p.Faces[info.FaceStart + f];
                for (int k = 0; k < face.LoopCount; k++)
                {
                    // Each edge appears once in each direction; one of them is enough.
                    if (p.Loops[face.LoopStart + k] > p.Loops[face.LoopStart + (k + 1) % face.LoopCount]) continue;
                    double3 d = Corner(p, info, face, k + 1) - Corner(p, info, face, k);
                    double length = math.length(d);
                    if (length > 1e-4) directions.Add(d / length);
                }
            }
            return directions;
        }

        private static double3 AreaVector(in ConvexPieces p, ConvexPiece info, ConvexFace face)
        {
            double3 a = Corner(p, info, face, 0);
            double3 sum = double3.zero;
            for (int k = 1; k + 1 < face.LoopCount; k++)
                sum += math.cross(Corner(p, info, face, k) - a, Corner(p, info, face, k + 1) - a);
            return sum * 0.5;
        }

        private static double3 Corner(in ConvexPieces p, ConvexPiece info, ConvexFace face, int k) =>
            p.Corners[info.CornerStart + p.Loops[face.LoopStart + k % face.LoopCount]];

        /// <summary>An axis-aligned box in slab corner order. The caller disposes it.</summary>
        public static NativeArray<float3> Box(float3 min, float3 max)
        {
            var c = new NativeArray<float3>(8, Allocator.Persistent);
            for (int level = 0; level < 2; level++)
            {
                float y = level == 0 ? min.y : max.y;
                c[level * 4 + 0] = new float3(max.x, y, min.z);
                c[level * 4 + 1] = new float3(max.x, y, max.z);
                c[level * 4 + 2] = new float3(min.x, y, max.z);
                c[level * 4 + 3] = new float3(min.x, y, min.z);
            }
            return c;
        }
    }
}
