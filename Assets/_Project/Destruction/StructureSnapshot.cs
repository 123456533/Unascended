using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>One chunk in a save file. Short names, because they are repeated for every chunk.</summary>
    [Serializable]
    public sealed class SavedChunk
    {
        /// <summary>Its number, the chunk it was broken from (-1: none), and its <see cref="ChunkLevel"/>.</summary>
        public int id, parent, level;

        /// <summary>Stands on the floor, still looks like part of the wall, knocked loose. See <see cref="LiveChunk"/>.</summary>
        public bool floor, wall, loose;

        /// <summary>x, y, z of each corner, in the structure's own coordinates.</summary>
        public float[] corners;

        /// <summary>For each face: how many corners it has, its outward direction (x, y, z), and 1 if breaking made it.</summary>
        public int[] faceSizes;
        public float[] normals;
        public int[] broken;

        /// <summary>The corner numbers around each face, face after face.</summary>
        public int[] loops;

        /// <summary>The earlier chunks this one holds on to, and over how many square metres it touches each.</summary>
        public int[] holds;
        public float[] areas;
    }

    /// <summary>
    /// What a save stores of one structure (Step 6): the chunks that still stand, with their exact shapes and which hold on to which. Loading puts them
    /// straight back into a chunk list; no hit is replayed and nothing is worked out again. Debris is never
    /// saved (owner decision 2026-12-24, docs/design/destruction.md, "Persistence").
    /// </summary>
    [Serializable]
    public sealed class StructureSnapshot
    {
        /// <summary>Goes up when the file's layout changes, so old saves can be recognised. Fixed for good from slice 6d on.</summary>
        public const int CurrentVersion = 1;

        public int version;

        /// <summary>Name of the structure's data file.</summary>
        public string structure;

        /// <summary>The number the next new chunk gets, because numbers are never reused.</summary>
        public int nextChunk;

        /// <summary>
        /// The counters for hits (slice 6b): the save's seed and the number the next hit gets. With them the next hit breaks the
        /// same as without saving and loading. The hits themselves are not saved (owner decision 2026-12-24).
        /// </summary>
        public uint saveSeed;
        public int nextHit;

        public SavedChunk[] chunks;

        // The same without the chunks, which get a line each.
        [Serializable]
        private struct Header
        {
            public int version;
            public string structure;
            public int nextChunk;
            public uint saveSeed;
            public int nextHit;
        }

        /// <summary>Copies everything that stands now. Also right while a break is still being built: the list is complete at the hit.</summary>
        /// <param name="holds">The attachments of these chunks. Null for a structure without a material, which never breaks.</param>
        public static StructureSnapshot Take(LiveChunks live, Attachments holds, string structureName, uint saveSeed, int nextHit)
        {
            var snapshot = new StructureSnapshot
            {
                version = CurrentVersion, structure = structureName, nextChunk = live.NextId, saveSeed = saveSeed, nextHit = nextHit,
                chunks = new SavedChunk[live.Count],
            };
            var held = new List<Attachment>[live.Count];
            if (holds != null)
            {
                holds.Update(live);   // those of chunks that just fell are still in there
                foreach (Attachment a in holds.All) (held[live.IndexOf(a.B)] ??= new List<Attachment>()).Add(a);
            }
            ConvexPieces shapes = live.Shapes;
            for (int i = 0; i < live.Count; i++)
            {
                LiveChunk chunk = live[i];
                ConvexPiece info = shapes.Pieces[i];
                var saved = new SavedChunk
                {
                    id = chunk.Id, parent = chunk.ParentId, level = (int)chunk.Level,
                    floor = chunk.Anchored, wall = chunk.PartOfWall, loose = chunk.Loose,
                    corners = new float[3 * info.CornerCount], normals = new float[3 * info.FaceCount],
                    faceSizes = new int[info.FaceCount], broken = new int[info.FaceCount],
                };
                for (int c = 0; c < info.CornerCount; c++) Put(saved.corners, c, shapes.Corners[info.CornerStart + c]);
                int loopCount = 0;
                for (int f = 0; f < info.FaceCount; f++) loopCount += shapes.Faces[info.FaceStart + f].LoopCount;
                saved.loops = new int[loopCount];
                int at = 0;
                for (int f = 0; f < info.FaceCount; f++)
                {
                    ConvexFace face = shapes.Faces[info.FaceStart + f];
                    Put(saved.normals, f, face.Normal);
                    saved.faceSizes[f] = face.LoopCount;
                    saved.broken[f] = face.Interior ? 1 : 0;
                    for (int k = 0; k < face.LoopCount; k++) saved.loops[at++] = shapes.Loops[face.LoopStart + k];
                }
                int holdCount = held[i]?.Count ?? 0;
                saved.holds = new int[holdCount];
                saved.areas = new float[holdCount];
                for (int h = 0; h < holdCount; h++)
                {
                    saved.holds[h] = held[i][h].A;
                    saved.areas[h] = held[i][h].Area;
                }
                snapshot.chunks[i] = saved;
            }
            return snapshot;
        }

        /// <summary>Puts the saved chunks into an empty chunk list, and what holds on to what into its attachments.</summary>
        /// <param name="holds">Null for a structure without a material.</param>
        public void CopyTo(LiveChunks live, Attachments holds)
        {
            if (live.Count > 0) throw new ArgumentException("Only an empty chunk list can be filled from a save.", nameof(live));
            var shape = new ConvexShape(Allocator.Temp);
            foreach (SavedChunk saved in chunks)
            {
                shape.Clear();
                for (int c = 0; c < saved.corners.Length / 3; c++) shape.Corners.Add(Get(saved.corners, c));
                foreach (int corner in saved.loops) shape.Loops.Add(corner);
                int at = 0;
                for (int f = 0; f < saved.faceSizes.Length; f++)
                {
                    shape.Faces.Add(new ConvexFace
                    {
                        LoopStart = at, LoopCount = saved.faceSizes[f], Normal = Get(saved.normals, f), Interior = saved.broken[f] != 0,
                    });
                    at += saved.faceSizes[f];
                }
                live.AddSaved(new LiveChunk
                {
                    Id = saved.id, ParentId = saved.parent, Level = (ChunkLevel)saved.level,
                    Anchored = saved.floor, PartOfWall = saved.wall, Loose = saved.loose,
                }, shape);
            }
            shape.Dispose();
            live.ContinueFrom(nextChunk);
            if (holds == null) return;
            using var attachments = new NativeList<Attachment>(1024, Allocator.Temp);
            foreach (SavedChunk saved in chunks)
                for (int h = 0; h < saved.holds.Length; h++)
                    attachments.Add(new Attachment { A = saved.holds[h], B = saved.id, Area = saved.areas[h] });
            holds.SetSaved(attachments.AsArray(), live);
        }

        /// <summary>The file's text: JSON with one line per chunk, so it can be read and compared by eye.</summary>
        public string ToJson()
        {
            string header = JsonUtility.ToJson(new Header
            {
                version = version, structure = structure, nextChunk = nextChunk, saveSeed = saveSeed, nextHit = nextHit,
            });
            var text = new StringBuilder(header, 0, header.Length - 1, 1024 * (chunks.Length + 1));   // without the closing }
            text.Append(",\"chunks\":[");
            for (int i = 0; i < chunks.Length; i++) text.Append(i == 0 ? "\n" : ",\n").Append(JsonUtility.ToJson(chunks[i]));
            return text.Append("\n]}\n").ToString();
        }

        /// <summary>Reads a file's text. Throws for text that is not a save of this version. Slice 6d checks every value.</summary>
        public static StructureSnapshot FromJson(string json)
        {
            var snapshot = JsonUtility.FromJson<StructureSnapshot>(json);
            if (snapshot == null || snapshot.chunks == null) throw new FormatException("The save holds no chunks.");
            if (snapshot.version != CurrentVersion)
                throw new FormatException($"The save has version {snapshot.version}, this game reads version {CurrentVersion}.");
            // Without attachments the whole tower would fall at the first hit, so files from slice 6a are refused.
            if (snapshot.saveSeed == 0)
                throw new FormatException("The save has no save seed. It was made before slice 6b: press K to save again.");
            return snapshot;
        }

        /// <summary>Adding 0 turns -0 into 0. They are the same number, but Unity's JSON reader loses the minus.</summary>
        private static void Put(float[] to, int index, float3 value)
        {
            for (int axis = 0; axis < 3; axis++) to[3 * index + axis] = value[axis] + 0f;
        }

        private static float3 Get(float[] from, int index) => new float3(from[3 * index], from[3 * index + 1], from[3 * index + 2]);
    }
}
