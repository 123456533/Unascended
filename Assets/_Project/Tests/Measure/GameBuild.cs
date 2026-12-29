#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Makes the Windows build for the final measurements (Step 7 slice 7b). Called by tools/build-game.ps1, which says where to with
    /// -buildOutput. A normal build, not a development build. The measuring code is included for this build only: the switch
    /// is given here and never stored in the project's settings.
    /// </summary>
    public static class GameBuild
    {
        public const string MeasureSwitch = "UNASCENDED_MEASURE";

        public static void Build()
        {
            string output = Environment.GetCommandLineArgs().SkipWhile(a => a != "-buildOutput").Skip(1).FirstOrDefault();
            if (string.IsNullOrEmpty(output))
            {
                Debug.LogError("GameBuild: no -buildOutput given.");
                EditorApplication.Exit(1);
                return;
            }
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
                extraScriptingDefines = new[] { MeasureSwitch },
            });
            BuildSummary s = report.summary;
            Debug.Log($"GameBuild: {s.result}, {s.totalErrors} errors, {s.totalWarnings} warnings, {s.totalTime.TotalSeconds:0} s");
            EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
#endif
