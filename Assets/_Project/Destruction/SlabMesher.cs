using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>
    /// Turns a slab's 8 corners into flat-shaded (faceted) mesh data: positions, normals and a
    /// triangle list. Pure code with no Unity objects. Copying the lists into a UnityEngine.Mesh
    /// is done elsewhere (Step 1 slice 4).
    ///
    /// Flat shading: each of the 6 faces gets its own 4 vertices, all carrying that face's
    /// normal. Faces never share a vertex, so lighting does not blend across edges and every
    /// face reads as one flat facet (the low-poly look).
    ///
    /// Winding: Unity draws the side of a triangle whose corners run clockwise as seen by the
    /// viewer. For a triangle (a, b, c) that front side is the direction of cross(b - a, c - a).
    /// Every triangle is wound so this points outward, away from the slab's centre.
    ///
    /// Burst-friendly: structs, NativeLists and Unity.Mathematics only, no managed allocations.
    /// </summary>
    public static class SlabMesher
    {
        public const int VerticesPerFace = 4;
        public const int TrianglesPerFace = 2;
        public const int VerticesPerSlab = SlabGeometry.FaceCount * VerticesPerFace;   // 24
        public const int TrianglesPerSlab = SlabGeometry.FaceCount * TrianglesPerFace; // 12
        public const int IndicesPerSlab = TrianglesPerSlab * 3;                        // 36

        /// <summary>
        /// Appends one slab's mesh to the end of the given lists. Triangle indices point into
        /// <paramref name="vertices"/>, counting from its start, so many slabs can share one set
        /// of lists. The caller owns and clears the lists.
        /// Face f uses vertices [first + 4f, first + 4f + 3] and triangles 2f and 2f + 1 of this
        /// slab, in face order (see <see cref="SlabGeometry.Face"/>).
        /// </summary>
        public static void AppendSlab(
            NativeArray<float3> corners, int cornerStart,
            NativeList<float3> vertices, NativeList<float3> normals, NativeList<int> triangles)
        {
            float3 slabCentre = SlabGeometry.Centre(corners, cornerStart);

            for (int f = 0; f < SlabGeometry.FaceCount; f++)
            {
                int4 q = SlabGeometry.Face(f);
                float3 p0 = corners[cornerStart + q.x];
                float3 p1 = corners[cornerStart + q.y];
                float3 p2 = corners[cornerStart + q.z];
                float3 p3 = corners[cornerStart + q.w];

                // Face direction from the cross product of the two diagonals. This is steadier
                // than using one corner's two edges when the face is long and thin.
                float3 normal = math.normalize(math.cross(p2 - p0, p3 - p1));

                // The face list does not fix which way a face points, so check against the
                // centre: if the normal points inward, flip it and walk the corners the other way.
                float3 faceCentre = (p0 + p1 + p2 + p3) * 0.25f;
                bool flip = math.dot(normal, faceCentre - slabCentre) < 0f;
                if (flip)
                {
                    normal = -normal;
                    float3 t = p1; p1 = p3; p3 = t;
                }

                int first = vertices.Length;
                vertices.Add(p0); vertices.Add(p1); vertices.Add(p2); vertices.Add(p3);
                normals.Add(normal); normals.Add(normal); normals.Add(normal); normals.Add(normal);

                // Quad p0 p1 p2 p3 as two triangles: (p0, p1, p2) and (p0, p2, p3). With the
                // corner order above, cross(p1 - p0, p2 - p0) points the same way as the normal.
                triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
                triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
            }
        }
    }
}
