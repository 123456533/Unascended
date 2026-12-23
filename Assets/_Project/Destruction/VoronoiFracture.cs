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
            ConvexPiece info = Pieces[piece];
            shape.Clear();
            for (int i = 0; i < info.CornerCount; i++) shape.Corners.Add(Corners[info.CornerStart + i]);
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = Faces[info.FaceStart + f];
                int from = face.LoopStart;
                face.LoopStart = shape.Loops.Length;
                for (int k = 0; k < face.LoopCount; k++) shape.Loops.Add(Loops[from + k]);
                shape.Faces.Add(face);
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

        /// <summary>More tries for large pieces, because tries inside the reach do not count.</summary>
        private const int TriesPerLargePoint = 32;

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

        /// <summary>Breaks the shape around a hit, with the smallest pieces near it (Step 3 slice 3c).</summary>
        public static void FractureAround(in ConvexShape shape, double3 hit, in FractureAmounts amounts, uint seed,
            ref ConvexPieces pieces)
        {
            var points = new NativeList<double3>(32, Allocator.Temp);
            try
            {
                ScatterAround(shape, hit, amounts, seed, points);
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
            var clipper = new ConvexClipper(Allocator.Temp);
            try
            {
                for (int i = 0; i < points.Length; i++)
                {
                    if (CutCell(shape, points, i, ref current, ref next, ref clipper)) pieces.Add(current);
                }
            }
            finally
            {
                current.Dispose();
                next.Dispose();
                clipper.Dispose();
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
            ref ConvexShape next, ref ConvexClipper clipper)
        {
            current.CopyFrom(shape);
            for (int j = 0; j < points.Length; j++)
            {
                if (j == i) continue;
                double3 normal = math.normalize(points[j] - points[i]);
                double offset = math.dot(normal, (points[i] + points[j]) * 0.5);
                if (!ConvexClipper.Cuts(current, normal, offset)) continue;
                if (!clipper.Clip(current, normal, offset, ref next)) return false;
                (current, next) = (next, current);
            }
            return true;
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
        /// Replaces <paramref name="points"/> with points crowded around a hit (Step 3 slice 3c): first the
        /// near ones, no further than the reach and closest together at the hit, then up to LargePieces
        /// ones outside the reach. Fewer large ones when little of the shape lies out there. All points
        /// are inside the shape. The same input always gives the same points.
        /// </summary>
        public static void ScatterAround(in ConvexShape shape, double3 hit, in FractureAmounts amounts, uint seed,
            NativeList<double3> points)
        {
            if (!(amounts.reach > 0f) || !math.isfinite(amounts.reach))
                throw new ArgumentException($"Reach is {amounts.reach}, it must be above 0.", nameof(amounts));
            if (amounts.nearPieces < 1 || amounts.largePieces < 0)
                throw new ArgumentException("Needs at least 1 near piece and no negative counts.", nameof(amounts));
            if (!math.all(math.isfinite(hit))) throw new ArgumentException("The hit is not a real position.", nameof(hit));
            points.Clear();

            double3 centre = shape.Centre();
            var triangles = new NativeList<int3>(64, Allocator.Temp);
            var volumeUpTo = new NativeList<double>(64, Allocator.Temp);
            try
            {
                double total = SplitByVolume(shape, centre, triangles, volumeUpTo);
                hit = PullInside(shape, centre, hit);
                var random = new HitRandom(seed);

                for (int i = 0; i < amounts.nearPieces; i++)
                {
                    double3 best = default;
                    double bestScore = -1.0;
                    for (int attempt = 0; attempt < TriesPerPoint; attempt++)
                    {
                        // Slide a random spot in the shape toward the hit. The line between them stays
                        // inside, because the shape is convex.
                        double3 away = PointInside(shape, centre, triangles, volumeUpTo, total, ref random) - hit;
                        double length = math.length(away);
                        double slide = random.NextDouble();
                        if (length > amounts.reach) slide *= amounts.reach / length;
                        double3 p = hit + away * slide;

                        // Gap to the other points, compared with the distance from the hit: points close
                        // to the hit may sit close together, points further out may not.
                        double score = math.sqrt(NearestSquared(p, points, 0)) /
                                       (math.distance(p, hit) + 0.1 * amounts.reach);
                        if (score > bestScore)
                        {
                            best = p;
                            bestScore = score;
                        }
                    }
                    points.Add(best);
                }

                // Large points sit at most twice the reach away. The crack between two points is halfway,
                // so this boxes the near pieces in at about the reach instead of letting them spread.
                int nearCount = points.Length;
                for (int i = 0; i < amounts.largePieces; i++)
                {
                    double3 best = default;
                    double bestDistance = -1.0;
                    for (int attempt = 0; attempt < TriesPerLargePoint; attempt++)
                    {
                        double3 away = PointInside(shape, centre, triangles, volumeUpTo, total, ref random) - hit;
                        double length = math.length(away);
                        if (length <= amounts.reach) continue;
                        double3 p = hit + away * math.min(1.0, 2.0 * amounts.reach / length);

                        // Furthest from the other large points, so they end up on different sides of the hit.
                        double nearest = NearestSquared(p, points, i == 0 ? 0 : nearCount);
                        if (nearest > bestDistance)
                        {
                            best = p;
                            bestDistance = nearest;
                        }
                    }
                    if (bestDistance < 0.0) break;
                    points.Add(best);
                }
            }
            finally
            {
                triangles.Dispose();
                volumeUpTo.Dispose();
            }
        }

        private static double NearestSquared(double3 p, NativeList<double3> points, int from)
        {
            double nearest = 1e30;
            for (int j = from; j < points.Length; j++) nearest = math.min(nearest, math.distancesq(p, points[j]));
            return nearest;
        }

        /// <summary>
        /// A hit is found with a collider, so it can lie slightly outside the shape. Moves it toward the
        /// centre until it is inside. A point already inside does not move.
        /// </summary>
        private static double3 PullInside(in ConvexShape shape, double3 centre, double3 hit)
        {
            double keep = 1.0;
            for (int f = 0; f < shape.Faces.Length; f++)
            {
                ConvexFace face = shape.Faces[f];
                double3 onFace = shape.Corners[shape.Loops[face.LoopStart]];
                double hitOut = math.dot(face.Normal, hit - onFace);
                double centreIn = math.dot(face.Normal, onFace - centre);
                if (hitOut > 0.0) keep = math.min(keep, centreIn / (centreIn + hitOut));
            }
            return centre + (hit - centre) * keep;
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
