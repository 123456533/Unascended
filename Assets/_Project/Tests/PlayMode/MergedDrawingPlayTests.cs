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
    /// Fallen bodies drawn as one mesh (draw-call slice D3) in the real scene with the game running: in every frame of a
    /// collapse, with shots at the falling and the landed top and with landings that split it, each chunk is drawn exactly once. Then a save
    /// and a load. How it looks is checked by eye in Play mode.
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
            Rigidbody top = Heaviest();
            top.linearVelocity = top.angularVelocity = Vector3.zero;
            top.position = top.transform.position = new Vector3(11f, 40f, 11f);
            Physics.SyncTransforms();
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
            Debug.Log($"{frames} frames, {tower.MergesSoFar} merges, {hitsOnMerged} hits and {landingsOnMerged} landings on merged bodies, " +
                      $"{tower.Landings.Count} landings, {tower.Landings.Count(l => l.Parts > 1)} of them with large cracks, " +
                      $"{tower.Dissolved.Chunks} chunks removed, {tower.Bodies.Count} bodies");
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
    }
}
