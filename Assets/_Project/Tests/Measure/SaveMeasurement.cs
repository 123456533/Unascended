using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Unascended.Tests
{
    /// <summary>
    /// The save part of the measurement (Step 6 slice 6e, tools/measure-breaks.ps1 -Save): size of the save and times of saving and
    /// loading after more and more hits, and after a base cut. Saves and loads with the keys K and L, into its own
    /// file in Logs/measure/saves, never the player's save.
    /// </summary>
    public static partial class BreakMeasurement
    {
        private static bool OnlySave => Environment.GetCommandLineArgs().Contains("-measureSave");

        /// <summary>All patterns, everything twice (-Save -Full), instead of tier 4 all around and the base cut once.</summary>
        private static bool FullSave => Environment.GetCommandLineArgs().Contains("-measureFull");

        /// <summary>Only this pattern, once, and no base cut (-Save -Pattern tier1), or null.</summary>
        private static string OnlyPattern => Environment.GetCommandLineArgs().SkipWhile(a => a != "-measurePattern").Skip(1).FirstOrDefault();

        private static readonly int[] SaveStages = { 0, 10, 20, 50, 100, 200, 500 };

        /// <summary>
        /// The series of fixed hits. Tier 4 all around fells the tower after about 20 hits, so the others keep it standing longer:
        /// to see whether the size follows the chunks that are left or the hits.
        /// </summary>
        private static readonly (string name, float[] powers, bool topDown)[] Patterns =
        {
            ("tier4", new[] { 1f }, false),
            ("tier4top", new[] { 1f }, true),
            ("mixed", new[] { 0.2f, 0.4f, 0.6f, 1f }, false),
            ("tier1", new[] { 0.2f }, false),
        };
        private const int SavesPerStage = 5, LoadsPerStage = 3;

        private static string SavesDir => Path.GetFullPath(Path.Combine(OutDir, "saves"));

        private static readonly List<string> saveTable = new List<string>();

        // The checksum of the save at each stage of the first run: the second run must give the same.
        private static readonly Dictionary<string, string> firstRun = new Dictionary<string, string>();

        // What the game itself said about its last save or load.
        private static string saidWhat;
        private static double saidMilliseconds, saidBackground;

        private static IEnumerator SaveSessions()
        {
            Directory.CreateDirectory(SavesDir);
            foreach (string old in Directory.GetFiles(SavesDir)) File.Delete(old);
            saveTable.Clear();
            firstRun.Clear();
            for (int run = 1; run <= (FullSave ? 2 : 1); run++)
            {
                int r = run;
                if (OnlyPattern != null && Patterns.All(p => p.name != OnlyPattern)) throw new ArgumentException($"No pattern {OnlyPattern}.");
                foreach (var pattern in OnlyPattern != null ? Patterns.Where(p => p.name == OnlyPattern) : FullSave ? Patterns : Patterns.Take(1))
                {
                    var p = pattern;
                    yield return Session($"save{r}-{p.name}", caster => SaveAfterHits(caster, r, p.name, p.powers, p.topDown));
                }
                if (OnlyPattern == null) yield return Session("savecut" + r, caster => SaveAfterCut(caster, r));
            }
            Line("\n=== Table (times in ms, median / longest; frames are the game's own part)");
            Line("run | stage | standing chunks | attachments | file KB | gzip KB | KB per chunk | save | background | save frame | load | load frame");
            foreach (string row in saveTable) Line(row);
        }

        private static IEnumerator SaveAfterHits(BaselineCaster caster, int run, string pattern, float[] powers, bool topDown)
        {
            PrepareSaving(caster, run);
            MethodInfo applyHit = typeof(BaselineCaster).GetMethod("ApplyHit", BindingFlags.Instance | BindingFlags.NonPublic);
            int hits = 0, aim = 0, largestFall = 0, largestFallAt = 0, mostChunks = 0, mostChunksAt = 0, largestFile = 0, largestFileAt = 0;
            var spawner = UnityEngine.Object.FindAnyObjectByType<TowerSpawner>();
            var growth = new StringBuilder("hits,standing chunks,file bytes\n");
            void NoteSize()
            {
                int chunks = tower.Live.Count, size = spawner.TakeSnapshot(caster.Hits).ToJson().Length;   // plain ASCII: characters are bytes
                growth.Append($"{hits},{chunks},{size}\n");
                if (chunks > mostChunks) (mostChunks, mostChunksAt) = (chunks, hits);
                if (size > largestFile) (largestFile, largestFileAt) = (size, hits);
            }
            foreach (int stage in SaveStages)
            {
                int first = Recorded;
                while (hits < stage)
                {
                    float limit = Time.realtimeSinceStartup + 20f;
                    while (tower.IsBuilding)
                    {
                        if (Time.realtimeSinceStartup > limit) throw new TimeoutException("A break was not finished.");
                        yield return null;
                    }
                    NoteSize();
                    if (tower.Live.Count == 0) break;
                    if (!NextFixedHit(topDown, ref aim, out RaycastHit hit, out Vector3 direction))
                    {
                        Line($"   nothing that stands is in any line of the pattern any more after {hits} hits");
                        break;
                    }
                    var arguments = new object[] { hit.collider.GetComponent<ImpactTarget>(), powers[hits % powers.Length], hit.point, direction, null };
                    bool recorded = false;
                    yield return InGame(() => recorded = (bool)applyHit.Invoke(caster, arguments));
                    if (!recorded) throw new InvalidOperationException("A hit was not recorded.");
                    while (tower.IsBuilding) yield return null;
                    BreakResult broke = tower.LastHitBreak;
                    hits++;
                    if (broke.LargestFall > largestFall) (largestFall, largestFallAt) = (broke.LargestFall, hits);
                    yield return null;
                }
                Line($"\n{hits} hits ({aim} lines tried), largest group that fell so far: {largestFall} chunks at hit {largestFallAt}");
                yield return Seconds(2f);
                NoteSize();
                Line($"most standing chunks so far: {mostChunks} after {mostChunksAt} hits; largest save so far: {Kb(largestFile)} KB after {largestFileAt} hits");
                Line($"in these hits, most in one frame: whole frame {F(MostInAFrame("PlayerLoop", first, Recorded))}, load check {F(MostInAFrame(LoadName, first, Recorded))}, " +
                     $"balance check {F(MostInAFrame(BalanceName, first, Recorded))}, pillar cracks {F(MostInAFrame(PillarsName, first, Recorded))} ms");
                DescribeCollapse(first, Recorded);
                yield return MeasureSaving(caster, run, $"{pattern} {hits} hits");
                if (hits < stage) break;   // nothing left to hit
            }
            File.WriteAllText(Path.Combine(OutDir, $"save{run}-{pattern}-growth.csv"), growth.ToString());
        }

        private static IEnumerator SaveAfterCut(BaselineCaster caster, int run)
        {
            PrepareSaving(caster, run);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.B));
            yield return Frames(2);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            float limit = Time.realtimeSinceStartup + 20f;
            while (!tower.Bodies.Any(b => b != null && b.mass > 300000f))
            {
                if (Time.realtimeSinceStartup > limit) throw new InvalidOperationException("The top did not come off.");
                yield return null;
            }
            // Once while the top falls and lands: the busiest moment to save.
            caster.UseHitFile = false;
            for (int i = 0; i < 4; i++)
            {
                yield return Seconds(0.6f);
                yield return SaveOrLoad(Key.K);
                Line($"saved while the top falls: {F(saidMilliseconds)} ms, longest frame {F(saveFrame)} ms");
            }
            yield return Seconds(CollapseSeconds);
            yield return MeasureSaving(caster, run, $"base cut ({hitLog.NextNumber} hits)");
        }

        private static void PrepareSaving(BaselineCaster caster, int run)
        {
            caster.SavePath = Path.Combine(SavesDir, $"run{run}.json");
            Application.logMessageReceived -= ListenToSaves;
            Application.logMessageReceived += ListenToSaves;
        }

        private static void ListenToSaves(string message, string stack, LogType type)
        {
            if (type != LogType.Log)
            {
                if (type == LogType.Warning && message.Contains("ave")) saidWhat = "Problem: " + message;
                return;
            }
            Match m = Regex.Match(message, @"^(Saved|Loaded) \d+ chunks?   [\d.]+ KB   ([\d.]+) ms(?:   \(background ([\d.]+) ms\))?");
            if (!m.Success) return;
            saidWhat = m.Groups[1].Value;
            saidMilliseconds = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            saidBackground = m.Groups[3].Success ? double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0.0;
        }

        /// <summary>
        /// The next line of the pattern that meets something standing. Line n is always the same: level, toward the tower's middle,
        /// each turned by 137.5 degrees from the one before, at heights spread evenly from 1 to 19 m, or going down 0.35 m each time
        /// and starting at the top again.
        /// </summary>
        private static bool NextFixedHit(bool topDown, ref int aim, out RaycastHit hit, out Vector3 direction)
        {
            for (int tries = 0; tries < 2000; tries++)
            {
                float share = 0f, part = 0.5f;   // 1/2, 1/4, 3/4, 1/8, 5/8, ...
                for (int n = aim + 1; n > 0; n >>= 1, part *= 0.5f) if ((n & 1) != 0) share += part;
                Vector3 outward = Quaternion.Euler(0f, 137.5f * aim % 360f, 0f) * Vector3.back;
                float height = topDown ? 19.5f - 0.35f * (aim % 54) : 1f + 18f * share;
                aim++;
                direction = tower.transform.TransformDirection(-outward);
                Vector3 from = tower.transform.TransformPoint(outward * 30f + Vector3.up * height);
                if (tower.RaycastStanding(from, direction, 60f, out hit)) return true;
            }
            hit = default;
            direction = default;
            return false;
        }

        private static double saveFrame;   // longest frame of the latest save or load

        /// <summary>Presses K or L once, waits until the game says it is done, and finds the longest frame.</summary>
        private static IEnumerator SaveOrLoad(Key key)
        {
            int from = Recorded;
            saidWhat = null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return Frames(2);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            float limit = Time.realtimeSinceStartup + 20f;
            while (saidWhat == null)
            {
                if (Time.realtimeSinceStartup > limit) throw new TimeoutException($"Key {key} did nothing.");
                yield return null;
            }
            if (saidWhat != (key == Key.K ? "Saved" : "Loaded")) throw new InvalidOperationException(saidWhat);
            yield return Frames(3);
            saveFrame = Column(0, from, Recorded).Max();
        }

        private static IEnumerator MeasureSaving(BaselineCaster caster, int run, string stage)
        {
            // Recordings hold a limited number of frames, so every stage starts new ones.
            StopRecorders();
            events.Clear();
            counts.Clear();
            StartRecorders();
            yield return Seconds(1f);
            Line($"before saving: {tower.Live.Count} standing chunks, {tower.Bodies.Count} bodies, frames median " +
                 $"{F(Median(Column(0, 0, Recorded)))} longest {F(Column(0, 0, Recorded).Max())} ms");

            string path = caster.SavePath;
            var saves = new List<double>();
            var frames = new List<double>();
            var background = new List<double>();
            foreach (bool hitFile in new[] { false, true })
            {
                caster.UseHitFile = hitFile;
                var times = new List<double>();
                var longest = new List<double>();
                var behind = new List<double>();
                for (int i = 0; i < SavesPerStage; i++)
                {
                    yield return SaveOrLoad(Key.K);
                    times.Add(saidMilliseconds);
                    behind.Add(saidBackground);
                    longest.Add(saveFrame);
                    yield return Frames(10);
                }
                Line($"K, hit file {(hitFile ? "on " : "off")}: save {All(times)} ms, background {All(behind)} ms; longest frame {All(longest)} ms");
                if (!hitFile) (saves, frames, background) = (times, longest, behind);
            }

            string json = File.ReadAllText(path);
            byte[] bytes = File.ReadAllBytes(path);
            StructureSnapshot saved = StructureSnapshot.FromJson(json);
            int chunks = saved.chunks.Length, attachments = saved.chunks.Sum(c => c.holds.Length);
            var spawner = UnityEngine.Object.FindAnyObjectByType<TowerSpawner>();
            DescribeSaveParts(spawner, caster, json, bytes, out long zipped);

            var loads = new List<double>();
            var loadFrames = new List<double>();
            for (int i = 0; i < LoadsPerStage; i++)
            {
                yield return SaveOrLoad(Key.L);
                tower = spawner.Structure;
                hitLog = caster.Hits;
                hitsSeen = hitLog.NextNumber;
                landingsSeen = 0;
                loads.Add(saidMilliseconds);
                loadFrames.Add(saveFrame);
                if (spawner.TakeSnapshot(caster.Hits).ToJson() != json) throw new InvalidOperationException("The loaded tower differs from the save.");
                yield return Frames(10);
            }
            Line($"L: load {All(loads)} ms; longest frame {All(loadFrames)} ms; the loaded tower gives the same save, character for character");

            string sum = Checksum.Of(bytes);
            string name = Regex.Replace(stage, @"[^\w]+", "-").Trim('-');
            File.Copy(path, Path.Combine(SavesDir, $"run{run}-{name}.json"), true);
            if (firstRun.TryGetValue(stage, out string before)) Line($"same file as in run 1: {(before == sum ? "yes" : "NO")}");
            else firstRun[stage] = sum;
            saveTable.Add($"{run} | {stage} | {chunks} | {attachments} | {Kb(bytes.Length)} | {Kb(zipped)} | " +
                          $"{F(bytes.Length / 1024.0 / Math.Max(1, chunks))} | {Short(saves)} | {Short(background)} | {Short(frames)} | {Short(loads)} | {Short(loadFrames)}");
            WriteFrames($"save{run}-{name}");
        }

        /// <summary>Where the time goes: the steps of SaveFile.Write and TryRead one by one, and what zipping would add.</summary>
        private static void DescribeSaveParts(TowerSpawner spawner, BaselineCaster caster, string json, byte[] bytes, out long zipped)
        {
            StructureSnapshot snapshot = spawner.TakeSnapshot(caster.Hits);
            string other = Path.Combine(SavesDir, "parts.tmp");
            byte[] small = null;
            Line("   parts, median of 5: " + string.Join(", ", new (string name, Action action)[]
            {
                ("copy the chunks", () => spawner.TakeSnapshot(caster.Hits)),
                ("make the text with checksum", () => snapshot.ToJson()),
                ("of that the checksum", () => Checksum.Of(bytes)),
                ("write and wait for the disk", () =>
                {
                    using var file = new FileStream(other, FileMode.Create, FileAccess.Write, FileShare.None);
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }),
                ("read and check the old save", () => StructureSnapshot.IsWhole(File.ReadAllText(caster.SavePath))),
                ("read a save's text into chunks", () => StructureSnapshot.FromJson(json)),
                ("zip", () => small = Zip(bytes, System.IO.Compression.CompressionLevel.Optimal)),
                ("zip fast", () => Zip(bytes, System.IO.Compression.CompressionLevel.Fastest)),
                ("unzip", () => Unzip(small)),
            }.Select(p => $"{p.name} {F(MedianTime(p.action))}")) + " ms");
            zipped = small.Length;
            Line($"   {Kb(bytes.Length)} KB plain, {Kb(zipped)} KB zipped, {Kb(Zip(bytes, System.IO.Compression.CompressionLevel.Fastest).Length)} KB zipped fast");
            File.Delete(other);
        }

        private static byte[] Zip(byte[] bytes, System.IO.Compression.CompressionLevel level)
        {
            using var to = new MemoryStream();
            using (var zip = new GZipStream(to, level)) zip.Write(bytes, 0, bytes.Length);
            return to.ToArray();
        }

        private static byte[] Unzip(byte[] bytes)
        {
            using var to = new MemoryStream();
            using var zip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
            zip.CopyTo(to);
            return to.ToArray();
        }

        private static double MedianTime(Action action) => Median(Enumerable.Range(0, 5).Select(_ =>
        {
            var watch = Stopwatch.StartNew();
            action();
            return watch.Elapsed.TotalMilliseconds;
        }).ToArray());

        private static double Median(IEnumerable<double> values)
        {
            double[] sorted = values.OrderBy(v => v).ToArray();
            return sorted.Length == 0 ? 0.0 : sorted[sorted.Length / 2];
        }

        private static string All(IEnumerable<double> values) => string.Join(" ", values.Select(F));

        private static string Short(List<double> values) => $"{F(Median(values))} / {F(values.Max())}";

        private static string Kb(long bytes) => (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture);
    }
}
