#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Text;
using Unity.Burst;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Stopwatch = System.Diagnostics.Stopwatch;

// No scene uses this assembly, so Unity would leave it out of the build or never start it.
[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Unascended.Tests
{
    /// <summary>
    /// The parts of the measurement that only work in a built game (Step 7 slice 7b). They are in a build only if tools/build-game.ps1
    /// made it (UNASCENDED_MEASURE), and do nothing unless the game is started with -measure.
    /// A normal build has no Profiler, so a frame is timed with a clock: from the start of one frame to the start of the next,
    /// with everything in it, waiting for the graphics card too. Only this measuring code's own time is taken off.
    /// </summary>
    public static partial class BreakMeasurement
    {
        private const int FrameCapacity = 100000;
        private const string FrameName = "Whole frame";

        private static readonly long[] frameTicks = new long[FrameCapacity], ownTicks = new long[FrameCapacity];
        private static int frameRows;
        private static long frameStart, ownInFrame;
        private static bool entered, ended;

        private static bool HasOwnClock => true;

        /// <summary>Unity's counters give a frame's numbers one frame later than the clock (seen by comparing with "Main Thread").</summary>
        private static int CounterDelay => 1;

        private static int RecordedFrames => frameRows;

        /// <summary>Runs in every start of a build that has this code. Without -measure it ends here.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartIfAsked()
        {
            if (!Environment.GetCommandLineArgs().Contains("-measure")) return;
            Application.runInBackground = true;
            Application.logMessageReceived += NoteErrors;
            Begin();
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            var first = new PlayerLoopSystem { type = typeof(BreakMeasurement), updateDelegate = BetweenFrames };
            loop.subSystemList = new[] { first }.Concat(loop.subSystemList).ToArray();
            PlayerLoop.SetPlayerLoop(loop);
        }

        /// <summary>The first thing in every frame, so the frame before is complete.</summary>
        private static void BetweenFrames()
        {
            if (ended) return;
            long now = Stopwatch.GetTimestamp();
            if (recorders != null)
            {
                if (frameRows == FrameCapacity)
                {
                    Line("FAILED: more frames than can be recorded.");
                    Finish(1);
                    return;
                }
                frameTicks[frameRows] = now - frameStart;
                ownTicks[frameRows] = ownInFrame;
                frameRows++;
            }
            frameStart = now;
            Step(true);
            ownInFrame = Stopwatch.GetTimestamp() - now;
        }

        private static void StartClock() => frameRows = 0;

        private static double OwnMilliseconds(int row) => Milliseconds(ownTicks[row]);

        private static double FrameMilliseconds(int row) => row < frameRows ? Milliseconds(frameTicks[row] - ownTicks[row]) : 0.0;

        private static double Milliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        static partial void AddOwnColumns(StringBuilder text, int row) => text.Append(row < 0
            ? ",With measuring code,Measuring code"
            : $",{F(Milliseconds(frameTicks[row]))},{F(OwnMilliseconds(row))}");

        private static void NoteErrors(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) Line("GAME ERROR: " + message);
        }

        private static void Quit(int code)
        {
            ended = true;
            Application.Quit(code);
        }

        /// <summary>The first time the scene is there already, as for a player. After that it is loaded again.</summary>
        private static IEnumerator EnterGame()
        {
            while (!SplashScreen.isFinished) yield return null;
            if (entered) SceneManager.LoadScene(0);
            entered = true;
            yield return Frames(2);
        }

        private static IEnumerator LeaveGame()
        {
            yield break;
        }

        private static void PrepareView()
        {
            Line($"Built game, Unity {Application.unityVersion}, development build: {(Debug.isDebugBuild ? "yes" : "no")}, " +
                 $"Burst: {(BurstCompiler.IsEnabled ? "on" : "off")}");
            Line($"{SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}, {Screen.fullScreenMode}, " +
                 $"screen {Screen.currentResolution.width} x {Screen.currentResolution.height}");
            Line("Started with: " + string.Join(" ", Environment.GetCommandLineArgs().Skip(1)));
        }
    }
}
#endif
