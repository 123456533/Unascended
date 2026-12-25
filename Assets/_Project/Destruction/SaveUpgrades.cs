using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unascended.Destruction
{
    /// <summary>A good save, but written by a newer version of the game.</summary>
    public sealed class NewerSaveException : Exception
    {
        public NewerSaveException(string message) : base(message) { }
    }

    /// <summary>
    /// Turns old saves into the current format (Step 6 slice 6d). There is one step per version, from each version to the next, so an
    /// old save goes through all steps in between and no step ever has to change.
    ///
    /// To change the format: raise <see cref="StructureSnapshot.CurrentVersion"/> by one, add the step from the version before to
    /// <see cref="Steps"/> (with its own copy of the old layout, never the current classes), and add a sample file
    /// save-v(number).json to Tests/EditMode/SampleSaves. Never change an old sample. The same in every version: the file is
    /// JSON, it has a "version" number, and it ends with the checksum.
    /// </summary>
    public static class SaveUpgrades
    {
        /// <summary>By the version a step starts from: takes a file's text and returns it one version newer. The checksum need not be right in it.</summary>
        public static readonly IReadOnlyDictionary<int, Func<string, string>> Steps = new Dictionary<int, Func<string, string>>();   // version 1 is the first

        [Serializable]
        private struct VersionOnly
        {
            public int version;
        }

        /// <summary>Returns the text in the current version. Unchanged if it already is.</summary>
        /// <exception cref="NewerSaveException">The save is newer than this game.</exception>
        /// <exception cref="FormatException">There is no way from its version to the current one.</exception>
        public static string ToCurrent(string json, IReadOnlyDictionary<int, Func<string, string>> steps)
        {
            int version = VersionOf(json);
            if (version > StructureSnapshot.CurrentVersion)
                throw new NewerSaveException($"The save has version {version}, this game knows versions up to {StructureSnapshot.CurrentVersion}.");
            while (version < StructureSnapshot.CurrentVersion)
            {
                if (!steps.TryGetValue(version, out Func<string, string> step))
                    throw new FormatException($"The save has version {version}, which this game cannot read.");
                json = step(json);
                int now = VersionOf(json);
                if (now != version + 1) throw new FormatException($"Upgrading the save from version {version} gave version {now}.");
                version = now;
            }
            return json;
        }

        private static int VersionOf(string json) => JsonUtility.FromJson<VersionOnly>(json).version;
    }
}
