using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Unascended.Destruction
{
    /// <summary>What became of a save that was written in the background.</summary>
    public struct BackgroundSaveResult
    {
        /// <summary>Where the save is, and how many chunks and bytes are in it.</summary>
        public string Path;
        public int Chunks;
        public long Bytes;

        /// <summary>From the start in the background until everything was written.</summary>
        public double Milliseconds;

        /// <summary>Why it was not saved, or null. Then the save before is still there.</summary>
        public Exception Error;

        /// <summary>Why the hit file was not written, or null. The save itself is good.</summary>
        public Exception HitFileError;
    }

    /// <summary>
    /// Writes a save on another thread, so the game does not wait for making the text and for the disk (Step 6 slice 6f). It only
    /// gets copies: the snapshot shares nothing with the tower, which can go on breaking meanwhile. The file is
    /// the same as from <see cref="SaveFile.Write"/>, which does the work here too. One save at a time.
    /// All methods are for the main thread.
    /// </summary>
    public sealed class BackgroundSave
    {
        private Task<BackgroundSaveResult> task;

        /// <summary>Until its result is taken.</summary>
        public bool IsRunning => task != null;

        /// <summary>Only for tests: runs in the background before anything is written, for example to wait there.</summary>
        public Action BeforeWriting { get; set; }

        /// <summary>Starts writing. Nobody may change the snapshot or the list of hits after this.</summary>
        /// <param name="hits">For the hit file (debug tool), oldest first, or null for none.</param>
        public void Start(string path, StructureSnapshot snapshot, HitRecord[] hits)
        {
            if (IsRunning) throw new InvalidOperationException("The save before is not finished.");
            Action before = BeforeWriting;
            task = Task.Run(() =>
            {
                var watch = Stopwatch.StartNew();
                var result = new BackgroundSaveResult { Path = path, Chunks = snapshot.chunks.Length };
                try
                {
                    before?.Invoke();
                    result.Bytes = SaveFile.Write(path, snapshot);
                }
                catch (Exception e)
                {
                    result.Error = e;   // the main thread says so
                    return result;
                }
                try
                {
                    if (hits != null) HitFile.Write(path, hits);   // after the save, which it must match
                }
                catch (Exception e)
                {
                    result.HitFileError = e;
                }
                result.Milliseconds = watch.Elapsed.TotalMilliseconds;
                return result;
            });
        }

        /// <summary>Returns true once, when the save is finished or has failed. Does not wait.</summary>
        public bool TryTakeResult(out BackgroundSaveResult result)
        {
            result = default;
            if (task == null || !task.IsCompleted) return false;
            result = task.Result;
            task = null;
            return true;
        }

        /// <summary>Holds the game until the save is finished: when it closes, and in tests.</summary>
        public void Wait() => task?.Wait();
    }
}
