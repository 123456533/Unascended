using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// The hit records in a file of their own beside the save (Step 6 slice 6c): baseline.hits.json for baseline.json. A debug
    /// tool, not part of the save: a tower loads the same with it, without it and with a wrong one. It holds a fingerprint of
    /// the save it was written with, because two saves can have the same save seed and the same number of hits.
    /// </summary>
    public static class HitFile
    {
        public const int CurrentVersion = 1;

        [Serializable]
        private struct SavedHit
        {
            public int number, chunk, tier;
            public float power;
            public uint seed;
            public float3 at, way, worldAt, worldWay;
            public float dissolveShare, dissolveRadius;
        }

        [Serializable]
        private struct Header
        {
            public int version;
            public string save;
        }

        [Serializable]
        private sealed class Contents
        {
            public int version;
            public string save;
            public SavedHit[] hits;
        }

        /// <summary>Where the hit file of this save is.</summary>
        public static string PathFor(string savePath) => Path.ChangeExtension(savePath, ".hits.json");

        /// <summary>Writes the hits in the list beside a save that was just written.</summary>
        public static void Write(string savePath, HitLog log)
        {
            string header = JsonUtility.ToJson(new Header { version = CurrentVersion, save = Fingerprint(savePath) });
            var text = new StringBuilder(header, 0, header.Length - 1, 512 * (log.Hits.Count + 1));   // without the closing }
            text.Append(",\"hits\":[");
            for (int i = 0; i < log.Hits.Count; i++)
            {
                HitRecord h = log.Hits[i];
                text.Append(i == 0 ? "\n" : ",\n").Append(JsonUtility.ToJson(new SavedHit
                {
                    number = h.Number, chunk = h.SlabId, tier = h.Tier, power = h.Power, seed = h.Seed,
                    // Adding 0 turns -0 into 0: the same number, but Unity's JSON reader loses the minus.
                    at = h.LocalPosition + 0f, way = h.LocalDirection + 0f, worldAt = h.WorldPosition + 0f, worldWay = h.WorldDirection + 0f,
                    dissolveShare = h.Evaporation.Share, dissolveRadius = h.Evaporation.Radius,
                }));
            }
            File.WriteAllText(PathFor(savePath), text.Append("\n]}\n").ToString());
        }

        /// <summary>
        /// Reads the hits that belong to a save, oldest first. Returns false for a file that is missing, damaged or from another
        /// save, and never throws for one: nothing may depend on this file.
        /// </summary>
        /// <param name="nextHit">The next hit number in the save. The last hit in the file must be the one before it.</param>
        /// <param name="problem">What is wrong, or null.</param>
        public static bool TryRead(string savePath, int nextHit, out HitRecord[] hits, out string problem)
        {
            hits = Array.Empty<HitRecord>();
            string path = PathFor(savePath);
            if (!File.Exists(path))
            {
                problem = "there is no hit file";
                return false;
            }
            Contents contents;
            string save;
            try
            {
                contents = JsonUtility.FromJson<Contents>(File.ReadAllText(path));
                save = Fingerprint(savePath);
            }
            catch (Exception e) when (e is ArgumentException || e is IOException || e is UnauthorizedAccessException)
            {
                problem = $"the hit file cannot be read ({e.Message})";
                return false;
            }
            if (contents == null || contents.hits == null)
                problem = "the hit file is damaged";
            else if (contents.version != CurrentVersion)
                problem = $"the hit file has version {contents.version}, this game reads version {CurrentVersion}";
            else if (contents.save != save)
                problem = "the hit file belongs to another save";
            else if (!NumbersAreRight(contents.hits, nextHit))
                problem = "the hit file is damaged: hits are missing from it";
            else
                problem = null;
            if (problem != null) return false;

            hits = new HitRecord[contents.hits.Length];
            for (int i = 0; i < hits.Length; i++)
            {
                SavedHit h = contents.hits[i];
                hits[i] = new HitRecord(h.number, h.chunk, h.power, h.tier, h.seed, h.worldAt, h.worldWay, h.at, h.way,
                    new Evaporation(h.dissolveShare, h.dissolveRadius));
            }
            return true;
        }

        // The oldest may have been dropped, but there are no gaps, and the last one is the last hit before saving.
        private static bool NumbersAreRight(IReadOnlyList<SavedHit> hits, int nextHit)
        {
            int first = nextHit - hits.Count;
            if (first < 0) return false;
            for (int i = 0; i < hits.Count; i++) if (hits[i].number != first + i) return false;
            return true;
        }

        /// <summary>One number for everything in a file (the published FNV-1a sum, 64 bits), as text.</summary>
        private static string Fingerprint(string path)
        {
            ulong sum = 14695981039346656037UL;
            unchecked
            {
                foreach (byte b in File.ReadAllBytes(path)) sum = (sum ^ b) * 1099511628211UL;
            }
            return sum.ToString("x16", CultureInfo.InvariantCulture);
        }
    }
}
