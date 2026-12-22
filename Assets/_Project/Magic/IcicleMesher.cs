using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Magic
{
    /// <summary>
    /// Builds the placeholder icicle's mesh data (Step 2 slice 3b): a pointed shape with N flat
    /// sides (owner decision: 6), whose back end is N corners on a circle and whose tip is a point.
    /// Pure code with no Unity objects, so it can be tested without rendering.
    ///
    /// Placement: the back end is centred on the origin in the z = 0 plane, and the tip is at
    /// (0, 0, length). So the object's position is the back end and its forward (+Z) is the way the
    /// tip points. "Base width" is measured corner to corner (twice the circle's radius).
    ///
    /// Flat shading: every face has its own vertices carrying that face's normal (as in SlabMesher).
    /// Faces: N side triangles (two neighbouring back corners and the tip) and the flat back end,
    /// split into N - 2 triangles. For 6 sides: 24 vertices and 10 triangles.
    ///
    /// Winding (same rule as SlabMesher): for a triangle (a, b, c) the visible side is the
    /// direction of cross(b - a, c - a). Every triangle is wound so that points outward.
    ///
    /// Width is a fixed fraction of length, so an icicle of length L is exactly the 1 m icicle
    /// scaled by L in every direction. The scene uses that: one mesh, scaled per frame.
    /// </summary>
    public static class IcicleMesher
    {
        public const int MinSides = 3;

        public static int VertexCount(int sides) => sides * 3 + sides;
        public static int TriangleCount(int sides) => sides + (sides - 2);

        /// <summary>Width of the back end, corner to corner, for an icicle of the given length.</summary>
        public static float BaseWidth(float length, float baseWidthPerLength) => length * baseWidthPerLength;

        /// <summary>
        /// Length while the cast grows: from 0 at progress 0 to the full length at progress 1
        /// (owner decision: it grows from nothing to full size over the cast time). Progress outside
        /// 0-1 is limited to 0-1.
        /// </summary>
        public static float LengthWhileGrowing(float fullLength, float progress) =>
            fullLength * math.clamp(progress, 0f, 1f);

        /// <summary>
        /// Appends one icicle's mesh to the end of the lists. Triangle indices count from the start
        /// of <paramref name="vertices"/>, as in SlabMesher. The caller owns and clears the lists.
        /// </summary>
        public static void Append(float length, float baseWidthPerLength, int sides,
            NativeList<float3> vertices, NativeList<float3> normals, NativeList<int> triangles)
        {
            if (sides < MinSides)
                throw new ArgumentException($"An icicle needs at least {MinSides} sides, got {sides}.", nameof(sides));
            if (!(length > 0f) || float.IsInfinity(length))
                throw new ArgumentException($"Icicle length {length} must be above 0 and finite.", nameof(length));
            if (!(baseWidthPerLength > 0f) || float.IsInfinity(baseWidthPerLength))
                throw new ArgumentException($"Base width per length {baseWidthPerLength} must be above 0 and finite.",
                    nameof(baseWidthPerLength));

            float radius = BaseWidth(length, baseWidthPerLength) * 0.5f;
            var tip = new float3(0f, 0f, length);

            // Sides: corner i, corner i + 1 (going anticlockwise seen from the tip), then the tip.
            for (int i = 0; i < sides; i++)
            {
                float3 a = Corner(i, sides, radius);
                float3 b = Corner((i + 1) % sides, sides, radius);
                AddTriangle(a, b, tip, vertices, normals, triangles);
            }

            // Back end: a flat N-gon facing -Z, as a fan from corner 0. Corners are walked the other
            // way round here so the visible side faces backwards, away from the tip.
            int first = vertices.Length;
            var back = new float3(0f, 0f, -1f);
            for (int i = 0; i < sides; i++)
            {
                vertices.Add(Corner(i, sides, radius));
                normals.Add(back);
            }
            for (int k = 1; k < sides - 1; k++)
            {
                triangles.Add(first);
                triangles.Add(first + k + 1);
                triangles.Add(first + k);
            }
        }

        /// <summary>
        /// Corner i of the back end. The same i always gives bit-identical values, so neighbouring
        /// faces meet exactly (no hairline gaps).
        /// </summary>
        private static float3 Corner(int i, int sides, float radius)
        {
            float angle = 2f * math.PI * i / sides;
            return new float3(radius * math.cos(angle), radius * math.sin(angle), 0f);
        }

        private static void AddTriangle(float3 a, float3 b, float3 c,
            NativeList<float3> vertices, NativeList<float3> normals, NativeList<int> triangles)
        {
            float3 normal = math.normalize(math.cross(b - a, c - a));
            int first = vertices.Length;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            normals.Add(normal); normals.Add(normal); normals.Add(normal);
            triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
        }
    }
}
