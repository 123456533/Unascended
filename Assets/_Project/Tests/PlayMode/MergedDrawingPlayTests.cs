using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Unascended.Tests
{
    /// <summary>
    /// Fallen bodies drawn as one mesh (draw-call slice D3) and what stands as one mesh per section (slice D4), in the real scene with the
    /// game running: in every frame of a collapse, with shots at the falling and the landed top and with landings that split it, each
    /// chunk is drawn exactly once. Then a save and a load. The same with quick shots at a tower that keeps standing.
    /// How it looks is checked by eye in Play mode.
    /// </summary>
    public class MergedDrawingPlayTests
    {
        [UnityTest, Timeout(180000)]
        public IEnumerator EveryChunkIsDrawnOnceInEveryFrameOfACollapse()
        {
            yield return SceneManager.LoadSceneAsync("BaselineTest");
            yield return null;
            var spawner = Object.FindAnyObjectByType<TowerSpawner>();
            var caster = Object.FindAnyObjectByType<BaselineCaster>();
            DestructibleStructure tower = spawner.Structure;
            var spell = Resources.FindObjectsOfTypeAll<IcicleSpellData>().First();
            var log = new HitLog(1u);
            var compared = new HashSet<Mesh>();
            int frames = 0, hitsOnMerged = 0, landingsOnMerged = 0;

            void Hit(Collider at, Vector3 point, Vector3 way)
            {
                int before = tower.MergedNow;
                Assert.IsTrue(DestructibleStructure.ApplyHit(log, at.GetComponent<ImpactTarget>(), 1f, 4, point, way, out _, out _,
                    spell.MassForPower(1f), spell.FlightSpeed, spell.EvaporationForPower(1f)));
                if (tower.MergedNow < before) hitsOnMerged++;
                DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, "right after a hit");
            }
            Rigidbody Heaviest() => tower.Bodies.OrderByDescending(b => b.mass).First();
            // Runs after the tower's own Update, so it sees what this frame draws.
            IEnumerator Watch(float seconds)
            {
                for (float t = 0f; t < seconds; t += Time.deltaTime)
                {
                    int merged = tower.MergedNow, landings = tower.Landings.Count;
                    yield return null;
                    if (tower.Landings.Count > landings && tower.MergedNow < merged) landingsOnMerged++;
                    DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, $"frame {++frames}");
                }
            }

            var cut = new BaseCut(Resources.FindObjectsOfTypeAll<BaselineCasterData>().First());
            cut.Start(tower);
            while (cut.IsRunning || tower.IsBuilding)
            {
                if (cut.TryNextShot(Time.deltaTime, out RaycastHit wall, out Vector3 way)) Hit(wall.collider, wall.point, way);
                yield return null;
                DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, $"cutting, frame {++frames}");
            }

            // Left alone the top sometimes settles softly on the rubble, so drop it from high up beside it.
            void Lift(Rigidbody body)
            {
                body.linearVelocity = body.angularVelocity = Vector3.zero;
                body.position = body.transform.position = new Vector3(11f, 40f, 11f);
                Physics.SyncTransforms();
            }
            Lift(Heaviest());
            yield return Watch(0.8f);
            Assert.Greater(tower.MergedNow, 0, "Merged while it falls");
            Collider part = Heaviest().GetComponentInChildren<Collider>();
            Hit(part, part.bounds.center, Vector3.forward);
            yield return Watch(6f);   // it lands
            for (int shot = 0; shot < 3; shot++)
            {
                part = Heaviest().GetComponentInChildren<Collider>();
                Hit(part, part.bounds.center, Vector3.forward);
                yield return Watch(0.8f);
            }
            // Which body lands how hard is chance. So drop the heaviest again until both kinds of landing were seen.
            bool Split() => tower.Landings.Any(l => l.Parts > 1);
            int drops = 1;
            for (; drops < 6 && (landingsOnMerged == 0 || !Split()); drops++)
            {
                for (float t = 0f; t < 15f && (tower.IsBuilding || Heaviest().transform.Find("Merged drawing") == null); t += Time.deltaTime) yield return Watch(0.001f);   // one frame
                Lift(Heaviest());
                yield return Watch(5f);
            }
            Debug.Log($"{frames} frames, {tower.MergesSoFar} merges, {hitsOnMerged} hits and {landingsOnMerged} landings on merged bodies, " +
                      $"{tower.Landings.Count} landings, {tower.Landings.Count(l => l.Parts > 1)} of them with large cracks, " +
                      $"{tower.Dissolved.Chunks} chunks removed, {tower.Bodies.Count} bodies, dropped {drops} times");
            Assert.Greater(hitsOnMerged, 1);
            Assert.Greater(landingsOnMerged, 0, "A landing broke a merged body");
            Assert.IsTrue(tower.Landings.Any(l => l.Parts > 1), "A landing split the top");

            // Once it is quiet, every body is one draw call.
            int Several() => tower.Bodies.Count(b => b.GetComponentsInChildren<ImpactTarget>().Length > 1);
            for (float t = 0f; t < 15f && (tower.IsBuilding || tower.MergedNow < Several()); t += Time.deltaTime) yield return null;
            Assert.AreEqual(Several(), tower.MergedNow);
            Assert.Greater(tower.MergedNow, 0);
            DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, "at rest");

            string path = Path.Combine(Application.temporaryCachePath, "MergedDrawingPlayTests", "test.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            caster.SavePath = path;
            try
            {
                caster.SaveTower();
                caster.FinishSaving();
                caster.LoadTower();
                yield return null;
                yield return null;
                Assert.AreNotSame(tower, spawner.Structure, "Loaded");
                Assert.AreEqual(0, DrawnChecks.AssertEachChunkDrawnOnce(spawner.Structure, compared, "after loading"));
                Assert.AreEqual(0, Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name == "Merged drawing"), "No merged mesh left behind");
            }
            finally
            {
                foreach (string file in new[] { path, HitFile.PathFor(path), SaveFile.BackupPathFor(path) }) File.Delete(file);
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator EveryStandingChunkIsDrawnOnceInEveryFrameOfQuickShotsAndAfterLoading()
        {
            yield return SceneManager.LoadSceneAsync("BaselineTest");
            yield return null;
            var spawner = Object.FindAnyObjectByType<TowerSpawner>();
            var caster = Object.FindAnyObjectByType<BaselineCaster>();
            DestructibleStructure tower = spawner.Structure;
            var spell = Resources.FindObjectsOfTypeAll<IcicleSpellData>().First();
            var log = new HitLog(5u);
            var compared = new HashSet<Mesh>();
            int frames = 0, duringBreaks = 0, switched = 0;

            IEnumerator Watch(float seconds)
            {
                for (float t = 0f; t < seconds; t += Time.deltaTime)
                {
                    yield return null;
                    if (tower.IsBuilding) duringBreaks++;
                    DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, $"frame {++frames}");
                }
            }
            IEnumerator UntilMerged()
            {
                for (float t = 0f; t < 15f && (tower.IsBuilding || tower.SectionsMergedNow < 10); t += Time.deltaTime) yield return Watch(0.001f);   // one frame
                yield return Watch(0.1f);
                Assert.AreEqual(10, tower.SectionsMergedNow, "All 20 m of it");
            }

            yield return UntilMerged();
            Assert.AreEqual(10, tower.SectionMergesSoFar, "Once each, one per frame");
            for (int shot = 0; shot < 10; shot++)   // tier 3: more or stronger ones bring the tower down
            {
                Quaternion around = Quaternion.Euler(0f, 75f * shot, 0f);
                Vector3 from = around * new Vector3(10f, 0f, 0f) + (5f + 1f * shot) * Vector3.up, way = around * Vector3.left;
                tower.FinishBuilding();   // the search needs it
                if (!tower.RaycastStanding(from, way, 100f, out RaycastHit wall)) continue;
                int before = tower.SectionsMergedNow;
                Assert.IsTrue(DestructibleStructure.ApplyHit(log, wall.collider.GetComponent<ImpactTarget>(), 0.75f, 3, wall.point, way, out _, out _,
                    spell.MassForPower(0.75f), spell.FlightSpeed, spell.EvaporationForPower(0.75f)));
                if (tower.SectionsMergedNow < before) switched++;
                if (tower.IsBuilding) duringBreaks++;
                DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, $"right after shot {shot}");
                yield return Watch(shot % 3 == 0 ? 0.8f : 0.2f);
            }
            yield return UntilMerged();
            Debug.Log($"{frames} frames, {duringBreaks} checks during a break, {switched} shots switched sections back, {tower.SectionMergesSoFar} section merges, " +
                      $"{tower.Live.Count} standing chunks");
            Assert.Greater(switched, 5);
            Assert.Greater(duringBreaks, 5, "Breaks that were still being built were seen");
            Assert.Greater(tower.SectionMergesSoFar, 15);
            Assert.Greater(tower.Live.Count, 180);

            string path = Path.Combine(Application.temporaryCachePath, "MergedDrawingPlayTests", "standing.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            caster.SavePath = path;
            try
            {
                int standing = tower.Live.Count;
                caster.SaveTower();
                caster.FinishSaving();
                caster.LoadTower();
                tower = spawner.Structure;
                DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, "right after loading");
                Assert.AreEqual(0, tower.SectionsMergedNow);
                yield return null;
                yield return UntilMerged();
                Assert.AreEqual(standing, tower.Live.Count);
                Assert.AreEqual(10, Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name == "Merged section"), "None of the old tower left behind");
            }
            finally
            {
                foreach (string file in new[] { path, HitFile.PathFor(path), SaveFile.BackupPathFor(path) }) File.Delete(file);
            }
        }
    }
}
