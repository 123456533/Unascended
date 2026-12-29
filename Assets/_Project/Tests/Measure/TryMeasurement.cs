using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks that measuring works at all, without measuring (Step 7 slice 7b, tools/measure-breaks.ps1 -Try): which switches
    /// arrived, whether the pretend mouse and keyboard reach the game, and which counters exist. Takes a few seconds.
    /// </summary>
    public static partial class BreakMeasurement
    {
        private static bool OnlyTry => Environment.GetCommandLineArgs().Contains("-measureTry");

        /// <summary>Frames in which something broke, seen from outside, for a game without the Profiler's times per part.</summary>
        private static readonly HashSet<int> breakRows = new HashSet<int>();
        private static bool wasBuilding;
        private static BreakResult lastSeen;

        private static void NoteBreakFrame()
        {
            if (!HasOwnClock) return;   // the Editor knows it from the times per part
            BreakResult now = tower.LastBreak;
            bool changed = now.ChunksNow != lastSeen.ChunksNow || now.Milliseconds != lastSeen.Milliseconds;
            if ((changed || tower.IsBuilding || wasBuilding || hitLog.NextNumber > hitsSeen || tower.Landings.Count > landingsSeen) && Recorded > 0)
                breakRows.Add(Recorded - 1);
            wasBuilding = tower.IsBuilding;
            lastSeen = now;
        }

        private static IEnumerator TrySession()
        {
            Line($"Switches: quick {Quick}, rapid {OnlyRapid}, collapse {OnlyCollapse}, checks {OnlyChecks}, part {Argument("-measurePart") ?? "all"}, " +
                 $"draw {OnlyDraw}, save {OnlySave}, full {FullSave}, pattern {OnlyPattern ?? "none"}");
            Directory.CreateDirectory(SavesDir);
            yield return Session("try", TryEverything);
        }

        private static IEnumerator TryEverything(BaselineCaster caster)
        {
            Line("Scroll wheel: works");
            PrepareSaving(caster, 0);   // its own file, never the player's save
            AimAt(0f, 7.5f);
            yield return Shoot();
            yield return Seconds(1.7f);
            if (tower.LastHitBreak.PieceCount == 0) throw new InvalidOperationException("The shot broke nothing. " + Explain(caster));
            Line("Click: works, the shot broke the wall");

            MethodInfo applyHit = typeof(BaselineCaster).GetMethod("ApplyHit", BindingFlags.Instance | BindingFlags.NonPublic);
            int aim = 0, before = hitLog.NextNumber;
            if (!NextFixedHit(false, ref aim, out RaycastHit hit, out Vector3 direction)) throw new InvalidOperationException("No fixed hit found.");
            yield return InGame(() => applyHit.Invoke(caster, new object[] { hit.collider.GetComponent<ImpactTarget>(), 0.2f, hit.point, direction, null }));
            if (hitLog.NextNumber != before + 1) throw new InvalidOperationException("The fixed hit was not recorded.");
            Line("Fixed hit: works");

            yield return SaveOrLoad(Key.K);
            yield return SaveOrLoad(Key.L);
            LookAtLoadedTower(caster);
            Line("K and L: work");

            before = hitLog.NextNumber;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.B));
            yield return Frames(2);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return Seconds(1f);
            if (hitLog.NextNumber == before) throw new InvalidOperationException("B did nothing.");
            Line("B: works");

            Line($"{Recorded} frames recorded" + (HasOwnClock ? $", something broke in {breakRows.Count} of them" : ""));
            for (int r = 0; r < Wanted.Length; r++)
                if (r == 0 || recorders[r].Valid)
                    Line($"   {Wanted[r].name}: {(r == 0 ? Recorded : recorders[r].Count)} values, {Column(r, 0, Recorded).Count(v => v > 0)} above 0");
            // The clock and Unity's own time of the main thread must tell of the same frames. The first and last rows are incomplete.
            if (HasOwnClock && recorders[1].Valid)
            {
                double apart = Median(Enumerable.Range(1, Recorded - 3).Select(r => Math.Abs(FrameMilliseconds(r) + OwnMilliseconds(r) - Value(1, r))));
                int longest = Enumerable.Range(1, Recorded - 3).OrderByDescending(FrameMilliseconds).First();
                bool same = Math.Abs(FrameMilliseconds(longest) + OwnMilliseconds(longest) - Value(1, longest)) < 1.0;
                Line($"Clock and Main Thread: {F(apart)} ms apart in the middle, same longest frame: {(same ? "yes" : "NO")}");
                if (!same) throw new InvalidOperationException("The clock and Unity's counters do not line up.");
            }
            Line("Measuring works here.");
        }
    }
}
