#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>The parts of the measurement that only work in the Unity Editor: Play mode and the Game view.</summary>
    public static partial class BreakMeasurement
    {
        private const string ScenePath = "Assets/Scenes/BaselineTest.unity";
        private const int FrameCapacity = 30000;

        /// <summary>A frame is the game's own part here. The Editor's own windows do not count.</summary>
        private const string FrameName = "PlayerLoop";

        private static bool HasOwnClock => false;
        private static int CounterDelay => 0;
        private static int RecordedFrames => recorders[0].Count;

        /// <summary>Called by tools/measure-breaks.ps1.</summary>
        public static void Run()
        {
            EditorSceneManager.OpenScene(ScenePath);
            Begin();
            EditorApplication.update += EditorStep;
        }

        private static void EditorStep() => Step(EditorApplication.isPlaying);

        private static void Quit(int code)
        {
            EditorApplication.update -= EditorStep;
            EditorApplication.Exit(code);
        }

        private static IEnumerator EnterGame()
        {
            EditorApplication.EnterPlaymode();
            while (!EditorApplication.isPlaying) yield return null;
        }

        private static IEnumerator LeaveGame()
        {
            EditorApplication.ExitPlaymode();
            while (EditorApplication.isPlayingOrWillChangePlaymode) yield return null;
        }

        private static double OwnMilliseconds(int row) => 0.0;

        private static void StartClock()
        {
            if (!recorders[0].Valid) throw new InvalidOperationException("PlayerLoop cannot be recorded.");
        }

        private static double FrameMilliseconds(int row) =>
            recorders[0].Valid && row < recorders[0].Count ? recorders[0].GetSample(row).Value / Wanted[0].divide : 0.0;

        /// <summary>Shows only the Game view, large, with VSync off so the real frame rate shows.</summary>
        private static void PrepareView()
        {
            Type type = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
            EditorWindow view = EditorWindow.GetWindow(type);
            view.Show();
            view.maximized = true;
            PropertyInfo vSync = type.GetProperty("vSyncEnabled",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (vSync != null && vSync.CanWrite) vSync.SetValue(view, false);
            Line("Editor code optimisation: " + UnityEditor.Compilation.CompilationPipeline.codeOptimization);
            Line("Game view VSync: " + (vSync != null ? vSync.GetValue(view) : "unknown"));
        }
    }
}
#endif
