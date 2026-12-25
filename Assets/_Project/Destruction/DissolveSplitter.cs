using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unascended.Destruction
{
    /// <summary>
    /// Large chunks do not dissolve in one go (owner decision 2026-12-24, Step 5 slice 5d): they split into a few pieces, and
    /// those split again, until they are small enough or it happened often enough (<see cref="DissolveSplit"/>).
    /// Then they are handed on to dissolve, whatever their size.
    ///
    /// Only for the look. The stone is already gone from the game: these pieces touch nothing, cannot be hit, are
    /// not saved and do not count as bodies. They fly straight on with the speed and spin the chunk had.
    /// </summary>
    public sealed class DissolveSplitter : IDisposable
    {
        private sealed class Piece
        {
            public ConvexPieces Shape;           // one shape
            public Vector3 Middle;               // among the shape's coordinates
            public Vector3 Position;             // of the middle, in the world
            public Quaternion Rotation;
            public Vector3 Velocity, Turning;
            public float Age;
            public int Round;
            public Mesh Mesh;                    // null until it is drawn
            public bool HasOutside;

            public Pose Pose => new Pose(Position - Rotation * Middle, Rotation);
        }

        private readonly DissolveSplit split;
        private readonly float drift;
        private readonly Action<ConvexPieces, Pose, DissolveMotion> dissolve;
        private readonly List<Piece> pieces = new List<Piece>();
        private uint made;

        /// <param name="drift">Speed at which the parts drift away from each other, in metres per second.</param>
        /// <param name="dissolve">Gets every piece that is done splitting.</param>
        public DissolveSplitter(DissolveSplit split, float drift, Action<ConvexPieces, Pose, DissolveMotion> dissolve)
        {
            this.split = split;
            this.drift = drift;
            this.dissolve = dissolve;
        }

        /// <summary>Pieces that are splitting now.</summary>
        public int Count => pieces.Count;

        /// <summary>Volume of all pieces that are splitting now, in cubic metres. For tests.</summary>
        public double Volume()
        {
            double sum = 0.0;
            var shape = new ConvexShape(Allocator.Temp);
            foreach (Piece p in pieces)
            {
                p.Shape.CopyTo(0, ref shape);
                sum += SeamJoiner.Volume(shape);
            }
            shape.Dispose();
            return sum;
        }

        /// <summary>Meshes and shapes of the pieces that are splitting now, once they were drawn. For tests.</summary>
        public IEnumerable<(Mesh mesh, ConvexPieces shape)> Drawn()
        {
            foreach (Piece p in pieces) if (p.Mesh != null) yield return (p.Mesh, p.Shape);
        }

        /// <summary>
        /// Splits a chunk for the first time. Returns false, changing nothing, when it is small enough to dissolve right away
        /// or when there are too many splitting pieces already.
        /// </summary>
        public bool TryAdd(in ConvexPieces from, int index, Pose pose, DissolveMotion motion)
        {
            if (split.Rounds < 1 || pieces.Count + split.Pieces > split.MostPieces || IsSmall(from, index)) return false;
            Split(from, index, pose, motion, 1);
            return true;
        }

        /// <summary>Moves everything on, splits what is due and hands on what is done. Call once per frame.</summary>
        public void Tick(float seconds)
        {
            // Backwards: parts are added at the end, so they start moving in the next frame.
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                Piece p = pieces[i];
                p.Age += seconds;
                p.Position += p.Velocity * seconds;
                // Normalised, because rounding adds up and Unity refuses to draw with a rotation that is slightly off.
                p.Rotation = (Quaternion.AngleAxis(p.Turning.magnitude * Mathf.Rad2Deg * seconds, p.Turning) * p.Rotation).normalized;
                if (p.Age < split.RoundSeconds) continue;
                pieces.RemoveAt(i);
                var motion = new DissolveMotion(p.Velocity, p.Turning, p.Position);
                if (p.Round >= split.Rounds || pieces.Count + split.Pieces > split.MostPieces || IsSmall(p.Shape, 0))
                    dissolve(p.Shape, p.Pose, motion);
                else Split(p.Shape, 0, p.Pose, motion, p.Round + 1);
                Free(p);
            }
        }

        /// <summary>Draws the pieces for this frame.</summary>
        public void Draw(Material outside, Material interior)
        {
            foreach (Piece p in pieces)
            {
                if (p.Mesh == null) BuildMesh(p);
                var place = Matrix4x4.TRS(p.Position, p.Rotation, Vector3.one);
                int part = 0;
                if (p.HasOutside) DrawPart(p.Mesh, part++, outside, place);
                DrawPart(p.Mesh, part, interior, place);
            }
        }

        public void Dispose()
        {
            foreach (Piece p in pieces) Free(p);
            pieces.Clear();
        }

        private bool IsSmall(in ConvexPieces shapes, int index)
        {
            ConvexPiece info = shapes.Pieces[index];
            float3 lo = float.MaxValue, hi = float.MinValue;
            for (int c = 0; c < info.CornerCount; c++)
            {
                lo = math.min(lo, shapes.Corners[info.CornerStart + c]);
                hi = math.max(hi, shapes.Corners[info.CornerStart + c]);
            }
            return math.cmax(hi - lo) <= split.WholeSize;
        }

        private void Split(in ConvexPieces from, int index, Pose pose, DissolveMotion motion, int round)
        {
            var shape = new ConvexShape(Allocator.Temp);
            var parts = new ConvexPieces(Allocator.Temp);
            from.CopyTo(index, ref shape);
            var middle = (Vector3)(float3)shape.Centre();
            VoronoiFracture.Fracture(shape, split.Pieces, HitSeed.Mix(++made), ref parts);   // only for the look, so any seed will do
            for (int i = 0; i < parts.Count; i++)
            {
                parts.CopyTo(i, ref shape);
                var p = new Piece { Shape = new ConvexPieces(Allocator.Persistent), Round = round, Rotation = pose.rotation.normalized, Turning = motion.Turning };
                p.Shape.Add(shape);
                p.Middle = (float3)shape.Centre();
                p.Position = pose.position + pose.rotation * p.Middle;
                p.Velocity = motion.At(p.Position) + pose.rotation * (p.Middle - middle).normalized * drift;
                pieces.Add(p);
            }
            parts.Dispose();
            shape.Dispose();
        }

        private static void BuildMesh(Piece p)
        {
            var vertices = new NativeList<float3>(128, Allocator.Temp);
            var normals = new NativeList<float3>(128, Allocator.Temp);
            var outside = new NativeList<int>(128, Allocator.Temp);
            var interior = new NativeList<int>(128, Allocator.Temp);
            var colours = new NativeList<float2>(128, Allocator.Temp);
            ConvexMesher.Append(p.Shape, 0, vertices, normals, outside, interior);
            ConvexMesher.AppendColours(p.Shape, 0, colours);
            for (int v = 0; v < vertices.Length; v++) vertices[v] -= (float3)p.Middle;
            p.HasOutside = outside.Length > 0;
            p.Mesh = new Mesh { name = "Splitting debris" };
            p.Mesh.SetVertices(vertices.AsArray());
            p.Mesh.SetNormals(normals.AsArray());
            p.Mesh.SetUVs(0, colours.AsArray());
            p.Mesh.subMeshCount = p.HasOutside ? 2 : 1;
            if (p.HasOutside) p.Mesh.SetIndices(outside.AsArray(), MeshTopology.Triangles, 0);
            p.Mesh.SetIndices(interior.AsArray(), MeshTopology.Triangles, p.HasOutside ? 1 : 0);
            p.Mesh.RecalculateBounds();
            vertices.Dispose();
            normals.Dispose();
            outside.Dispose();
            interior.Dispose();
            colours.Dispose();
        }

        private static void DrawPart(Mesh mesh, int part, Material material, Matrix4x4 place)
        {
            if (material == null) return;
            var how = new RenderParams(material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true };
            Graphics.RenderMesh(how, mesh, part, place);
        }

        private static void Free(Piece p)
        {
            p.Shape.Dispose();
            if (p.Mesh == null) return;
            if (Application.isPlaying) Object.Destroy(p.Mesh);
            else Object.DestroyImmediate(p.Mesh);
        }
    }
}
