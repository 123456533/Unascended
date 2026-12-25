using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unascended.Magic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Unascended.Tests
{
    /// <summary>
    /// The part of the measurement for the draw-call plan (slice D1, tools/measure-breaks.ps1 -Draw): draw calls and the time for
    /// drawing on the processor (CPU) and the graphics card (GPU), at three set moments: untouched, after the base cut
    /// (key B) and after 50 quick shots. At each moment also without shadows and with other ambient occlusion, to see what those
    /// cost. The settings are changed for this run only, never in the project's files. With -Full three runs, middle values.
    /// </summary>
    public static partial class BreakMeasurement
    {
        private static bool OnlyDraw => Environment.GetCommandLineArgs().Contains("-measureDraw");
        private static int DrawRuns => FullSave ? 3 : 1;

        // Preparing the scene's drawing on the main thread, sending the draw calls from a second thread, and drawing on the graphics card.
        // The GPU time is that of the camera only. Unity's "GPU Frame Time" now and then reports the Editor's own windows instead.
        private const string DrawMainName = "Inl_UniversalRenderTotal", DrawThreadName = "DrawBuffersBatchMode",
            DrawGpuName = GpuPrefix + "UniversalRenderPipeline.RenderSingleCameraInternal: Main Camera";

        private const string AsIs = "as it is", NoShadows = "no shadows", NoOcclusion = "no ambient occlusion", DepthOcclusion = "occlusion from depth only";
        private static readonly string[] DrawColumns =
            { "fps", "draw calls", "SetPass calls", "CPU preparing", "CPU sending", "GPU", "standing chunks", "fallen chunks", "bodies", "merged bodies", "mesh memory MB" };

        private static readonly List<(string what, double[] values)> drawRows = new List<(string, double[])>();

        private static IEnumerator DrawSessions()
        {
            drawRows.Clear();
            for (int run = 1; run <= DrawRuns; run++)
            {
                bool pictures = run == 1;
                yield return Session("draw-b" + run, _ => DrawBaseCut(pictures));
                yield return Session("draw-shots" + run, caster => DrawShots(caster, pictures));
            }

            Line($"\n=== Table ({DrawRuns} runs, middle value; times in ms per frame)");
            Line("moment | " + string.Join(" | ", DrawColumns));
            foreach (var same in drawRows.GroupBy(r => r.what))
                Line(same.Key + " | " + string.Join(" | ", Enumerable.Range(0, DrawColumns.Length).Select(c => F(Middle(same.Select(r => r.values[c]))))));
            if (DrawRuns == 1) yield break;
            Line("\n=== Lowest to highest of the runs");
            foreach (var same in drawRows.GroupBy(r => r.what))
                Line(same.Key + " | " + string.Join(" | ", Enumerable.Range(0, DrawColumns.Length)
                    .Select(c => $"{F(same.Min(r => r.values[c]))} to {F(same.Max(r => r.values[c]))}")));
        }

        private static IEnumerator DrawBaseCut(bool pictures)
        {
            yield return DrawMoment("untouched", pictures);
            yield return Collapse(0);
            yield return DrawMoment("after B", pictures);
        }

        private static IEnumerator DrawShots(BaselineCaster caster, bool pictures)
        {
            yield return Rapid(15, 0);
            yield return Rapid(35, 15);
            yield return DrawMoment("after 50 quick shots", pictures);
        }

        private static IEnumerator DrawMoment(string moment, bool picture)
        {
            if (picture)
            {
                string folder = Path.Combine(OutDir, "pictures");
                Directory.CreateDirectory(folder);
                ScreenCapture.CaptureScreenshot(Path.Combine(folder, moment.Replace(' ', '-') + ".png"));
                yield return Frames(5);
            }

            Line($"{tower.MergesSoFar} merges so far, the slowest {F(Column(Index(MergeName), 0, Recorded).Max())} ms");
            yield return MeasureDrawing($"{moment}, {AsIs}");

            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>().Where(l => l.shadows != LightShadows.None).ToArray();
            LightShadows[] before = lights.Select(l => l.shadows).ToArray();
            foreach (Light l in lights) l.shadows = LightShadows.None;
            yield return MeasureDrawing($"{moment}, {NoShadows}");
            for (int i = 0; i < lights.Length; i++) lights[i].shadows = before[i];

            // A setting on top of the project's own, for as long as this object exists.
            var over = new GameObject("Measuring: other ambient occlusion").AddComponent<Volume>();
            over.isGlobal = true;
            over.priority = 1000f;
            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var occlusion = profile.Add<ScreenSpaceAmbientOcclusionVolumeOverride>(true);
            over.sharedProfile = profile;
            occlusion.intensity = 0f;
            yield return MeasureDrawing($"{moment}, {NoOcclusion}");
            occlusion.intensity = 0.4f;   // the project's value; this and the depth source are what counts here, not the exact look
            occlusion.quality = ScreenSpaceAmbientOcclusionQuality.Custom;
            occlusion.depthSource = ScreenSpaceAmbientOcclusionDepthSource.Depth;
            yield return MeasureDrawing($"{moment}, {DepthOcclusion}");
            UnityEngine.Object.Destroy(over.gameObject);
            UnityEngine.Object.Destroy(profile);
            yield return Frames(5);
        }

        /// <summary>One second of drawing. The first frames after a change are left out: the GPU times come a few frames late.</summary>
        private static IEnumerator MeasureDrawing(string what)
        {
            yield return Seconds(0.25f);
            Mark start = Now();
            yield return Seconds(1f);
            int to = Recorded;
            double fps = (Time.frameCount - start.Frame) / (Time.realtimeSinceStartup - start.Time);
            // A frame without a GPU time is recorded as 0.
            double Typical(string name) => Middle(Column(Index(name), start.Row, to).Where(v => v > 0));
            double calls = Middle(Enumerable.Range(start.Row, to - start.Row)
                .Select(row => Value(Index("SRP Batcher Draw Calls Count"), row) + Value(Index("Standard Draw Calls Count"), row)));
            var values = new[]
            {
                fps, calls, Typical("SetPass Calls Count"), Typical(DrawMainName), Typical(DrawThreadName), Typical(DrawGpuName),
                tower.Live.Count, tower.Fallen.Count, tower.Bodies.Count, tower.MergedNow, Typical("Mesh Memory"),
            };
            drawRows.Add((what, values));
            Line($"{what} | {string.Join(" | ", values.Select(F))}");
        }

        /// <summary>The middle one when sorted, or 0 when there is none.</summary>
        private static double Middle(IEnumerable<double> values)
        {
            double[] sorted = values.OrderBy(v => v).ToArray();
            return sorted.Length > 0 ? sorted[sorted.Length / 2] : 0.0;
        }
    }
}
