using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>Why a save was not loaded.</summary>
    public enum SaveProblem
    {
        None = 0,
        Missing,
        /// <summary>It is there, but Windows does not let us read it, for example because another program has it open.</summary>
        CannotOpen,
        Damaged,
        /// <summary>A good save, but of another structure.</summary>
        OtherStructure,
        /// <summary>A good save, but from a newer version of the game.</summary>
        TooNew,
    }

    /// <summary>What there is beside the save, for the message about a missing or damaged one.</summary>
    public enum BackupState
    {
        None = 0,
        Good,
        Unusable,
    }

    /// <summary>
    /// Where the baseline test's one save is, and writing and reading it (Step 6 slice 6a). It is in Windows' folder for this
    /// player's game data, outside the project. Slice 6d: a save is never half written, the one before is kept as a backup,
    /// and reading a bad file gives a reason instead of an exception. The backup is never loaded by itself (owner decision 2026-12-24).
    /// </summary>
    public static class SaveFile
    {
        /// <summary>On Windows: C:\Users\(name)\AppData\LocalLow\(company)\(game)\Saves\baseline.json.</summary>
        public static string DefaultPath => Path.GetFullPath(Path.Combine(Application.persistentDataPath, "Saves", "baseline.json"));

        /// <summary>The save before the current one: baseline.backup.json.</summary>
        public static string BackupPathFor(string path) => Path.ChangeExtension(path, ".backup.json");

        /// <summary>The save while it is being written: baseline.new.json.</summary>
        public static string NewPathFor(string path) => Path.ChangeExtension(path, ".new.json");

        /// <summary>
        /// Writes a save and returns its size in bytes. The whole file is written under another name and then swapped in, so a crash
        /// or a full disk never leaves half a save. The save before becomes the backup, unless it is damaged: then the older, good
        /// backup stays. Throws an IOException or UnauthorizedAccessException if it cannot be written.
        /// </summary>
        public static long Write(string path, StructureSnapshot snapshot)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string newPath = NewPathFor(path);
            byte[] bytes = Encoding.UTF8.GetBytes(snapshot.ToJson());
            try
            {
                using (var file = new FileStream(newPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);   // really on the disk, not only in Windows' memory, before the old save goes
                }
                if (!File.Exists(path)) File.Move(newPath, path);
                else File.Replace(newPath, path, StructureSnapshot.IsWhole(File.ReadAllText(path)) ? BackupPathFor(path) : null);
            }
            catch
            {
                TryDelete(newPath);
                throw;
            }
            return bytes.Length;
        }

        // The error that led here says more than one about cleaning up. The next save writes over the file anyway.
        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
        }

        /// <summary>Reads and checks a save. Never throws for a bad file, and gives no snapshot for one.</summary>
        /// <param name="structure">Name of the data file of the structure it must be of.</param>
        /// <param name="detail">What exactly is wrong, for the Console, or null.</param>
        public static SaveProblem TryRead(string path, string structure, out StructureSnapshot snapshot, out string detail)
        {
            snapshot = null;
            detail = null;
            if (!File.Exists(path)) return SaveProblem.Missing;
            StructureSnapshot read;
            try
            {
                read = StructureSnapshot.FromJson(File.ReadAllText(path));
            }
            catch (FormatException e)
            {
                detail = e.Message;
                return SaveProblem.Damaged;
            }
            catch (NewerSaveException e)
            {
                detail = e.Message;
                return SaveProblem.TooNew;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                detail = e.Message;
                return SaveProblem.CannotOpen;
            }
            if (read.structure != structure)
            {
                detail = $"The save is of '{read.structure}', this is '{structure}'.";
                return SaveProblem.OtherStructure;
            }
            snapshot = read;
            return SaveProblem.None;
        }

        /// <summary>Whether there is a backup, and whether it could be loaded. Only looks.</summary>
        public static BackupState LookAtBackup(string path, string structure)
        {
            switch (TryRead(BackupPathFor(path), structure, out _, out _))
            {
                case SaveProblem.None: return BackupState.Good;
                case SaveProblem.Missing: return BackupState.None;
                default: return BackupState.Unusable;
            }
        }

        /// <summary>The message on screen for a save that was not loaded: one or two short lines.</summary>
        public static string Describe(SaveProblem problem, BackupState backup)
        {
            switch (problem)
            {
                case SaveProblem.Missing:
                    return backup == BackupState.Good
                        ? "No save to load.\nA backup exists (not loaded, see Console)."
                        : "No save to load. Press K first.";
                case SaveProblem.CannotOpen: return "The save cannot be opened. Nothing was loaded.";
                case SaveProblem.OtherStructure: return "The save is of another tower. Nothing was loaded.";
                case SaveProblem.TooNew: return "The save is from a newer version of the game.\nNothing was loaded.";
                default:
                    return "The save is damaged. Nothing was loaded.\n" +
                           (backup == BackupState.Good ? "A backup exists (not loaded, see Console)." :
                               backup == BackupState.None ? "There is no backup." : "The backup cannot be loaded either.");
            }
        }
    }
}
