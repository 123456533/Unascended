using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Mathematics;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Unascended.Tests
{
    /// <summary>
    /// Measures tier 4 breaks (Step 3 slice 3f) and whole collapses (Step 4 slice 4f) in real Play mode.
    /// Not a test: it passes and fails nothing.
    /// Started by tools/measure-breaks.ps1, which opens the Editor in a normal window so the scene is drawn.
    /// It plays the baseline scene with a pretend mouse and keyboard, through the same controls as the player,
    /// and reads the same counters the Profiler window shows. The game code knows nothing about it.
    /// Writes Logs/measure/summary.txt and one file per session with a line per frame.
    /// Step 7 slice 7b: it also works in a built game made by tools/build-game.ps1, and does nothing there unless the game is started
    /// with -measure. What differs is in BreakMeasurement.Editor.cs and BreakMeasurement.Build.cs.
    /// </summary>
    public static partial class BreakMeasurement
    {
        /// <summary>Where the results go. A built game is told by the script (-measureOut).</summary>
        private static string OutDir => Argument("-measureOut") ?? "Logs/measure";

        /// <summary>Only the 7 single shots (measure-breaks.ps1 -Quick).</summary>
        private static bool Quick => Environment.GetCommandLineArgs().Contains("-measureQuick");

        /// <summary>Only the collapses (measure-breaks.ps1 -Collapse).</summary>
        private static bool OnlyCollapse => Environment.GetCommandLineArgs().Contains("-measureCollapse");

        /// <summary>Only the 50 rapid shots (measure-breaks.ps1 -Rapid).</summary>
        private static bool OnlyRapid => Environment.GetCommandLineArgs().Contains("-measureRapid");

        /// <summary>Unity's physics is not exactly repeatable, so every collapse is measured this often.</summary>
        private const int Collapses = 2;

        /// <summary>From when the top comes off. It lands after about 5 s and is done breaking about 2 s later.</summary>
        private const float CollapseSeconds = 9f;
        private static double TimeLimitSeconds => OnlyDraw ? 600.0 : FullSave ? 1500.0 : 300.0;

        private const string LoadName = "Break.17 Load", PillarsName = "Break.18 Pillars", BalanceName = "Break.19 Balance", MergeName = "Break.20 Merge",
            MergeSectionName = "Break.21 Merge section", SwitchBackName = "Break.22 Switch back";

        /// <summary>In front of a marker's name: the time its work takes on the graphics card, not on the processor.</summary>
        private const string GpuPrefix = "GPU time of ";

        // Name of each counter or marker, and what to divide by for a readable unit.
        private static readonly (string name, double divide)[] Wanted =
        {
            (FrameName, 1e6), ("Main Thread", 1e6), ("GC.Collect", 1e6), ("GC Allocated In Frame", 1024),
            ("SRP Batcher Draw Calls Count", 1), ("Standard Draw Calls Count", 1), ("SetPass Calls Count", 1), ("Triangles Count", 1),
            ("Total Used Memory", 1048576), ("Mesh Memory", 1048576), ("GC Used Memory", 1048576),
            ("Break.1 Reach", 1e6), ("Break.2 Scatter", 1e6), ("Break.3 Cut", 1e6), ("Break.4 Turn", 1e6),
            ("Break.5 CutAgain", 1e6), ("Break.6 Join", 1e6), ("Break.7 List", 1e6), ("Break.8 Objects", 1e6),
            ("Break.9 Fall", 1e6), ("Break.10 LetGo", 1e6), ("Break.11 Evaporate", 1e6), ("Break.12 Wide cracks", 1e6),
            ("Break.13 Shove", 1e6), ("Break.14 Tend", 1e6), ("Break.15 Particles", 1e6), ("Break.16 MakeRoom", 1e6),
            (LoadName, 1e6), (PillarsName, 1e6), (BalanceName, 1e6), (MergeName, 1e6),
            (MergeSectionName, 1e6), (SwitchBackName, 1e6),
            ("FixedUpdate.PhysicsFixedUpdate", 1e6), ("Physics.Simulate", 1e6), ("Update.ScriptRunBehaviourUpdate", 1e6),
            (DrawMainName, 1e6), (DrawThreadName, 1e6), (DrawGpuName, 1e6),
        };

        private static readonly StringBuilder report = new StringBuilder();
        private static readonly List<BreakResult> breaks = new List<BreakResult>();

        // What happened during a collapse, and how much there was, by row in the recordings.
        private static readonly List<(int row, string text)> events = new List<(int, string)>();
        private static readonly List<(int row, int bodies, int moving, int particles)> counts = new List<(int, int, int, int)>();
        private static HitLog hitLog;
        private static ParticleSystem dissolving;
        private static int hitsSeen, landingsSeen;
        private static ProfilerRecorder[] recorders;
        private static Stack<IEnumerator> work;
        private static int lastFrame;
        private static readonly System.Diagnostics.Stopwatch running = new System.Diagnostics.Stopwatch();
        private static Mouse mouse;
        private static Keyboard keyboard;
        private static DestructibleStructure tower;
        private static Vector2 cursor;
        private static BaselineCasterState watched;
        private static InputAction watchedAim;
        private static int clickSeen, castsSeen, cursorSent;
        private static Vector2 aimSeen;
        private static bool wasCasting;
        private static float stillFps;   // of the latest stretch with nothing happening

        private static void Begin()
        {
            Directory.CreateDirectory(OutDir);
            running.Restart();
            work = new Stack<IEnumerator>();
            work.Push(Everything());
        }

        /// <summary>Runs one step per game frame. Any error ends the run with exit code 1.</summary>
        /// <param name="playing">False while the Editor is not in Play mode.</param>
        private static void Step(bool playing)
        {
            try
            {
                if (running.Elapsed.TotalSeconds > TimeLimitSeconds)
                    throw new TimeoutException("The measurement took too long.");
                if (playing)
                {
                    if (Time.frameCount == lastFrame) return;
                    lastFrame = Time.frameCount;
                    WatchBreaks();
                    WatchCollapse();
                    WatchSections();
                    if (watched != null) RemoveRealDevices();
                }
                IEnumerator top = work.Peek();
                if (top.MoveNext())
                {
                    if (top.Current is IEnumerator inner) work.Push(inner);
                    return;
                }
                work.Pop();
                if (work.Count == 0) Finish(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Line("FAILED: " + e.Message);
                Finish(1);
            }
        }

        private static void Finish(int code)
        {
            Application.logMessageReceived -= ListenToSaves;
            StopRecorders();
            File.WriteAllText(Path.Combine(OutDir, "summary.txt"), report.ToString());
            Quit(code);
        }

        private static IEnumerator Everything()
        {
            PrepareView();
            if (OnlyTry)
            {
                yield return TrySession();
                yield break;
            }
            if (OnlySave)
            {
                yield return SaveSessions();
                yield break;
            }
            if (OnlyChecks)
            {
                yield return CheckSessions();
                yield break;
            }
            if (OnlyDraw)
            {
                yield return DrawSessions();
                yield break;
            }
            if (!OnlyCollapse && !OnlyRapid) yield return Session("single1", Singles);
            if (!OnlyCollapse && !Quick) yield return Session("rapid1", RapidShots);
            for (int s = 1; s <= Collapses && !Quick && !OnlyRapid; s++)
            {
                yield return Session("collapse" + s, _ => Collapse(0));
                yield return Session("burst" + s, _ => Collapse(12));
            }
        }

        private static IEnumerator Session(string name, Func<BaselineCaster, IEnumerator> play)
        {
            yield return EnterGame();
            Application.runInBackground = true;
            AddPretendDevices();
            yield return Seconds(1f);

            tower = UnityEngine.Object.FindAnyObjectByType<DestructibleStructure>();
            var caster = UnityEngine.Object.FindAnyObjectByType<BaselineCaster>();
            if (tower == null || caster == null) throw new InvalidOperationException("Tower or caster not found.");
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            watched = (BaselineCasterState)typeof(BaselineCaster).GetField("state", hidden).GetValue(caster);
            watchedAim = (InputAction)typeof(BaselineCaster).GetField("aimAction", hidden).GetValue(caster);
            hitLog = (HitLog)typeof(BaselineCaster).GetField("hits", hidden).GetValue(caster);
            dissolving = GameObject.Find("Dissolving stone").GetComponent<ParticleSystem>();
            events.Clear();
            counts.Clear();
            castsSeen = hitsSeen = landingsSeen = 0;
            ForgetSections();
            InputSystem.onAfterUpdate += WatchInput;
            breaks.Clear();
            StartRecorders();
            Line($"\n=== {name}   Game view {Screen.width} x {Screen.height}, vSyncCount {QualitySettings.vSyncCount}, " +
                 $"target frame rate {Application.targetFrameRate}");
            if (!name.StartsWith("collapse") && !name.StartsWith("burst") && !OnlyTry) yield return Still("untouched tower");

            AimAt(0f, 10f);
            SendMouse(scroll: 40f);
            yield return Frames(3);
            SendMouse();
            yield return Frames(3);
            if (caster.Tier != 4) throw new InvalidOperationException($"Tier is {caster.Tier}, not 4.");

            yield return play(caster);

            WriteFrames(name);
            StopRecorders();
            InputSystem.onAfterUpdate -= WatchInput;
            watched = null;
            tower = null;
            hitLog = null;
            dissolving = null;
            InputSystem.RemoveDevice(mouse);
            InputSystem.RemoveDevice(keyboard);
            yield return LeaveGame();
        }

        private static IEnumerator Singles(BaselineCaster caster)
        {
            float[] heights = { 2.5f, 7.5f, 12.5f, 17.5f, 7.5f, 12.5f, 10f };
            for (int i = 0; i < heights.Length; i++)
            {
                int from = Recorded, before = breaks.Count;
                AimAt(0f, heights[i]);
                yield return Shoot();
                yield return Seconds(1.7f);
                if (i < 4 && !breaks.Skip(before).Any(b => b.LandingDepth == 0)) throw new InvalidOperationException($"Shot {i + 1} broke nothing. {Explain(caster)}");
                Line($"shot {i + 1} ({(i < 4 ? "undamaged" : "broken")} wall, height {heights[i]}): " +
                     (breaks.Skip(before).Any(b => b.LandingDepth == 0) ? Describe(breaks.Skip(before).First(b => b.LandingDepth == 0)) : "no break") +
                     $"; now {tower.Bodies.Count} bodies, {tower.Landings.Count} landings so far");
                DescribeFrames(from, Recorded);
                DescribeParts(from, Recorded);
            }
            yield return Still("after 7 single shots");
        }

        private static IEnumerator RapidShots(BaselineCaster caster)
        {
            yield return Rapid(15, 0);
            yield return Still("after 15 rapid shots");
            if (stillFps < 30f)
            {
                Line("already below 30 frames per second, so the other 35 shots are skipped (they take minutes)");
                yield break;
            }
            yield return Rapid(35, 15);
            yield return Still("after 50 rapid shots");
        }

        /// <summary>
        /// Key B cuts the base, the top falls, lands and breaks (Step 4 slice 4f). Then a burst of shots, if asked, at the
        /// heaviest thing that fell, from the moment the top comes off, so some hit it falling and some landed.
        /// </summary>
        private static IEnumerator Collapse(int shots)
        {
            int start = Recorded;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.B));
            yield return Frames(2);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            float limit = Time.realtimeSinceStartup + 20f;
            while (!tower.Bodies.Any(b => b != null && b.mass > 300000f))
            {
                if (Time.realtimeSinceStartup > limit) throw new InvalidOperationException("The top did not come off.");
                yield return null;
            }
            int off = Recorded;
            float time = Time.realtimeSinceStartup;
            Line($"the top came off: {hitLog.NextNumber} cutting hits");
            for (int i = 0; i < shots; i++)
            {
                AimAt(tower.Bodies.Where(b => b != null).OrderByDescending(b => b.mass).First().worldCenterOfMass);
                yield return Shoot();
                yield return Seconds(0.52f);
            }
            while (Time.realtimeSinceStartup < time + CollapseSeconds) yield return null;

            Line("cutting:");
            DescribeCollapse(start, off);
            Line($"falling and landing, {CollapseSeconds} s{(shots > 0 ? $", with {shots} shots" : "")}: {tower.Landings.Count} landings broke something, " +
                 $"large splits: {string.Join(", ", tower.Landings.Where(l => l.Parts > 1).Select(l => $"{l.Mass / 1000f:0} t in {l.Parts}"))}");
            DescribeCollapse(off, Recorded);
            DescribeSections(start, Recorded);
            Line($"   bodies at the end {tower.Bodies.Count}, fallen chunks {tower.Fallen.Count}, standing chunks {tower.Live.Count}");
            yield return Still("after the collapse");
        }

        /// <summary>Notes hits and landings when they happen, and counts bodies and particles.</summary>
        private static void WatchCollapse()
        {
            if (tower == null || hitLog == null || recorders == null) return;
            NoteBreakFrame();
            if (hitLog.NextNumber > hitsSeen) events.Add((Recorded, $"hit {hitLog.NextNumber - 1}"));
            hitsSeen = hitLog.NextNumber;
            for (; landingsSeen < tower.Landings.Count; landingsSeen++)
            {
                LandingRecord l = tower.Landings[landingsSeen];
                events.Add((Recorded, $"landing of {l.Mass / 1000f:0.0} t, depth {l.Depth}, {l.Parts} parts"));
            }
            int moving = 0;
            foreach (Rigidbody b in tower.Bodies) if (b != null && !b.IsSleeping()) moving++;
            counts.Add((Recorded, tower.Bodies.Count, moving, dissolving.particleCount + tower.DebrisParticles));
        }

        /// <summary>The frames of a stretch of a collapse, what made the slowest ones slow, and how much there was.</summary>
        private static void DescribeCollapse(int from, int to)
        {
            DescribeFrames(from, to);
            Line($"   frames over 16.7 ms: {Column(0, from, to).Count(v => v > 16.7)}");
            var mine = counts.Where(c => c.row >= from && c.row < to).ToArray();
            if (mine.Length > 0)
                Line($"   most bodies {mine.Max(c => c.bodies)}, most moving at once {mine.Max(c => c.moving)}, most particles {mine.Max(c => c.particles)}");
            foreach (int row in Enumerable.Range(from, to - from).OrderByDescending(r => Value(0, r)).Take(6).OrderBy(r => r))
            {
                string near = string.Join("; ", events.Where(e => e.row >= row - 1 && e.row <= row + 1).Select(e => $"{e.text} ({e.row - row:+0;-0;0})").Take(4));
                Line($"   frame {row}: {F(Value(0, row))} ms [{near}]");
                Line("      " + string.Join(", ", Enumerable.Range(1, Wanted.Length - 1)
                    .Where(r => Wanted[r].divide == 1e6 && Wanted[r].name != "Main Thread" && Value(r, row) >= 0.5)
                    .Select(r => $"{Wanted[r].name} {F(Value(r, row))}")));
            }
        }

        private static IEnumerator Rapid(int shots, int first)
        {
            int from = Recorded, before = breaks.Count, frame = Time.frameCount;
            float time = Time.realtimeSinceStartup;
            for (int i = first; i < first + shots; i++)
            {
                if (i % 5 == 0) Line($"   before shot {i + 1}: {tower.Bodies.Count} bodies");
                // Up and down the side facing the camera, and from side to side.
                AimAt(Mathf.Sin(i * 2.4f) * 1.8f, 10f + 8f * Mathf.Sin(i * 0.7f));
                yield return Shoot();
                yield return Seconds(0.52f);   // a full power cast takes 0.5 s
            }
            yield return Seconds(1.5f);
            float seconds = Time.realtimeSinceStartup - time;
            List<BreakResult> mine = breaks.Skip(before).Where(b => b.LandingDepth == 0).ToList();
            if (mine.Count == 0) throw new InvalidOperationException("The rapid shots broke nothing.");
            Line($"{shots} rapid shots in {F(seconds)} s: {mine.Count} breaks, average {F((Time.frameCount - frame) / seconds)} fps");
            foreach (BreakResult b in mine) Line("   " + Describe(b));
            DescribeFrames(from, Recorded);
            DescribeDebris(from, Recorded);
            DescribeSections(from, Recorded);
        }

        /// <summary>How much debris there was, and where it came from (Step 5 slice 5a).</summary>
        private static void DescribeDebris(int from, int to)
        {
            var mine = counts.Where(c => c.row >= from && c.row < to).ToArray();
            DebrisCount now = tower.CountDebris();
            LandingRecord[] landings = tower.Landings.ToArray();
            const float cubicMetre = 2500f;   // kg of stone
            Line($"   debris: most bodies {(mine.Length > 0 ? mine.Max(c => c.bodies) : 0)}, most moving at once {(mine.Length > 0 ? mine.Max(c => c.moving) : 0)}; " +
                 $"now {now.Bodies} bodies ({now.Moving} moving, {now.Chunks} chunks), limit {tower.MostBodies}");
            Line($"   so far {landings.Length} landings broke something and added {tower.BodiesFromLandings} bodies; " +
                 $"{landings.Count(l => l.Mass < cubicMetre)} of them were of bodies under 1 m3");
        }

        /// <summary>Refills flux, then clicks once.</summary>
        private static IEnumerator Shoot()
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
            yield return Frames(2);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            SendMouse(click: true);
            yield return Frames(2);
            SendMouse();
        }

        /// <summary>Two seconds with nothing happening: frame rate, draw calls and memory.</summary>
        private static IEnumerator Still(string label)
        {
            int from = Recorded, frame = Time.frameCount;
            float time = Time.realtimeSinceStartup;
            yield return Seconds(1.7f);
            float seconds = Time.realtimeSinceStartup - time;
            stillFps = (Time.frameCount - frame) / seconds;
            Line($"{label}: average {F(stillFps)} fps, {tower.Live.Count} standing chunks, {tower.Bodies.Count} bodies, {tower.Landings.Count} landings so far");
            DescribeFrames(from, Recorded);
            for (int r = 3; r < Wanted.Length; r++)
                if (recorders[r].Valid && !Wanted[r].name.StartsWith(BreakMarkers.Prefix))
                    Line($"   {Wanted[r].name}: {F(Column(r, from, Recorded).OrderBy(v => v).ElementAt((Recorded - from) / 2))}");
        }

        private static IEnumerator Seconds(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        /// <summary>Keeps the final numbers of every break: its times grow for a few frames.</summary>
        private static void WatchBreaks()
        {
            if (tower == null || tower.LastBreak.PieceCount == 0) return;
            BreakResult now = tower.LastBreak;
            if (breaks.Count > 0 && breaks[breaks.Count - 1].ChunksNow == now.ChunksNow &&
                breaks[breaks.Count - 1].LandingDepth == now.LandingDepth &&
                breaks[breaks.Count - 1].Milliseconds <= now.Milliseconds) breaks[breaks.Count - 1] = now;
            else breaks.Add(now);
        }

        private static void AimAt(float x, float height) => AimAt(new Vector3(x, height, -3f));

        private static void AimAt(Vector3 point)
        {
            cursor = Camera.main.WorldToScreenPoint(point);
            SendMouse();
        }

        private static void SendMouse(float scroll = 0f, bool click = false)
        {
            cursorSent = Time.frameCount;
            var state = new MouseState { position = cursor, scroll = new Vector2(0f, scroll) };
            InputSystem.QueueStateEvent(mouse, click ? state.WithButton(MouseButton.Left) : state);
        }

        /// <summary>Takes the real mouse and keyboard out of this Unity window while measuring. Switching them off is not enough:
        /// the aim would stay at the real mouse's last position.</summary>
        private static void AddPretendDevices()
        {
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            RemoveRealDevices();
            mouse = InputSystem.AddDevice<Mouse>();
            keyboard = InputSystem.AddDevice<Keyboard>();
        }

        private static void RemoveRealDevices()
        {
            for (int i = InputSystem.devices.Count - 1; i >= 0; i--)
            {
                InputDevice device = InputSystem.devices[i];
                if (device == mouse || device == keyboard || !(device is UnityEngine.InputSystem.Pointer || device is Keyboard)) continue;
                if (watched != null) Line($"NOTE: real device {device.name} came back in frame {Time.frameCount} and was removed again");
                InputSystem.RemoveDevice(device);
            }
        }

        private static int Recorded => RecordedFrames;

        private static void StartRecorders()
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var byName = new Dictionary<string, ProfilerRecorderHandle>();
            foreach (ProfilerRecorderHandle h in handles)
                    byName.TryAdd(ProfilerRecorderHandle.GetDescription(h).Name, h);
            breakRows.Clear();
            recorders = new ProfilerRecorder[Wanted.Length];
            for (int i = 0; i < Wanted.Length; i++)
            {
                bool gpu = Wanted[i].name.StartsWith(GpuPrefix);
                if (i == 0 && HasOwnClock) continue;
                // Without the Profiler these exist by name, but nothing is ever written to them.
                bool empty = Wanted[i].name.StartsWith(BreakMarkers.Prefix) && !Debug.isDebugBuild;
                ProfilerRecorderHandle handle = default;
                if (empty || !byName.TryGetValue(gpu ? Wanted[i].name.Substring(GpuPrefix.Length) : Wanted[i].name, out handle))
                {
                    Line("Not available: " + Wanted[i].name);
                    continue;
                }
                recorders[i] = new ProfilerRecorder(handle, FrameCapacity,
                    gpu ? ProfilerRecorderOptions.Default | ProfilerRecorderOptions.GpuRecorder : ProfilerRecorderOptions.Default);
                recorders[i].Start();
            }
            StartClock();
        }

        private static void StopRecorders()
        {
            if (recorders == null) return;
            foreach (ProfilerRecorder r in recorders) r.Dispose();
            recorders = null;
        }

        /// <summary>NaN when this counter does not exist here. Largest values leave it out, and it is written as "not available".</summary>
        private static double Value(int recorder, int row)
        {
            if (recorder == 0) return FrameMilliseconds(row);
            if (!recorders[recorder].Valid) return double.NaN;
            int sample = row + CounterDelay;
            return sample < recorders[recorder].Count ? recorders[recorder].GetSample(sample).Value / Wanted[recorder].divide : 0.0;
        }

        private static IEnumerable<double> Column(int recorder, int from, int to) =>
            Enumerable.Range(from, to - from).Select(row => Value(recorder, row));

        private static void DescribeFrames(int from, int to)
        {
            int[] worst = Enumerable.Range(from, to - from).OrderByDescending(r => Value(0, r)).Take(3).ToArray();
            Line($"   {to - from} frames, {FrameName} average {F(Column(0, from, to).Average())} ms, whole main thread " +
                 $"average {F(Column(1, from, to).Average())} max {F(Column(1, from, to).Max())} ms, " +
                 $"over 33 ms: {FrameName} {Column(0, from, to).Count(v => v > 33)}, main thread {Column(1, from, to).Count(v => v > 33)}");
            foreach (int r in worst)
                Line($"   worst: {FrameName} {F(Value(0, r))} (main {F(Value(1, r))}, GC {F(Value(2, r))}) ms, " +
                     $"allocated {F(Value(3, r))} KB");
        }

        /// <summary>What the caster saw, for when a shot misses.</summary>
        private static string Explain(BaselineCaster caster)
        {
            object Field(string name) => typeof(BaselineCaster).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(caster);
            var state = (BaselineCasterState)Field("state");
            return $"Cursor sent {cursor}, last click seen in frame {clickSeen} with aim {aimSeen}, casts started {castsSeen}, " +
                   $"flux {F(state.Flux.Current)}, casting {state.IsCasting}, flying {((IcicleProjectiles)Field("icicles")).FlyingCount}, " +
                   $"hits {((HitLog)Field("hits")).NextNumber}, frame {Time.frameCount}, focused {Application.isFocused}, " +
                   $"devices: {string.Join(", ", InputSystem.devices.Select(d => d.name + (d.enabled ? "" : " (off)")))}";
        }

        private static Action inGame;

        /// <summary>Does something inside the next game frame, so its time counts in that frame. This script itself runs between frames.</summary>
        private static IEnumerator InGame(Action what)
        {
            inGame = what;
            while (inGame != null) yield return null;
        }

        /// <summary>Follows input as the game receives it, in the game's own input updates.</summary>
        private static void WatchInput()
        {
            if (inGame != null && InputState.currentUpdateType == InputUpdateType.Dynamic)
            {
                Action now = inGame;
                inGame = null;
                now();
            }
            if (watched == null || InputState.currentUpdateType == InputUpdateType.Editor) return;
            if (mouse.leftButton.wasPressedThisFrame)
            {
                clickSeen = Time.frameCount;
                aimSeen = watchedAim.ReadValue<Vector2>();
            }
            // Unity sometimes resets the pretend mouse to (0, 0), seen together with a pause in the Editor. Put it back.
            if (math.distance((float2)mouse.position.ReadValue(), (float2)cursor) > 1f && Time.frameCount > cursorSent + 1)
            {
                Line($"NOTE: the pretend mouse was reset in frame {Time.frameCount} and put back");
                SendMouse();
            }
            if (watched.IsCasting && !wasCasting) castsSeen++;
            wasCasting = watched.IsCasting;
        }

        /// <summary>Time per part of the break, in the frame of the hit and in all frames together.</summary>
        private static void DescribeParts(int from, int to)
        {
            int hit = Enumerable.Range(from, to - from).OrderByDescending(r => Value(0, r)).First();
            for (int r = 0; r < Wanted.Length; r++)
                if (Wanted[r].name.StartsWith(BreakMarkers.Prefix))
                    Line($"      {Wanted[r].name}: {F(Value(r, hit))} ms in the hit frame, {F(Column(r, from, to).Sum())} ms in total");
        }

        private static string Describe(BreakResult b) =>
            $"{b.PieceCount} pieces from {b.BrokenCount} chunks ({b.ChunksNow} in tower), {F(b.Milliseconds)} ms over " +
            $"{b.Frames} frames, longest {F(b.LongestFrame)} ms";

        private static void WriteFrames(string name)
        {
            var text = new StringBuilder("frame," + string.Join(",", Wanted.Select(w => w.name)));
            AddOwnColumns(text, -1);
            text.Append('\n');
            for (int row = 0; row < Recorded; row++)
            {
                text.Append(row).Append(',').Append(string.Join(",",
                    Enumerable.Range(0, Wanted.Length).Select(r => double.IsNaN(Value(r, row)) ? "" : F(Value(r, row)))));
                AddOwnColumns(text, row);
                text.Append('\n');
            }
            File.WriteAllText(Path.Combine(OutDir, name + "-frames.csv"), text.ToString());
        }

        /// <summary>Columns only a built game has. Row -1 is the line with the names.</summary>
        static partial void AddOwnColumns(StringBuilder text, int row);

        /// <summary>What comes after a word on the command line, or null.</summary>
        private static string Argument(string name) => Environment.GetCommandLineArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault();

        private static string F(double value) => double.IsNaN(value) ? "not available" : value.ToString("0.00", CultureInfo.InvariantCulture);

        private static void Line(string text) => report.Append(text).Append('\n');
    }
}
