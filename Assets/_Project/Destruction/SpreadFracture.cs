using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>
    /// Breaks several touching shapes with one hit (Step 3 slice 3d1). One set of crack points is made
    /// for the whole hit, and every shape is cut by all of them, so the cracks on both sides of a seam
    /// are the same planes and line up.
    ///
    /// Plain numbers in, plain numbers out: which shapes are in reach is decided by <see cref="LiveChunks"/>.
    /// </summary>
    public static class SpreadFracture
    {
        /// <summary>Tries per small point that land in the stone. The best of them is used.</summary>
        private const int TriesPerPoint = 8;

        /// <summary>Limit on tries, because some land in the air between or beside the shapes.</summary>
        private const int MostTriesPerPoint = 64;

        private const int TriesPerLargePoint = 32;

        /// <summary>How far outside a shape (metres) a point still counts as in it, so seams have no gap.</summary>
        private const double SeamTolerance = 1e-6;

        // ---- Distance ----

        /// <summary>The spot in a shape nearest to a point: the point itself when it is inside.</summary>
        public static double3 ClosestPoint(in ConvexPieces shapes, int shape, double3 point)
        {
            ConvexPiece info = shapes.Pieces[shape];
            bool inside = true;
            double bestSquared = double.MaxValue;
            double3 best = point;
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = shapes.Faces[info.FaceStart + f];
                double3 normal = face.Normal;
                double inFront = math.dot(normal, point - Corner(shapes, info, face, 0));
                if (inFront <= 0.0) continue;   // the nearest spot is on a face the point is in front of
                inside = false;

                // Straight down onto the face, if that lands between its edges. Else the nearest edge.
                double3 candidate = point - normal * inFront;
                bool onFace = true;
                for (int k = 0; k < face.LoopCount; k++)
                {
                    double3 a = Corner(shapes, info, face, k), along = Corner(shapes, info, face, k + 1) - a;
                    if (math.dot(math.cross(along, candidate - a), normal) >= 0.0) continue;
                    onFace = false;
                    double3 onEdge = a + along * math.saturate(math.dot(point - a, along) / math.lengthsq(along));
                    Keep(onEdge, point, ref best, ref bestSquared);
                }
                if (onFace) Keep(candidate, point, ref best, ref bestSquared);
            }
            return inside ? point : best;
        }

        private static void Keep(double3 candidate, double3 point, ref double3 best, ref double bestSquared)
        {
            double squared = math.distancesq(candidate, point);
            if (squared >= bestSquared) return;
            best = candidate;
            bestSquared = squared;
        }

        private static double3 Corner(in ConvexPieces shapes, ConvexPiece info, ConvexFace face, int k) =>
            shapes.Corners[info.CornerStart + shapes.Loops[face.LoopStart + k % face.LoopCount]];

        /// <summary>How far a point is in front of the face it is most in front of. 0 or less: inside.</summary>
        public static double Outside(in ConvexPieces shapes, int shape, double3 point)
        {
            ConvexPiece info = shapes.Pieces[shape];
            double outside = double.MinValue;
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = shapes.Faces[info.FaceStart + f];
                outside = math.max(outside, math.dot((double3)face.Normal, point - Corner(shapes, info, face, 0)));
            }
            return outside;
        }

        /// <summary>A face's plane: its direction and one corner on it.</summary>
        internal struct FacePlane
        {
            public double3 Normal, OnFace;
        }

        /// <summary>Copies the planes of a shape's faces, for asking <see cref="Outside(ReadOnlySpan{FacePlane}, double3)"/> often.</summary>
        internal static void LoadPlanes(in ConvexPieces shapes, int shape, Span<FacePlane> planes)
        {
            ConvexPiece info = shapes.Pieces[shape];
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = shapes.Faces[info.FaceStart + f];
                planes[f] = new FacePlane { Normal = face.Normal, OnFace = Corner(shapes, info, face, 0) };
            }
        }

        internal static double Outside(ReadOnlySpan<FacePlane> planes, double3 point)
        {
            double outside = double.MinValue;
            for (int f = 0; f < planes.Length; f++)
                outside = math.max(outside, math.dot(planes[f].Normal, point - planes[f].OnFace));
            return outside;
        }

        // ---- Points ----

        /// <summary>
        /// Replaces <paramref name="points"/> with the crack points of one hit. First the small ones: within
        /// the reach, closest together at the hit, and shared by all shapes. Then the large ones, outside the
        /// reach: up to LargePieces in the shape that was hit and one in each other shape. A shape that lies
        /// completely within the reach gets no large one. The same input always gives the same points.
        /// </summary>
        /// <param name="hitShape">Which of the shapes was hit.</param>
        /// <param name="loose">
        /// Which shapes are already broken off (slice 3e), or nothing if none are. Only points inside a loose shape
        /// break it (see <see cref="Cut"/>), so it gets a large point only if a small one landed in it.
        /// </param>
        public static void Scatter(in ConvexPieces shapes, int hitShape, double3 hit, in FractureAmounts amounts,
            uint seed, NativeList<double3> points, NativeArray<bool> loose = default)
        {
            if (!(amounts.reach > 0f) || !math.isfinite(amounts.reach))
                throw new ArgumentException($"Reach is {amounts.reach}, it must be above 0.", nameof(amounts));
            if (amounts.nearPieces < 1 || amounts.largePieces < 0)
                throw new ArgumentException("Needs at least 1 near piece and no negative counts.", nameof(amounts));
            if (!math.all(math.isfinite(hit))) throw new ArgumentException("The hit is not a real position.", nameof(hit));
            points.Clear();

            var stone = new Sampler(shapes, Allocator.Temp);
            try
            {
                // A hit is found with a collider, so it can lie slightly outside the shape.
                hit = ClosestPoint(shapes, hitShape, hit);
                var random = new HitRandom(seed);
                for (int i = 0; i < amounts.nearPieces; i++)
                    points.Add(NearPoint(shapes, hitShape, hit, amounts.reach, stone, points, ref random));

                int nearCount = points.Length;
                for (int s = 0; s < shapes.Count; s++)
                {
                    if (loose.IsCreated && loose[s] && !HoldsAny(shapes, s, points, nearCount)) continue;
                    int most = s == hitShape ? amounts.largePieces : math.min(1, amounts.largePieces);
                    for (int i = 0; i < most; i++)
                    {
                        if (!TryLargePoint(shapes, s, hit, amounts.reach, stone, points, nearCount, ref random, out double3 p))
                            break;
                        points.Add(p);
                    }
                }
            }
            finally
            {
                stone.Dispose();
            }
        }

        private static double3 NearPoint(in ConvexPieces shapes, int hitShape, double3 hit, double reach, in Sampler stone,
            NativeList<double3> points, ref HitRandom random)
        {
            double3 best = default;
            double bestScore = -1.0;
            int landed = 0;
            for (int attempt = 0; attempt < MostTriesPerPoint && landed < TriesPerPoint; attempt++)
            {
                double3 p = SlideTowardHit(stone.Anywhere(ref random), hit, reach, ref random);
                if (!stone.Holds(shapes, p)) continue;
                landed++;

                // Gap to the other points, compared with the distance from the hit: points close to the hit
                // may sit close together, points further out may not.
                double score = math.sqrt(NearestSquared(p, points, 0)) / (math.distance(p, hit) + 0.1 * reach);
                if (score > bestScore)
                {
                    best = p;
                    bestScore = score;
                }
            }
            // The line from the hit to a spot in the shape that was hit never leaves that shape.
            return landed > 0 ? best : SlideTowardHit(stone.In(hitShape, ref random), hit, reach, ref random);
        }

        private static double3 SlideTowardHit(double3 spot, double3 hit, double reach, ref HitRandom random)
        {
            double3 away = spot - hit;
            double length = math.length(away);
            double slide = random.NextDouble();
            if (length > reach) slide *= reach / length;
            return hit + away * slide;
        }

        /// <summary>
        /// A spot in one shape, outside the reach but at most twice as far, so it boxes the small pieces in at
        /// about the reach. Out of all tries, the one furthest from the other large points.
        /// </summary>
        private static bool TryLargePoint(in ConvexPieces shapes, int shape, double3 hit, double reach, in Sampler stone,
            NativeList<double3> points, int nearCount, ref HitRandom random, out double3 best)
        {
            best = default;
            double bestDistance = -1.0;
            double3 closest = ClosestPoint(shapes, shape, hit);
            for (int attempt = 0; attempt < TriesPerLargePoint; attempt++)
            {
                double3 p = stone.In(shape, ref random);
                double distance = math.distance(p, hit);
                if (distance <= reach) continue;
                if (distance > 2.0 * reach) p = AtDistance(closest, p, hit, 2.0 * reach);

                double nearest = NearestSquared(p, points, points.Length == nearCount ? 0 : nearCount);
                if (nearest > bestDistance)
                {
                    best = p;
                    bestDistance = nearest;
                }
            }
            return bestDistance >= 0.0;
        }

        /// <summary>The spot between a (nearer to the hit) and b (further) that is exactly this far from the hit.</summary>
        private static double3 AtDistance(double3 a, double3 b, double3 hit, double distance)
        {
            double3 along = b - a, from = a - hit;
            double half = math.dot(along, from), squared = math.lengthsq(along);
            double root = math.sqrt(math.max(0.0, half * half - squared * (math.lengthsq(from) - distance * distance)));
            return a + along * math.saturate((root - half) / squared);
        }

        /// <summary>True when a point is in a shape. Stops at the first face it is in front of.</summary>
        private static bool Holds(in ConvexPieces shapes, int shape, double3 point)
        {
            ConvexPiece info = shapes.Pieces[shape];
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = shapes.Faces[info.FaceStart + f];
                if (math.dot((double3)face.Normal, point - Corner(shapes, info, face, 0)) > SeamTolerance) return false;
            }
            return true;
        }

        private static bool HoldsAny(in ConvexPieces shapes, int shape, NativeList<double3> points, int count)
        {
            for (int i = 0; i < count; i++)
                if (Holds(shapes, shape, points[i])) return true;
            return false;
        }

        private static double NearestSquared(double3 p, NativeList<double3> points, int from)
        {
            double nearest = 1e30;
            for (int j = from; j < points.Length; j++) nearest = math.min(nearest, math.distancesq(p, points[j]));
            return nearest;
        }

        /// <summary>
        /// Replaces <paramref name="points"/> with a few points far apart in the stone of all shapes together, for the
        /// large cracks through a whole body (Step 4 slice 4d).
        /// </summary>
        public static void ScatterWide(in ConvexPieces shapes, int count, uint seed, NativeList<double3> points)
        {
            points.Clear();
            var stone = new Sampler(shapes, Allocator.Temp);
            var random = new HitRandom(seed);
            for (int i = 0; i < count; i++)
            {
                double3 best = default;
                double bestDistance = -1.0;
                for (int attempt = 0; attempt < TriesPerWidePoint; attempt++)
                {
                    double3 p = stone.Anywhere(ref random);
                    double nearest = NearestSquared(p, points, 0);
                    if (nearest <= bestDistance) continue;
                    best = p;
                    bestDistance = nearest;
                }
                points.Add(best);
            }
            stone.Dispose();
        }

        /// <summary>Few, so the parts still differ in size.</summary>
        private const int TriesPerWidePoint = 4;

        /// <summary>
        /// Picks random spots in the shapes. Each shape is split into four-cornered solids (its centre plus
        /// one triangle of a face). Picking one by volume, then a spot in it, always lands in the stone.
        /// </summary>
        private struct Sampler : IDisposable
        {
            private NativeList<double3x4> solids;
            private NativeList<double> volumeUpTo;
            private NativeList<int> firstSolid;   // of each shape, plus one entry for the end
            private NativeList<double3x2> boxes;  // lowest and highest corner around each shape

            public Sampler(in ConvexPieces shapes, Allocator allocator)
            {
                solids = new NativeList<double3x4>(256, allocator);
                volumeUpTo = new NativeList<double>(256, allocator);
                firstSolid = new NativeList<int>(shapes.Count + 1, allocator);
                boxes = new NativeList<double3x2>(shapes.Count, allocator);
                double total = 0.0;
                for (int s = 0; s < shapes.Count; s++)
                {
                    firstSolid.Add(solids.Length);
                    ConvexPiece info = shapes.Pieces[s];
                    double3 centre = double3.zero;
                    double3 lo = double.MaxValue, hi = double.MinValue;
                    for (int c = 0; c < info.CornerCount; c++)
                    {
                        double3 corner = shapes.Corners[info.CornerStart + c];
                        centre += corner;
                        lo = math.min(lo, corner);
                        hi = math.max(hi, corner);
                    }
                    centre /= info.CornerCount;
                    // A little bigger than the shape, so the quick check never rules out what the full one allows.
                    boxes.Add(new double3x2(lo - 1e-4, hi + 1e-4));
                    for (int f = 0; f < info.FaceCount; f++)
                    {
                        ConvexFace face = shapes.Faces[info.FaceStart + f];
                        double3 a = Corner(shapes, info, face, 0);
                        for (int k = 1; k + 1 < face.LoopCount; k++)
                        {
                            double3 b = Corner(shapes, info, face, k), c = Corner(shapes, info, face, k + 1);
                            total += math.abs(math.dot(a - centre, math.cross(b - centre, c - centre))) / 6.0;
                            solids.Add(new double3x4(centre, a, b, c));
                            volumeUpTo.Add(total);
                        }
                    }
                }
                firstSolid.Add(solids.Length);
            }

            public void Dispose()
            {
                solids.Dispose();
                volumeUpTo.Dispose();
                firstSolid.Dispose();
                boxes.Dispose();
            }

            /// <summary>True when a point is in any of the shapes. The boxes rule out most shapes quickly.</summary>
            public bool Holds(in ConvexPieces shapes, double3 p)
            {
                for (int s = 0; s < boxes.Length; s++)
                {
                    if (math.any(p < boxes[s].c0) || math.any(p > boxes[s].c1)) continue;
                    if (SpreadFracture.Holds(shapes, s, p)) return true;
                }
                return false;
            }

            public double3 Anywhere(ref HitRandom random) => Pick(0, solids.Length, ref random);

            public double3 In(int shape, ref HitRandom random) =>
                Pick(firstSolid[shape], firstSolid[shape + 1], ref random);

            private double3 Pick(int from, int to, ref HitRandom random)
            {
                double below = from == 0 ? 0.0 : volumeUpTo[from - 1];
                double pick = below + random.NextDouble() * (volumeUpTo[to - 1] - below);
                // The first solid that ends above the pick. The volumes only go up, so halve the stretch until one is left.
                int index = from, last = to - 1;
                while (index < last)
                {
                    int middle = (index + last) / 2;
                    if (volumeUpTo[middle] <= pick) index = middle + 1;
                    else last = middle;
                }
                double3x4 s = solids[index];
                return VoronoiFracture.PointInSolid(s.c0, s.c1, s.c2, s.c3, ref random);
            }
        }

        // ---- Cutting ----

        /// <summary>
        /// Cuts every shape by the same points, except loose ones: each of those is a separate body, so only the
        /// points inside it cut it, and with fewer than two it stays whole. Without this, every new crack would run
        /// through every old piece, and a strong hit on broken stone would make over 1000 pieces. Replaces <paramref name="pieces"/> with the pieces of the
        /// first shape, then of the second and so on, <paramref name="counts"/> with how many each made, and
        /// <paramref name="piecePoints"/> with the point each piece was cut around.
        /// </summary>
        public static void Cut(in ConvexPieces shapes, NativeArray<double3> points, ref ConvexPieces pieces,
            NativeList<int> counts, NativeList<int> piecePoints, NativeArray<bool> loose = default)
        {
            VoronoiFracture.CheckPoints(points);
            pieces.Clear();
            counts.Clear();
            piecePoints.Clear();
            var shape = new ConvexShape(Allocator.Temp);
            var current = new ConvexShape(Allocator.Temp);
            var next = new ConvexShape(Allocator.Temp);
            NativeArray<CrackPlane> planes = AllPlanes(points);
            var inside = new NativeList<double3>(points.Length, Allocator.Temp);
            var insideIndex = new NativeList<int>(points.Length, Allocator.Temp);
            try
            {
                int likely = 0;
                for (int s = 0; s < shapes.Count; s++)
                {
                    shapes.CopyTo(s, ref shape);
                    int before = pieces.Count;
                    if (loose.IsCreated && loose[s])
                    {
                        inside.Clear();
                        insideIndex.Clear();
                        for (int i = 0; i < points.Length; i++)
                        {
                            if (!Holds(shapes, s, points[i])) continue;
                            inside.Add(points[i]);
                            insideIndex.Add(i);
                        }
                        if (inside.Length < 2)
                        {
                            pieces.Add(shape);
                            piecePoints.Add(-1);
                        }
                        else for (int i = 0; i < inside.Length; i++)
                        {
                            if (!VoronoiFracture.CutCell(shape, inside.AsArray(), i, ref current, ref next)) continue;
                            pieces.Add(current);
                            piecePoints.Add(insideIndex[i]);
                        }
                        counts.Add(pieces.Count - before);
                        continue;
                    }
                    for (int i = 0; i < points.Length; i++)
                    {
                        // Most points own nothing of most shapes. Finding that out first saves all their cuts.
                        if (OwnsNothing(shape, points, i, ref likely)) continue;
                        if (!VoronoiFracture.CutCell(shape, PlanesOf(planes, points.Length, i), points[i], ref current, ref next)) continue;
                        pieces.Add(current);
                        piecePoints.Add(i);
                    }
                    counts.Add(pieces.Count - before);
                }
            }
            finally
            {
                shape.Dispose();
                current.Dispose();
                next.Dispose();
                planes.Dispose();
                inside.Dispose();
                insideIndex.Dispose();
            }
        }

        /// <summary>
        /// Gives exactly what <see cref="Cut"/> would give after points were added at the end of the list, but only cuts
        /// the parts that a new point changes. New points must not lie in a loose shape. The "old" lists are the
        /// results of the cut without the new points.
        /// </summary>
        public static void CutWithNewPoints(in ConvexPieces shapes, NativeArray<double3> points, int oldPoints,
            in ConvexPieces oldPieces, NativeList<int> oldCounts, NativeList<int> oldPiecePoints, ref ConvexPieces pieces,
            NativeList<int> counts, NativeList<int> piecePoints, NativeArray<bool> loose)
        {
            VoronoiFracture.CheckPoints(points);
            pieces.Clear();
            counts.Clear();
            piecePoints.Clear();
            var shape = new ConvexShape(Allocator.Temp);
            var current = new ConvexShape(Allocator.Temp);
            var next = new ConvexShape(Allocator.Temp);
            NativeArray<CrackPlane> planes = AllPlanes(points);
            try
            {
                int part = 0;
                int likely = 0;
                for (int s = 0; s < shapes.Count; s++)
                {
                    shapes.CopyTo(s, ref shape);
                    int before = pieces.Count;
                    for (int end = part + oldCounts[s]; part < end; part++)
                    {
                        int point = oldPiecePoints[part];
                        if (loose[s] || !AnyNewCloser(oldPieces, part, points, oldPoints, point)) oldPieces.CopyTo(part, ref current);
                        else if (!VoronoiFracture.CutCell(shape, PlanesOf(planes, points.Length, point), points[point], ref current, ref next)) continue;
                        pieces.Add(current);
                        piecePoints.Add(point);
                    }
                    for (int i = oldPoints; i < points.Length && !loose[s]; i++)
                    {
                        if (OwnsNothing(shape, points, i, ref likely)) continue;
                        if (!VoronoiFracture.CutCell(shape, PlanesOf(planes, points.Length, i), points[i], ref current, ref next)) continue;
                        pieces.Add(current);
                        piecePoints.Add(i);
                    }
                    counts.Add(pieces.Count - before);
                }
            }
            finally
            {
                shape.Dispose();
                current.Dispose();
                next.Dispose();
                planes.Dispose();
            }
        }

        /// <summary>True when a new point is about as close to a corner of a part as the part's own point, or closer.</summary>
        private static bool AnyNewCloser(in ConvexPieces parts, int part, NativeArray<double3> points, int oldPoints, int own)
        {
            ConvexPiece info = parts.Pieces[part];
            ReadOnlySpan<float3> corners = parts.Corners.AsArray().AsReadOnlySpan().Slice(info.CornerStart, info.CornerCount);
            ReadOnlySpan<double3> all = points.AsReadOnlySpan();
            for (int c = 0; c < corners.Length; c++)
            {
                double3 corner = corners[c];
                double limit = math.distancesq(corner, all[own]) + 1e-4;
                for (int i = oldPoints; i < all.Length; i++) if (math.distancesq(corner, all[i]) < limit) return true;
            }
            return false;
        }

        /// <summary>The planes between every two points, worked out once per cut instead of again for every shape.</summary>
        private static NativeArray<CrackPlane> AllPlanes(NativeArray<double3> points)
        {
            var planes = new NativeArray<CrackPlane>(points.Length * points.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < points.Length; i++)
                CrackPlane.Fill(points.AsReadOnlySpan(), i, planes.AsSpan().Slice(i * points.Length, points.Length));
            return planes;
        }

        private static ReadOnlySpan<CrackPlane> PlanesOf(NativeArray<CrackPlane> planes, int count, int i) =>
            planes.AsReadOnlySpan().Slice(i * count, count);

        /// <summary>
        /// True when one other point is closer to every corner, and so to the whole convex shape.
        /// <paramref name="likely"/> remembers the last such point: it is often the one for the next question too.
        /// </summary>
        private static bool OwnsNothing(in ConvexShape shape, NativeArray<double3> points, int i, ref int likely)
        {
            ReadOnlySpan<double3> corners = shape.Corners.AsArray().AsReadOnlySpan(), all = points.AsReadOnlySpan();
            Span<double> own = stackalloc double[corners.Length];
            for (int c = 0; c < corners.Length; c++) own[c] = math.distancesq(corners[c], all[i]);
            if (likely != i && AllCloser(corners, all[likely], own)) return true;
            for (int j = 0; j < all.Length; j++)
            {
                if (j == i || !AllCloser(corners, all[j], own)) continue;
                likely = j;
                return true;
            }
            return false;
        }

        private static bool AllCloser(ReadOnlySpan<double3> corners, double3 point, ReadOnlySpan<double> than)
        {
            for (int c = 0; c < corners.Length; c++) if (!(math.distancesq(corners[c], point) < than[c])) return false;
            return true;
        }
    }
}
