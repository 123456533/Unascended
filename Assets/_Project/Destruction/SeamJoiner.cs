using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>
    /// Joins the parts of one piece that lie on both sides of a seam (Step 3 slice 3d2). A hit cuts each
    /// slab on its own, so a piece that crosses a seam comes out as one part per slab. The seam is only
    /// how the tower was built, not a weak line in the stone, so those parts should be one piece.
    ///
    /// Two parts are joined only if the result has no dents (pieces must stay convex). They come from the
    /// same crack point, so they share all the crack planes of this hit. Of the older planes, exactly one must
    /// lie between the two parts, and both parts must be completely behind all the others. The plane between
    /// them must be a seam: a crack from an earlier hit (slice 3e) stays a crack. The joined
    /// shape is then built from its planes and must have the volume of its parts, or it is thrown away.
    ///
    /// Parts at the inside of the tower's corners would make a dent, so a seam can stay visible there.
    /// </summary>
    public static class SeamJoiner
    {
        /// <summary>Corners this far past a plane (metres) still count as behind it. Covers float rounding.</summary>
        private const double PlaneTolerance = 1e-5;

        /// <summary>Allowed difference in volume, as a share of the volume, plus a fixed amount in cubic metres.</summary>
        private const double VolumeShare = 1e-5, VolumeFixed = 1e-6;

        /// <summary>
        /// Replaces <paramref name="joined"/> with the pieces after joining, in the order of their first part,
        /// and <paramref name="pieceOfPart"/> with the piece each part ended up in (-1: left out).
        /// </summary>
        /// <param name="partPoints">The crack point each part was cut around, or -1 to leave a part out.</param>
        /// <param name="points">All crack points of the hit.</param>
        public static void Join(in ConvexPieces parts, NativeArray<int> partPoints, NativeArray<double3> points,
            ref ConvexPieces joined, NativeList<int> pieceOfPart)
        {
            if (partPoints.Length != parts.Count)
                throw new ArgumentException($"{parts.Count} parts but {partPoints.Length} point numbers.", nameof(partPoints));
            joined.Clear();
            pieceOfPart.Clear();

            // groupOf: the first part of the group a part belongs to. The three "of" lists after it are only
            // used at a group's first part. Joined shapes are kept in "made".
            var groupOf = new NativeArray<int>(parts.Count, Allocator.Temp);
            var madeOf = new NativeArray<int>(parts.Count, Allocator.Temp);
            var volumeOf = new NativeArray<double>(parts.Count, Allocator.Temp);
            var groups = new NativeList<int>(16, Allocator.Temp);
            var made = new ConvexPieces(Allocator.Temp);
            var a = new ConvexShape(Allocator.Temp);
            var b = new ConvexShape(Allocator.Temp);
            var builder = new Builder(Allocator.Temp);
            try
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    groupOf[i] = i;
                    madeOf[i] = -1;
                    parts.CopyTo(i, ref a);
                    volumeOf[i] = Volume(a);
                }

                for (int p = 0; p < points.Length; p++)
                {
                    groups.Clear();
                    for (int i = 0; i < parts.Count; i++) if (partPoints[i] == p) groups.Add(i);

                    // Joining two parts can make a third one fit (two half slabs on top of a whole one), so
                    // start again after each join, until no two fit.
                    bool again = groups.Length > 1;
                    while (again)
                    {
                        again = false;
                        for (int x = 0; x < groups.Length && !again; x++)
                        {
                            Load(parts, made, madeOf, groups[x], ref a);
                            for (int y = x + 1; y < groups.Length && !again; y++)
                            {
                                int first = groups[x], second = groups[y];
                                Load(parts, made, madeOf, second, ref b);
                                if (!OnePlaneBetween(a, b) || !OnePlaneBetween(b, a)) continue;

                                double volume = volumeOf[first] + volumeOf[second];
                                if (!builder.TryBuild(a, b, points, p)) continue;
                                if (math.abs(Volume(builder.Result) - volume) > volume * VolumeShare + VolumeFixed) continue;

                                madeOf[first] = made.Count;
                                made.Add(builder.Result);
                                volumeOf[first] = volume;
                                for (int i = 0; i < parts.Count; i++) if (groupOf[i] == second) groupOf[i] = first;
                                groups.RemoveAt(y);
                                again = true;
                            }
                        }
                    }
                }

                for (int i = 0; i < parts.Count; i++)
                {
                    if (partPoints[i] < 0) pieceOfPart.Add(-1);
                    else if (groupOf[i] != i) pieceOfPart.Add(pieceOfPart[groupOf[i]]);   // the first part came earlier
                    else
                    {
                        pieceOfPart.Add(joined.Count);
                        Load(parts, made, madeOf, i, ref a);
                        joined.Add(a);
                    }
                }
            }
            finally
            {
                groupOf.Dispose();
                madeOf.Dispose();
                volumeOf.Dispose();
                groups.Dispose();
                made.Dispose();
                a.Dispose();
                b.Dispose();
                builder.Dispose();
            }
        }

        private static void Load(in ConvexPieces parts, in ConvexPieces made, NativeArray<int> madeOf, int group,
            ref ConvexShape shape)
        {
            if (madeOf[group] < 0) parts.CopyTo(group, ref shape);
            else made.CopyTo(madeOf[group], ref shape);
        }

        /// <summary>
        /// True when the other shape is completely past exactly one of this shape's planes, a slab
        /// plane, and completely behind all the others.
        /// </summary>
        private static bool OnePlaneBetween(in ConvexShape shape, in ConvexShape other)
        {
            int between = 0;
            for (int f = 0; f < shape.Faces.Length; f++)
            {
                ConvexFace face = shape.Faces[f];
                Range(shape, face, other, out double lowest, out double highest);
                if (highest <= PlaneTolerance) continue;
                if (face.Interior) return false;              // an old crack between them
                if (lowest < -PlaneTolerance) return false;   // sticks out on both sides: a dent
                between++;
            }
            return between == 1;
        }

        /// <summary>How far the corners of a shape lie past a face's plane: the least and the most.</summary>
        private static void Range(in ConvexShape shape, ConvexFace face, in ConvexShape other, out double lowest, out double highest)
        {
            double3 normal = face.Normal, onPlane = shape.Corners[shape.Loops[face.LoopStart]];
            lowest = double.MaxValue;
            highest = double.MinValue;
            for (int c = 0; c < other.Corners.Length; c++)
            {
                double past = math.dot(normal, other.Corners[c] - onPlane);
                lowest = math.min(lowest, past);
                highest = math.max(highest, past);
            }
        }

        /// <summary>Volume in cubic metres, adding up four-cornered solids from the first corner.</summary>
        internal static double Volume(in ConvexShape shape)
        {
            double3 origin = shape.Corners[0];
            double sum = 0.0;
            for (int f = 0; f < shape.Faces.Length; f++)
            {
                ConvexFace face = shape.Faces[f];
                double3 first = shape.Corners[shape.Loops[face.LoopStart]] - origin;
                for (int k = 1; k + 1 < face.LoopCount; k++)
                {
                    sum += math.dot(first, math.cross(shape.Corners[shape.Loops[face.LoopStart + k]] - origin,
                        shape.Corners[shape.Loops[face.LoopStart + k + 1]] - origin)) / 6.0;
                }
            }
            return sum;
        }

        /// <summary>
        /// Builds the shape two parts make together: a box around both, cut by the older planes (slab surfaces
        /// and old cracks) that have both parts behind them, then by the same crack planes that cut the parts. Holds reused working space.
        /// </summary>
        private struct Builder : IDisposable
        {
            public ConvexShape Result;
            private ConvexShape outline, next;
            private ConvexClipper clipper;
            private NativeList<double4> planes;   // direction and offset of the planes used so far

            public Builder(Allocator allocator)
            {
                Result = new ConvexShape(allocator);
                outline = new ConvexShape(allocator);
                next = new ConvexShape(allocator);
                clipper = new ConvexClipper(allocator);
                planes = new NativeList<double4>(16, allocator);
            }

            public void Dispose()
            {
                Result.Dispose();
                outline.Dispose();
                next.Dispose();
                clipper.Dispose();
                planes.Dispose();
            }

            public bool TryBuild(in ConvexShape a, in ConvexShape b, NativeArray<double3> points, int point)
            {
                SetToBoxAround(a, b);
                planes.Clear();
                // If any side of the box is left at the end, the volume is far too big and the shape is thrown away.
                if (!CutByOldPlanes(a, b, points, point) || !CutByOldPlanes(b, a, points, point)) return false;
                return VoronoiFracture.CutCell(outline, points, point, ref Result, ref next, ref clipper);
            }

            private bool CutByOldPlanes(in ConvexShape shape, in ConvexShape other, NativeArray<double3> points, int point)
            {
                for (int f = 0; f < shape.Faces.Length; f++)
                {
                    ConvexFace face = shape.Faces[f];
                    Range(shape, face, other, out _, out double highest);
                    if (highest > PlaneTolerance) continue;   // the seam between the two

                    double3 normal = math.normalize((double3)face.Normal);
                    double3 onPlane = shape.Corners[shape.Loops[face.LoopStart]];
                    // Both slabs can have the same plane, a rounding error apart. Cutting twice would leave a sliver.
                    bool known = false;
                    for (int i = 0; i < planes.Length && !known; i++)
                        known = math.dot(planes[i].xyz, normal) > 1.0 - 1e-9 &&
                                math.abs(math.dot(planes[i].xyz, onPlane) - planes[i].w) < PlaneTolerance;
                    if (known || (face.Interior && IsNewCrack(normal, onPlane, points, point))) continue;

                    double offset = math.dot(normal, onPlane);
                    planes.Add(new double4(normal, offset));
                    if (!ConvexClipper.Cuts(outline, normal, offset)) continue;
                    if (!clipper.Clip(outline, normal, offset, ref next)) return false;
                    // The cutter puts the new face last and marks it as a crack. Keep what it really is.
                    ConvexFace cut = next.Faces[next.Faces.Length - 1];
                    cut.Interior = face.Interior;
                    next.Faces[next.Faces.Length - 1] = cut;
                    (outline, next) = (next, outline);
                }
                return true;
            }

            /// <summary>True for a crack plane of this hit. The piece is cut by those exactly, at the end.</summary>
            private static bool IsNewCrack(double3 normal, double3 onPlane, NativeArray<double3> points, int point)
            {
                for (int j = 0; j < points.Length; j++)
                {
                    if (j == point) continue;
                    double3 direction = math.normalize(points[j] - points[point]);
                    if (math.dot(direction, normal) > 1.0 - 1e-9 &&
                        math.abs(math.dot(direction, onPlane - (points[j] + points[point]) * 0.5)) < PlaneTolerance) return true;
                }
                return false;
            }

            /// <summary>A box 1 m bigger than both shapes on every side, in slab corner order.</summary>
            private void SetToBoxAround(in ConvexShape a, in ConvexShape b)
            {
                double3 lo = double.MaxValue, hi = double.MinValue;
                for (int c = 0; c < a.Corners.Length; c++) { lo = math.min(lo, a.Corners[c]); hi = math.max(hi, a.Corners[c]); }
                for (int c = 0; c < b.Corners.Length; c++) { lo = math.min(lo, b.Corners[c]); hi = math.max(hi, b.Corners[c]); }
                lo -= 1.0;
                hi += 1.0;
                var corners = new NativeArray<float3>(SlabGeometry.CornerCount, Allocator.Temp);
                for (int c = 0; c < corners.Length; c++)
                {
                    int around = c % 4;
                    corners[c] = (float3)new double3(around < 2 ? hi.x : lo.x, c < 4 ? lo.y : hi.y,
                        around == 1 || around == 2 ? hi.z : lo.z);
                }
                outline.SetFromSlab(corners, 0);
                corners.Dispose();
            }
        }
    }
}
