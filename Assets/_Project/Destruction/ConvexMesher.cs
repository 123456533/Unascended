using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>
    /// Turns any convex piece into flat-shaded (faceted) mesh data (Step 3 slice 3b). SlabMesher does
    /// the same for whole slabs, which always have 8 corners; pieces can have any number.
    ///
    /// Every face gets its own vertices, all with that face's direction, so edges stay sharp.
    /// Triangles go into two lists, outside surface and faces made by a cut. One material draws both,
    /// see <see cref="AppendColours"/>. Triangles are wound to be seen from outside, the same rule as SlabMesher.
    /// Burst-friendly: structs and NativeLists only.
    /// </summary>
    public static class ConvexMesher
    {
        /// <summary>
        /// Appends one piece to the end of the lists. Both triangle lists point into
        /// <paramref name="vertices"/>, counting from its start. The caller owns and clears the lists.
        /// </summary>
        public static void Append(in ConvexPieces pieces, int piece, NativeList<float3> vertices,
            NativeList<float3> normals, NativeList<int> outsideTriangles, NativeList<int> interiorTriangles)
        {
            ConvexPiece info = pieces.Pieces[piece];
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = pieces.Faces[info.FaceStart + f];
                NativeList<int> triangles = face.Interior ? interiorTriangles : outsideTriangles;
                int first = vertices.Length;
                for (int k = 0; k < face.LoopCount; k++)
                {
                    vertices.Add(pieces.Corners[info.CornerStart + pieces.Loops[face.LoopStart + k]]);
                    normals.Add(face.Normal);
                }

                // A fan from the face's first corner. It covers any flat face without dents.
                for (int k = 1; k + 1 < face.LoopCount; k++)
                {
                    triangles.Add(first);
                    triangles.Add(first + k);
                    triangles.Add(first + k + 1);
                }
            }
        }

        /// <summary>
        /// Appends the colour of every vertex that <see cref="Append"/> makes for this piece, in the same order: its place in the image of
        /// <see cref="StoneColours"/> (draw-call slice D2).
        /// </summary>
        public static void AppendColours(in ConvexPieces pieces, int piece, NativeList<float2> colours)
        {
            ConvexPiece info = pieces.Pieces[piece];
            for (int f = 0; f < info.FaceCount; f++)
            {
                ConvexFace face = pieces.Faces[info.FaceStart + f];
                float2 colour = face.Interior ? StoneColours.Interior : StoneColours.Outside;
                for (int k = 0; k < face.LoopCount; k++) colours.Add(colour);
            }
        }
    }
}
