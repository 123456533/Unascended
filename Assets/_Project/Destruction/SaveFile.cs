using System.IO;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>
    /// Where the baseline test's one save is, and writing and reading it (Step 6 slice 6a). It is in Windows' folder for this
    /// player's game data, outside the project. Slice 6d adds the backup and the checks for damaged files.
    /// </summary>
    public static class SaveFile
    {
        /// <summary>On Windows: C:\Users\(name)\AppData\LocalLow\(company)\(game)\Saves\baseline.json.</summary>
        public static string DefaultPath => Path.GetFullPath(Path.Combine(Application.persistentDataPath, "Saves", "baseline.json"));

        /// <summary>Writes the save over the one before, and returns its size in bytes.</summary>
        public static long Write(string path, StructureSnapshot snapshot)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, snapshot.ToJson());
            return new FileInfo(path).Length;
        }

        public static StructureSnapshot Read(string path) => StructureSnapshot.FromJson(File.ReadAllText(path));
    }
}
