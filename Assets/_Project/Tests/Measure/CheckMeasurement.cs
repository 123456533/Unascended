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
    /// The part of the measurement for load-bearing failure (slice L4, tools/measure-breaks.ps1 -Checks): frame rate, longest frame
    /// and the time of the load check and the balance check, for an untouched tower, single shots, the base cut (key B),
    /// a cut from one side, and saving and loading (K and L).
    /// </summary>
    public static partial class BreakMeasurement
    {
        private static bool OnlyChecks => Environment.GetCommandLineArgs().Contains("-measureChecks");

        /// <summary>One part only (-Checks -Part b), or everything.</summary>
        private static bool Wants(string part)
        {
            string only = Environment.GetCommandLineArgs().SkipWhile(a => a != "-measurePart").Skip(1).FirstOrDefault();
            return only == null || only == part;
        }

        private static readonly List<string> checkTable = new List<string>();

        private struct Mark
        {
            public int Row, Frame;
            public float Time;
        }

        private static Mark Now() => new Mark { Row = Recorded, Frame = Time.frameCount, Time = Time.realtimeSinceStartup };

        private static IEnumerator CheckSessions()
        {
            Directory.CreateDirectory(SavesDir);
            checkTable.Clear();
            if (Wants("shots")) yield return Session("shots", CheckShots);
            if (Wants("b")) yield return Session("collapse-b", _ => CheckBaseCut());
            if (Wants("side")) yield return Session("collapse-side", CheckSideCut);
            if (Wants("keys")) yield return Session("keys", CheckSaveKeys);
            if (Wants("worn")) yield return Session("worn", CheckWornTower);
            Line("\n=== Table (times in ms; frames are the game's own part; checks: most in one frame)");
            Line("what | average fps | longest frame | longest break frame | frames over 33 | load check | balance check | pillar cracks | standing chunks");
            foreach (string row in checkTable) Line(row);
        }

        private static IEnumerator CheckShots(BaselineCaster caster)
        {
            Mark start = Now();
            yield return Seconds(2f);
            AddCheckRow("untouched tower", start);
            float[] heights = { 2.5f, 7.5f, 12.5f, 17.5f, 10f };
            for (int i = 0; i < heights.Length; i++)
            {
                Mark shot = Now();
                AimAt(0f, heights[i]);
                yield return Shoot();
                yield return Seconds(1.7f);
                AddCheckRow($"shot {i + 1}, height {heights[i]}", shot);
            }
        }

        private static IEnumerator CheckBaseCut()
        {
            Mark start = Now();
            yield return Collapse(0);
            AddCheckRow("B (base cut)", start);
        }

        /// <summary>The same shots as TipOverPlayTests: tier 3, from the middle of one side outward, until it tips.</summary>
        private static IEnumerator CheckSideCut(BaselineCaster caster)
        {
            MethodInfo applyHit = typeof(BaselineCaster).GetMethod("ApplyHit", BindingFlags.Instance | BindingFlags.NonPublic);
            Mark start = Now();
            BreakResult last = default;
            for (int shot = 0; last.TippedCount == 0; shot++)
            {
                if (shot >= 20) throw new InvalidOperationException("The tower did not tip.");
                while (tower.IsBuilding) yield return null;
                Vector3 outward = Quaternion.Euler(0f, 18f * ((shot % 10 + 1) / 2) * (shot % 2 == 0 ? 1f : -1f), 0f) * Vector3.right;
                Vector3 from = 20f * outward + (shot < 10 ? 1f : 0.4f) * Vector3.up;
                if (!tower.RaycastStanding(from, -outward, 18.5f, out RaycastHit hit)) continue;
                var arguments = new object[] { hit.collider.GetComponent<ImpactTarget>(), 0.75f, hit.point, -outward, null };
                bool recorded = false;
                yield return InGame(() => recorded = (bool)applyHit.Invoke(caster, arguments));
                if (!recorded) throw new InvalidOperationException("A hit was not recorded.");
                yield return Seconds(0.5f);
                while (tower.IsBuilding) yield return null;
                last = tower.LastHitBreak;
            }
            Line($"tipped after {hitLog.NextNumber} hits: {last.TippedCount} parts, {last.GaveWayCount} overloaded, {last.Pillars.Spots} spots cracked");
            yield return Seconds(CollapseSeconds);
            DescribeCollapse(start.Row, Recorded);
            AddCheckRow("cut from one side", start);
        }

        /// <summary>
        /// The fixed tier 1 hits of the save measurement (-Save -Pattern tier1), until the worn-down tower falls. It has several times
        /// as many chunks as a new one by then.
        /// </summary>
        private static IEnumerator CheckWornTower(BaselineCaster caster)
        {
            MethodInfo applyHit = typeof(BaselineCaster).GetMethod("ApplyHit", BindingFlags.Instance | BindingFlags.NonPublic);
            Mark start = Now(), last = start;
            int aim = 0, hits = 0, before = 0;
            while (tower.LastHitBreak.LargestFall < 100)
            {
                if (!NextFixedHit(false, ref aim, out RaycastHit hit, out Vector3 direction)) throw new InvalidOperationException("The tower did not fall.");
                last = Now();
                before = tower.Live.Count;
                yield return InGame(() => applyHit.Invoke(caster, new object[] { hit.collider.GetComponent<ImpactTarget>(), 0.2f, hit.point, direction, null }));
                hits++;
                while (tower.IsBuilding) yield return null;
            }
            yield return Frames(3);
            AddCheckRow($"{hits} weak hits, until it falls", start);
            AddCheckRow($"only the last hit, {before} chunks before", last);
        }

        /// <summary>K and L three times each on a damaged tower, then one more shot at the loaded tower.</summary>
        private static IEnumerator CheckSaveKeys(BaselineCaster caster)
        {
            PrepareSaving(caster, 1);
            foreach (float height in new[] { 7.5f, 12.5f, 17.5f })
            {
                AimAt(0f, height);
                yield return Shoot();
                yield return Seconds(1.7f);
            }
            foreach (Key key in new[] { Key.K, Key.L })
            {
                Mark start = Now();
                for (int i = 0; i < 3; i++)
                {
                    yield return SaveOrLoad(key);
                    if (key == Key.L) LookAtLoadedTower(caster);
                    yield return Seconds(0.5f);
                }
                AddCheckRow($"{key}, 3 times", start);
            }
            Mark after = Now();
            AimAt(0f, 2.5f);
            yield return Shoot();
            yield return Seconds(1.7f);
            AddCheckRow("shot after L", after);
        }

        /// <summary>Loading makes a new tower and a new list of hits.</summary>
        private static void LookAtLoadedTower(BaselineCaster caster)
        {
            tower = UnityEngine.Object.FindAnyObjectByType<TowerSpawner>().Structure;
            hitLog = caster.Hits;
            hitsSeen = hitLog.NextNumber;
            landingsSeen = 0;
        }

        private static void AddCheckRow(string what, Mark from)
        {
            int to = Recorded;
            float seconds = Time.realtimeSinceStartup - from.Time;
            double Most(string name) => MostInAFrame(name, from.Row, to);
            int reach = Index("Break.1 Reach"), letGo = Index("Break.10 LetGo"), objects = Index("Break.8 Objects");
            double[] broken = Enumerable.Range(from.Row, to - from.Row)
                .Where(row => breakRows.Contains(row) || Value(reach, row) > 0 || Value(letGo, row) > 0 || Value(objects, row) > 0).Select(row => Value(0, row)).ToArray();
            string text = $"{what} | {F((Time.frameCount - from.Frame) / seconds)} | {F(Most(FrameName))} | " +
                          $"{(broken.Length > 0 ? F(broken.Max()) : "no break")} | {Column(0, from.Row, to).Count(v => v > 33)} | " +
                          $"{F(Most(LoadName))} | {F(Most(BalanceName))} | {F(Most(PillarsName))} | {tower.Live.Count}";
            checkTable.Add(text);
            Line(text);
            DescribeCollapse(from.Row, to);
        }

        private static int Index(string name) => Array.FindIndex(Wanted, w => w.name == name);

        private static double MostInAFrame(string name, int from, int to) =>
            to > from ? Column(Index(name), from, to).Max() : 0.0;
    }
}
