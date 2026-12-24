using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>
    /// Turns cracks back before the edge of an undamaged slab (Step 3 slice 3e2). A small piece that reaches such an
    /// edge would end in a straight line there. Each slab touched like that gets one extra crack point just behind the
    /// seam. The point takes the stone along the seam as a large leftover, so the small pieces end
    /// in an irregular crack a little before it. The undamaged slab itself is not cut.
    ///
    /// New points only take room from the pieces that were there, so no piece can reach another slab because of them.
    /// </summary>
    internal static class SeamTurner
    {
        /// <summary>How far apart (metres) two faces can be and still touch.</summary>
        internal const double TouchTolerance = 1e-4;

        /// <summary>Touching areas under 1 square centimetre are ignored.</summary>
        private const double LeastArea = 1e-4;

        /// <summary>The extra point lies between these distances (metres) behind the seam.</summary>
        private const double LeastBehind = 0.01, MostBehind = 0.3;

        /// <summary>
        /// Spots checked along each side of a slab's face. They only depend on the slab, not on the touching pieces, so a
        /// rounding difference in the hit does not move the extra points.
        /// </summary>
        private const int SpotsAcross = 12;

        private const int SpotsPerFace = SpotsAcross * SpotsAcross;

        /// <summary>
        /// Adds one crack point for every whole slab that a small piece touches across a seam, over a length of at least
        /// <paramref name="leastTouch"/> metres. Old pieces and old cracks are left alone. Returns how many were added.
        /// </summary>
        /// <param name="taken">Chunks that this hit cuts.</param>
        /// <param name="partPoints">The crack point of each part. Only those below smallPoints are small pieces.</param>
        public static int AddPoints(in ConvexPieces all, NativeList<LiveChunk> chunks, NativeArray<bool> taken, in ConvexPieces parts,
            NativeArray<int> partPoints, int smallPoints, double leastTouch, uint seed, NativeList<double3> points)
        {
            int before = points.Length;
            var boxes = new NativeArray<double3x2>(parts.Count, Allocator.Temp);
            for (int p = 0; p < parts.Count; p++) boxes[p] = Box(parts, p);
            var polygon = new NativeList<double3>(16, Allocator.Temp);
            var next = new NativeList<double3>(16, Allocator.Temp);
            // For each spot on the slab's faces: the squared distance to the crack point of the small piece there, or 0.
            var touched = new NativeArray<double>(SpotsPerFace * SlabGeometry.FaceCount, Allocator.Temp);
            var spots = new NativeArray<double3>(SpotsPerFace * SlabGeometry.FaceCount, Allocator.Temp);
            for (int s = 0; s < chunks.Length; s++)
            {
                if (taken[s] || chunks[s].Level != ChunkLevel.Slab) continue;
                double3x2 box = Box(all, s);
                bool any = false;
                for (int p = 0; p < parts.Count; p++)
                {
                    if (partPoints[p] < 0 || partPoints[p] >= smallPoints || !Meet(box, boxes[p])) continue;
                    if (!any)
                    {
                        touched.AsSpan().Clear();
                        FillSpots(all, s, spots.AsSpan());
                    }
                    any = true;
                    MarkTouching(parts, p, boxes[p], all, s, leastTouch, points[partPoints[p]], touched, spots, ref polygon, ref next);
                }
                if (any && TryBestPoint(all, s, touched, spots, points, HitSeed.For(seed, chunks[s].Id), out double3 best)) points.Add(best);
            }
            boxes.Dispose();
            polygon.Dispose();
            next.Dispose();
            touched.Dispose();
            spots.Dispose();
            return points.Length - before;
        }

        private static void MarkTouching(in ConvexPieces parts, int part, in double3x2 partBox, in ConvexPieces all, int slab,
            double leastTouch, double3 point, NativeArray<double> touchedSpots, NativeArray<double3> allSpots, ref NativeList<double3> polygon,
            ref NativeList<double3> next)
        {
            Span<double> touched = touchedSpots.AsSpan();
            ReadOnlySpan<double3> spots = allSpots.AsReadOnlySpan();
            Span<SpreadFracture.FacePlane> partPlanes = stackalloc SpreadFracture.FacePlane[parts.Pieces[part].FaceCount];
            SpreadFracture.LoadPlanes(parts, part, partPlanes);
            ConvexPiece a = parts.Pieces[part], b = all.Pieces[slab];
            for (int f = 0; f < a.FaceCount; f++)
            {
                ConvexFace face = parts.Faces[a.FaceStart + f];
                if (face.Interior) continue;   // a crack, not a seam
                for (int g = 0; g < b.FaceCount; g++)
                {
                    ConvexFace other = all.Faces[b.FaceStart + g];
                    double3 normal = other.Normal;
                    if (math.dot((double3)face.Normal, normal) > -0.99999) continue;
                    if (math.abs(math.dot(normal, Corner(parts, a, face, 0) - Corner(all, b, other, 0))) > TouchTolerance) continue;

                    // What is left of the piece's face inside the slab's outline is where they touch.
                    polygon.Clear();
                    for (int k = 0; k < face.LoopCount; k++) polygon.Add(Corner(parts, a, face, k));
                    for (int h = 0; h < b.FaceCount && polygon.Length > 2; h++)
                        if (h != g) Trim(all, b, all.Faces[b.FaceStart + h], ref polygon, ref next);
                    if (polygon.Length < 3 || !BigEnough(polygon, leastTouch)) continue;

                    for (int i = 0; i < SpotsPerFace; i++)
                    {
                        double3 spot = spots[g * SpotsPerFace + i];
                        if (math.any(spot < partBox.c0) || math.any(spot > partBox.c1)) continue;
                        if (SpreadFracture.Outside(partPlanes, spot) <= TouchTolerance)
                            touched[g * SpotsPerFace + i] = math.distancesq(spot, point);
                    }
                }
            }
        }

        /// <summary>
        /// All spots of a slab, side by side. The outer rows lie almost on the edges of its four-cornered faces.
        /// </summary>
        private static void FillSpots(in ConvexPieces all, int slab, Span<double3> spots)
        {
            ConvexPiece info = all.Pieces[slab];
            for (int g = 0; g < info.FaceCount; g++)
            {
                ConvexFace face = all.Faces[info.FaceStart + g];
                double3 a = Corner(all, info, face, 0), b = Corner(all, info, face, 1), c = Corner(all, info, face, 2), d = Corner(all, info, face, 3);
                for (int i = 0; i < SpotsPerFace; i++)
                {
                    double u = 0.005 + 0.99 * (i % SpotsAcross) / (SpotsAcross - 1), v = 0.005 + 0.99 * (i / SpotsAcross) / (SpotsAcross - 1);
                    spots[g * SpotsPerFace + i] = math.lerp(math.lerp(a, b, u), math.lerp(d, c, u), v);
                }
            }
        }

        /// <summary>Cuts off the part of a flat outline that is in front of a face.</summary>
        internal static void Trim(in ConvexPieces shapes, ConvexPiece info, ConvexFace face, ref NativeList<double3> polygon,
            ref NativeList<double3> next)
        {
            next.Clear();
            double3 normal = face.Normal, onFace = Corner(shapes, info, face, 0);
            for (int k = 0; k < polygon.Length; k++)
            {
                double3 a = polygon[k], b = polygon[(k + 1) % polygon.Length];
                double da = math.dot(normal, a - onFace), db = math.dot(normal, b - onFace);
                if (da <= 0.0) next.Add(a);
                if (da <= 0.0 != db <= 0.0) next.Add(math.lerp(a, b, da / (da - db)));
            }
            (polygon, next) = (next, polygon);
        }

        private static bool BigEnough(NativeList<double3> polygon, double leastTouch)
        {
            double longest = 0.0;
            double3 area = double3.zero;
            for (int i = 0; i < polygon.Length; i++)
            {
                for (int j = i + 1; j < polygon.Length; j++) longest = math.max(longest, math.distancesq(polygon[i], polygon[j]));
                if (i > 0 && i + 1 < polygon.Length)
                    area += math.cross(polygon[i] - polygon[0], polygon[i + 1] - polygon[0]) * 0.5;
            }
            return longest >= leastTouch * leastTouch && math.length(area) >= LeastArea;
        }

        /// <summary>
        /// Takes the side of the slab that small pieces touch most. Behind every touched spot there is one possible place, at
        /// a depth from the seed. The best one takes the most spots away from the small pieces. False when no spot is touched.
        /// </summary>
        private static bool TryBestPoint(in ConvexPieces all, int slab, NativeArray<double> touchedSpots, NativeArray<double3> allSpots,
            NativeList<double3> points, uint seed, out double3 best)
        {
            ReadOnlySpan<double> touched = touchedSpots.AsReadOnlySpan();
            best = default;
            ConvexPiece info = all.Pieces[slab];
            int side = -1, most = 0;
            for (int g = 0; g < info.FaceCount; g++)
            {
                int count = 0;
                for (int i = 0; i < SpotsPerFace; i++) if (touched[g * SpotsPerFace + i] > 0.0) count++;
                if (count <= most) continue;
                most = count;
                side = g;
            }
            if (side < 0) return false;

            ConvexFace face = all.Faces[info.FaceStart + side];
            ReadOnlySpan<double3> spots = allSpots.AsReadOnlySpan().Slice(side * SpotsPerFace, SpotsPerFace);
            touched = touched.Slice(side * SpotsPerFace, SpotsPerFace);
            Span<SpreadFracture.FacePlane> planes = stackalloc SpreadFracture.FacePlane[info.FaceCount];
            SpreadFracture.LoadPlanes(all, slab, planes);
            var random = new HitRandom(seed);
            int mostTaken = 0;
            double bestGap = 0.0;
            for (int c = 0; c < SpotsPerFace; c++)
            {
                // Drawn for every spot, touched or not, so one spot never changes the depth of another.
                double behind = math.lerp(LeastBehind, MostBehind, random.NextDouble());
                if (touched[c] <= 0.0) continue;
                double3 p = spots[c] - (double3)face.Normal * behind;
                if (SpreadFracture.Outside(planes, p) > 0.0) continue;   // a slab gets narrower toward the inside
                int takes = 0;
                for (int i = 0; i < SpotsPerFace; i++)
                    if (math.distancesq(p, spots[i]) < touched[i]) takes++;
                if (takes < mostTaken || takes == 0) continue;
                double gap = double.MaxValue;
                for (int i = 0; i < points.Length; i++) gap = math.min(gap, math.distancesq(p, points[i]));
                if (takes == mostTaken && gap <= bestGap) continue;
                best = p;
                mostTaken = takes;
                bestGap = gap;
            }
            return mostTaken > 0;
        }

        internal static double3 Corner(in ConvexPieces shapes, ConvexPiece info, ConvexFace face, int k) =>
            shapes.Corners[info.CornerStart + shapes.Loops[face.LoopStart + k % face.LoopCount]];

        /// <summary>Lowest and highest corner of the box around a shape, a little bigger so touching boxes meet.</summary>
        internal static double3x2 Box(in ConvexPieces shapes, int shape)
        {
            ConvexPiece info = shapes.Pieces[shape];
            double3 lo = double.MaxValue, hi = double.MinValue;
            for (int c = 0; c < info.CornerCount; c++)
            {
                double3 corner = shapes.Corners[info.CornerStart + c];
                lo = math.min(lo, corner);
                hi = math.max(hi, corner);
            }
            return new double3x2(lo - TouchTolerance, hi + TouchTolerance);
        }

        internal static bool Meet(in double3x2 a, in double3x2 b) => math.all(a.c0 <= b.c1) && math.all(b.c0 <= a.c1);
    }
}
