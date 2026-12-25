using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Unascended.Destruction
{
    /// <summary>
    /// Puts the drawn meshes of several chunks together into one (draw-call slice D3), so the graphics card gets one order to
    /// draw them (a draw call) instead of one per chunk. The result is only a copy to look at: the chunks and their own meshes
    /// do not change, and it has no collider. All chunks must share one material and only be moved, not turned, relative to each other.
    /// </summary>
    public static class DrawnMeshMerger
    {
        /// <summary>Most corners a mesh can have with small (16-bit) corner numbers. Above it Unity needs bigger ones.</summary>
        private const int MostCornersWithSmallNumbers = 65535;

        /// <summary>Makes the merged mesh. The caller owns it and must destroy it.</summary>
        /// <param name="chunks">The drawn mesh of each chunk, with one part (sub-mesh).</param>
        /// <param name="places">Where each of them sits in the merged mesh, in the same order.</param>
        public static Mesh Merge(string name, IReadOnlyList<Mesh> chunks, IReadOnlyList<Vector3> places)
        {
            var parts = new CombineInstance[chunks.Count];
            int corners = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = new CombineInstance { mesh = chunks[i], transform = Matrix4x4.Translate(places[i]) };
                corners += chunks[i].vertexCount;
            }
            var merged = new Mesh { name = name };
            if (corners > MostCornersWithSmallNumbers) merged.indexFormat = IndexFormat.UInt32;
            merged.CombineMeshes(parts, mergeSubMeshes: true, useMatrices: true);
            return merged;
        }
    }
}
