using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>Where one piece sits in the shared lists of <see cref="ConvexPieces"/>.</summary>
    public struct ConvexPiece
    {
        public int CornerStart;
        public int CornerCount;
        public int FaceStart;
        public int FaceCount;
    }

    /// <summary>
    /// The pieces made by a fracture, packed into shared lists (Step 3 slice 3a). It holds complete
    /// shapes, so a piece can be drawn or saved without the seed or the hit that made it.
    /// A face's LoopStart points into <see cref="Loops"/>, and the numbers there count from its
    /// piece's first corner. The owner must call Dispose.
    /// </summary>
    public struct ConvexPieces : IDisposable
    {
        public NativeList<ConvexPiece> Pieces;
        public NativeList<float3> Corners;
        public NativeList<ConvexFace> Faces;
        public NativeList<int> Loops;

        public ConvexPieces(Allocator allocator)
        {
            Pieces = new NativeList<ConvexPiece>(32, allocator);
            Corners = new NativeList<float3>(512, allocator);
            Faces = new NativeList<ConvexFace>(256, allocator);
            Loops = new NativeList<int>(1536, allocator);
        }

        public int Count => Pieces.Length;

        public void Dispose()
        {
            Pieces.Dispose();
            Corners.Dispose();
            Faces.Dispose();
            Loops.Dispose();
        }

        public void Clear()
        {
            Pieces.Clear();
            Corners.Clear();
            Faces.Clear();
            Loops.Clear();
        }

        /// <summary>Adds a copy of a shape as the next piece.</summary>
        public void Add(in ConvexShape shape)
        {
            Pieces.Add(new ConvexPiece
            {
                CornerStart = Corners.Length,
                CornerCount = shape.Corners.Length,
                FaceStart = Faces.Length,
                FaceCount = shape.Faces.Length,
            });
            int loopOffset = Loops.Length;
            for (int i = 0; i < shape.Corners.Length; i++) Corners.Add((float3)shape.Corners[i]);
            for (int i = 0; i < shape.Loops.Length; i++) Loops.Add(shape.Loops[i]);
            for (int i = 0; i < shape.Faces.Length; i++)
            {
                ConvexFace face = shape.Faces[i];
                face.LoopStart += loopOffset;
                Faces.Add(face);
            }
        }

        /// <summary>Replaces the contents of <paramref name="shape"/> with a copy of one piece.</summary>
        public void CopyTo(int piece, ref ConvexShape shape)
        {
            // Spans: one check per list instead of one per value (slice 3f2).
            ConvexPiece info = Pieces[piece];
            ReadOnlySpan<float3> corners = Corners.AsArray().AsReadOnlySpan().Slice(info.CornerStart, info.CornerCount);
            ReadOnlySpan<ConvexFace> faces = Faces.AsArray().AsReadOnlySpan().Slice(info.FaceStart, info.FaceCount);
            ReadOnlySpan<int> loops = Loops.AsArray().AsReadOnlySpan();
            int loopCount = 0;
            for (int f = 0; f < faces.Length; f++) loopCount += faces[f].LoopCount;
            shape.Corners.ResizeUninitialized(corners.Length);
            shape.Faces.ResizeUninitialized(faces.Length);
            shape.Loops.ResizeUninitialized(loopCount);

            Span<double3> toCorners = shape.Corners.AsArray().AsSpan();
            Span<ConvexFace> toFaces = shape.Faces.AsArray().AsSpan();
            Span<int> toLoops = shape.Loops.AsArray().AsSpan();
            for (int i = 0; i < corners.Length; i++) toCorners[i] = corners[i];
            int at = 0;
            for (int f = 0; f < faces.Length; f++)
            {
                ConvexFace face = faces[f];
                loops.Slice(face.LoopStart, face.LoopCount).CopyTo(toLoops.Slice(at));
                face.LoopStart = at;
                at += face.LoopCount;
                toFaces[f] = face;
            }
        }

        /// <summary>Removes a piece and closes the gap, so the pieces after it move one place forward.</summary>
        public void RemoveAt(int piece)
        {
            // A piece's loops sit together, starting at its first face's loop (see Add).
            ConvexPiece gone = Pieces[piece];
            int loopStart = Faces[gone.FaceStart].LoopStart;
            int loopCount = 0;
            for (int f = 0; f < gone.FaceCount; f++) loopCount += Faces[gone.FaceStart + f].LoopCount;

            Corners.RemoveRange(gone.CornerStart, gone.CornerCount);
            Loops.RemoveRange(loopStart, loopCount);
            Faces.RemoveRange(gone.FaceStart, gone.FaceCount);
            Pieces.RemoveAt(piece);

            for (int f = gone.FaceStart; f < Faces.Length; f++)
            {
                ConvexFace face = Faces[f];
                face.LoopStart -= loopCount;
                Faces[f] = face;
            }
            for (int i = piece; i < Pieces.Length; i++)
            {
                ConvexPiece info = Pieces[i];
                info.CornerStart -= gone.CornerCount;
                info.FaceStart -= gone.FaceCount;
                Pieces[i] = info;
            }
        }

        /// <summary>
        /// Removes many pieces in one pass. The same result as <see cref="RemoveAt"/> for each, but that moves everything behind
        /// a piece every time, which took too long for a large collapse (slice L4).
        /// </summary>
        /// <param name="gone">For each piece, whether to remove it.</param>
        public void RemoveWhere(NativeArray<bool> gone)
        {
            Span<float3> corners = Corners.AsArray().AsSpan();
            Span<ConvexFace> faces = Faces.AsArray().AsSpan();
            Span<int> loops = Loops.AsArray().AsSpan();
            int piece = 0, corner = 0, face = 0, loop = 0;
            for (int i = 0; i < Pieces.Length; i++)
            {
                if (gone[i]) continue;
                // Everything of a piece sits together (see Add), and only ever moves forward.
                ConvexPiece info = Pieces[i];
                corners.Slice(info.CornerStart, info.CornerCount).CopyTo(corners.Slice(corner));
                info.CornerStart = corner;
                corner += info.CornerCount;
                int firstFace = face;
                for (int f = 0; f < info.FaceCount; f++)
                {
                    ConvexFace side = faces[info.FaceStart + f];
                    loops.Slice(side.LoopStart, side.LoopCount).CopyTo(loops.Slice(loop));
                    side.LoopStart = loop;
                    loop += side.LoopCount;
                    faces[face++] = side;
                }
                info.FaceStart = firstFace;
                Pieces[piece++] = info;
            }
            Pieces.Length = piece;
            Corners.Length = corner;
            Faces.Length = face;
            Loops.Length = loop;
        }
    }

    /// <summary>The plane halfway between a crack point and another one, seen from the first.</summary>
    internal struct CrackPlane
    {
        public double3 Normal;
        public double Offset;

        /// <summary>The spot halfway between the two points.</summary>
        public double3 Middle;

        /// <summary>Squared distance from the first point to the plane. Infinite for the point itself, which cuts nothing.</summary>
        public double DistanceSquared;

        /// <summary>The planes between point <paramref name="i"/> and every point, in the order of the points.</summary>
        public static void Fill(ReadOnlySpan<double3> points, int i, Span<CrackPlane> planes)
        {
            for (int j = 0; j < points.Length; j++)
            {
                if (j == i)
                {
                    planes[j] = new CrackPlane { DistanceSquared = double.PositiveInfinity };
                    continue;
                }
                double3 normal = math.normalize(points[j] - points[i]), middle = (points[i] + points[j]) * 0.5;
                planes[j] = new CrackPlane
                {
                    Normal = normal,
                    Offset = math.dot(normal, middle),
                    Middle = middle,
                    DistanceSquared = math.distancesq(points[i], points[j]) * 0.25,
                };
            }
        }
    }

    /// <summary>
    /// Breaks one convex shape into convex pieces (Step 3 slice 3a). Points are scattered in the
    /// shape, and each piece is the part of the shape closest to one point (a "Voronoi cell"). It is
    /// found by cutting the shape with the plane halfway between its point and each other point, so
    /// pieces are always convex, fill the shape and do not overlap.
    ///
    /// Plain numbers in, plain numbers out: this knows nothing about spells, power tiers or hardness.
    /// </summary>
    public static class VoronoiFracture
    {
        /// <summary>Two points closer than this (metres) would make a meaningless sliver, so they are refused.</summary>
        public const double MinPointSpacing = 1e-4;

        /// <summary>Tries per point. The try farthest from the points so far wins, which spreads them out.</summary>
        private const int TriesPerPoint = 8;

        /// <summary>Scatters points evenly and breaks the shape. Replaces the contents of <paramref name="pieces"/>.</summary>
        public static void Fracture(in ConvexShape shape, int pieceCount, uint seed, ref ConvexPieces pieces)
        {
            var points = new NativeList<double3>(math.max(1, pieceCount), Allocator.Temp);
            try
            {
                ScatterEvenly(shape, pieceCount, seed, points);
                Fracture(shape, points.AsArray(), ref pieces);
            }
            finally
            {
                points.Dispose();
            }
        }

        /// <summary>
        /// Breaks the shape around the given points. Pieces come out in the order of the points. A
        /// point outside the shape may own none of it and then makes no piece.
        /// </summary>
        public static void Fracture(in ConvexShape shape, NativeArray<double3> points, ref ConvexPieces pieces)
        {
            CheckPoints(points);
            pieces.Clear();
            var current = new ConvexShape(Allocator.Temp);
            var next = new ConvexShape(Allocator.Temp);
            try
            {
                for (int i = 0; i < points.Length; i++)
                {
                    if (CutCell(shape, points, i, ref current, ref next)) pieces.Add(current);
                }
            }
            finally
            {
                current.Dispose();
                next.Dispose();
            }
        }

        internal static void CheckPoints(NativeArray<double3> points)
        {
            if (points.Length < 1) throw new ArgumentException("Fracture needs at least 1 point.", nameof(points));
            for (int i = 0; i < points.Length; i++)
            {
                if (!math.all(math.isfinite(points[i])))
                    throw new ArgumentException($"Point {i} is not a real position.", nameof(points));
                for (int j = 0; j < i; j++)
                {
                    if (math.distance(points[i], points[j]) < MinPointSpacing)
                        throw new ArgumentException($"Points {j} and {i} are in the same place.", nameof(points));
                }
            }
        }

        /// <summary>
        /// Cuts out the part of the shape closest to point <paramref name="i"/> and leaves it in
        /// <paramref name="current"/>. Returns false when the point owns nothing.
        /// </summary>
        internal static bool CutCell(in ConvexShape shape, NativeArray<double3> points, int i, ref ConvexShape current,
            ref ConvexShape next)
        {
            Span<CrackPlane> planes = stackalloc CrackPlane[points.Length];
            CrackPlane.Fill(points.AsReadOnlySpan(), i, planes);
            return CutCell(shape, planes, points[i], ref current, ref next);
        }

        /// <summary>The same with the planes already worked out (<see cref="CrackPlane.Fill"/>), for cutting many shapes.</summary>
        internal static bool CutCell(in ConvexShape shape, ReadOnlySpan<CrackPlane> planes, double3 point, ref ConvexShape current,
            ref ConvexShape next)
        {
            current.CopyFrom(shape);
            ReadOnlySpan<double3> corners = current.Corners.AsArray().AsReadOnlySpan();
            double furthest = FurthestSquared(corners, point);
            for (int j = 0; j < planes.Length; j++)
            {
                // The plane is further from the point than every corner, so it cannot cut. True for most of them. The
                // rounding in this is a billion times smaller than the distance that counts as cutting.
                if (planes[j].DistanceSquared >= furthest) continue;
                if (!ConvexClipper.Cuts(corners, planes[j].Normal, planes[j].Offset)) continue;
                if (!ConvexClipper.Clip(current, planes[j].Normal, planes[j].Offset, ref next)) return false;
                (current, next) = (next, current);
                corners = current.Corners.AsArray().AsReadOnlySpan();
                furthest = FurthestSquared(corners, point);
            }
            return true;
        }

        private static double FurthestSquared(ReadOnlySpan<double3> corners, double3 point)
        {
            double furthest = 0.0;
            for (int c = 0; c < corners.Length; c++) furthest = math.max(furthest, math.distancesq(corners[c], point));
            return furthest;
        }

        /// <summary>
        /// Replaces <paramref name="points"/> with <paramref name="count"/> points inside the shape, spread
        /// out so pieces come out similar in size. The same shape, count and seed give the same points.
        /// </summary>
        public static void ScatterEvenly(in ConvexShape shape, int count, uint seed, NativeList<double3> points)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count), count, "Needs at least 1 point.");
            points.Clear();

            double3 centre = shape.Centre();
            var triangles = new NativeList<int3>(64, Allocator.Temp);
            var volumeUpTo = new NativeList<double>(64, Allocator.Temp);
            try
            {
                double total = SplitByVolume(shape, centre, triangles, volumeUpTo);
                var random = new HitRandom(seed);
                for (int i = 0; i < count; i++)
                {
                    double3 best = default;
                    double bestDistance = -1.0;
                    for (int attempt = 0; attempt < TriesPerPoint; attempt++)
                    {
                        double3 p = PointInside(shape, centre, triangles, volumeUpTo, total, ref random);
                        double nearest = double.MaxValue;
                        for (int j = 0; j < i; j++) nearest = math.min(nearest, math.distancesq(p, points[j]));
                        if (nearest > bestDistance)
                        {
                            best = p;
                            bestDistance = nearest;
                        }
                    }
                    points.Add(best);
                }
            }
            finally
            {
                triangles.Dispose();
                volumeUpTo.Dispose();
            }
        }

        /// <summary>
        /// Splits the shape into four-cornered solids (centre plus one triangle of a face) and returns the
        /// total volume. Picking one by volume, then a random spot in it, always lands inside the shape.
        /// </summary>
        private static double SplitByVolume(in ConvexShape shape, double3 centre, NativeList<int3> triangles,
            NativeList<double> volumeUpTo)
        {
            double total = 0.0;
            for (int f = 0; f < shape.Faces.Length; f++)
            {
                ConvexFace face = shape.Faces[f];
                for (int k = 1; k + 1 < face.LoopCount; k++)
                {
                    var t = new int3(shape.Loops[face.LoopStart], shape.Loops[face.LoopStart + k],
                        shape.Loops[face.LoopStart + k + 1]);
                    total += math.abs(math.dot(shape.Corners[t.x] - centre,
                        math.cross(shape.Corners[t.y] - centre, shape.Corners[t.z] - centre))) / 6.0;
                    triangles.Add(t);
                    volumeUpTo.Add(total);
                }
            }
            if (!(total > 0.0)) throw new ArgumentException("The shape has no volume.", nameof(shape));
            return total;
        }

        private static double3 PointInside(in ConvexShape shape, double3 centre, NativeList<int3> triangles,
            NativeList<double> volumeUpTo, double total, ref HitRandom random)
        {
            double pick = random.NextDouble() * total;
            int index = 0;
            while (index < volumeUpTo.Length - 1 && volumeUpTo[index] <= pick) index++;
            int3 c = triangles[index];
            return PointInSolid(centre, shape.Corners[c.x], shape.Corners[c.y], shape.Corners[c.z], ref random);
        }

        /// <summary>A random spot in the four-cornered solid between these points, evenly spread.</summary>
        internal static double3 PointInSolid(double3 centre, double3 a, double3 b, double3 c, ref HitRandom random)
        {
            // Three random numbers fill a cube. Folding the parts outside back in fills the
            // four-cornered solid evenly.
            double s = random.NextDouble(), t = random.NextDouble(), u = random.NextDouble();
            if (s + t > 1.0)
            {
                s = 1.0 - s;
                t = 1.0 - t;
            }
            if (t + u > 1.0)
            {
                double old = u;
                u = 1.0 - s - t;
                t = 1.0 - old;
            }
            else if (s + t + u > 1.0)
            {
                double old = u;
                u = s + t + u - 1.0;
                s = 1.0 - t - old;
            }
            return centre + (a - centre) * s + (b - centre) * t + (c - centre) * u;
        }
    }
}
