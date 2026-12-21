using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>
    /// Layout and math for a slab: a convex six-faced block with 8 corners.
    ///
    /// Corner order (as written by <see cref="TowerBuilder"/>):
    ///   0 outer-start-bottom, 1 outer-end-bottom, 2 inner-end-bottom, 3 inner-start-bottom,
    ///   4..7 the same four at the top.
    /// "Start" and "end" are the slab's two ends along its side of the ring.
    ///
    /// Burst-friendly: no managed arrays, the face table is a switch.
    /// </summary>
    public static class SlabGeometry
    {
        public const int CornerCount = 8;
        public const int FaceCount = 6;
        public const int EdgeCount = 12;

        /// <summary>
        /// The four corners of a face, in order around the face. The outward direction is not
        /// fixed by this order; find it by pointing away from the slab's centre.
        /// Faces: 0 bottom, 1 top, 2 outer, 3 inner, 4 start end, 5 far end.
        /// </summary>
        public static int4 Face(int face)
        {
            switch (face)
            {
                case 0: return new int4(0, 1, 2, 3);
                case 1: return new int4(4, 5, 6, 7);
                case 2: return new int4(0, 1, 5, 4);
                case 3: return new int4(3, 2, 6, 7);
                case 4: return new int4(0, 3, 7, 4);
                default: return new int4(1, 2, 6, 5);
            }
        }

        /// <summary>The two corners at the ends of an edge.</summary>
        public static int2 Edge(int edge)
        {
            if (edge < 4) return new int2(edge, (edge + 1) % 4);          // bottom ring
            if (edge < 8) return new int2(edge, 4 + (edge - 4 + 1) % 4);  // top ring
            return new int2(edge - 8, edge - 4);                          // uprights
        }

        /// <summary>Average of the slab's 8 corners. Always inside a convex slab.</summary>
        public static float3 Centre(NativeArray<float3> corners, int start)
        {
            float3 sum = float3.zero;
            for (int i = 0; i < CornerCount; i++) sum += corners[start + i];
            return sum / CornerCount;
        }

        /// <summary>
        /// Volume in cubic metres of a convex slab. Splits each face into two triangles and adds
        /// up the pyramids from the centre to each triangle. Correct only for convex slabs with
        /// flat faces, which the builder produces and the tests check.
        /// </summary>
        public static float Volume(NativeArray<float3> corners, int start)
        {
            float3 c = Centre(corners, start);
            float volume = 0f;
            for (int f = 0; f < FaceCount; f++)
            {
                int4 q = Face(f);
                float3 a = corners[start + q.x];
                float3 b = corners[start + q.y];
                float3 d = corners[start + q.z];
                float3 e = corners[start + q.w];
                volume += TetraVolume(c, a, b, d) + TetraVolume(c, a, d, e);
            }
            return volume;
        }

        private static float TetraVolume(float3 p0, float3 p1, float3 p2, float3 p3)
        {
            return math.abs(math.dot(p1 - p0, math.cross(p2 - p0, p3 - p0))) / 6f;
        }
    }
}
