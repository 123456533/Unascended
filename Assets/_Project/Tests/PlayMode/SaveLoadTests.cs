using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Unascended.Tests
{
    /// <summary>
    /// Saves the tower to a real file and loads it into a freshly started scene, like stopping Play and starting it again (Step 6
    /// slices 6a to 6d). Uses its own files, never the player's save.
    /// </summary>
    public class SaveLoadTests
    {
        private string path;
        private BaselineCaster caster;
        private TowerSpawner spawner;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            path = Path.Combine(Application.temporaryCachePath, "SaveLoadTests", "test.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            TearDown();
            yield return StartScene();
        }

        [TearDown]
        public void TearDown()
        {
            File.Delete(path);
            File.Delete(HitFile.PathFor(path));
            File.Delete(SaveFile.BackupPathFor(path));
        }

        private IEnumerator StartScene()
        {
            yield return SceneManager.LoadSceneAsync("BaselineTest");
            yield return null;
            caster = Object.FindAnyObjectByType<BaselineCaster>();
            spawner = Object.FindAnyObjectByType<TowerSpawner>();
            Assert.AreEqual(SaveFile.DefaultPath, caster.SavePath);
            Assert.IsTrue(caster.UseHitFile, "On in the Editor");
            caster.SavePath = path;
        }

        private (string name, Vector3 at, int vertices, Vector3 size)[] Objects() =>
            Enumerable.Range(0, spawner.Structure.Live.Count).Select(i =>
            {
                GameObject go = spawner.Structure.ObjectFor(spawner.Structure.Live[i].Id);
                Assert.IsTrue(go.GetComponent<MeshCollider>().convex);
                Assert.AreEqual(spawner.Structure.Live[i].Id, go.GetComponent<ImpactTarget>().SlabId);
                Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(mesh.subMeshCount, go.GetComponent<MeshRenderer>().sharedMaterials.Length, go.name);
                return (go.name, go.transform.position, mesh.vertexCount, go.GetComponent<MeshCollider>().bounds.size);
            }).ToArray();

        private void AssertSameObjects((string name, Vector3 at, int vertices, Vector3 size)[] before)
        {
            var now = Objects();
            Assert.AreEqual(before.Length, now.Length);
            for (int i = 0; i < now.Length; i++)
            {
                Assert.AreEqual(before[i].name, now[i].name);
                Assert.AreEqual(before[i].vertices, now[i].vertices, now[i].name);
                Assert.Less(Vector3.Distance(before[i].at, now[i].at), 1e-4f, now[i].name);
                Assert.Less(Vector3.Distance(before[i].size, now[i].size), 1e-3f, now[i].name);
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TheUntouchedTowerComesBackInAFreshScene()
        {
            var before = Objects();
            float3[] corners = spawner.Structure.Live.Shapes.Corners.AsArray().ToArray();
            Save();
            Assert.IsTrue(File.Exists(path));
            yield return StartScene();
            caster.LoadTower();
            yield return null;   // Unity removes the old objects at the end of the frame

            Assert.AreEqual(180, spawner.Structure.Live.Count);
            Assert.AreEqual(180, spawner.SlabCount);
            CollectionAssert.AreEqual(corners, spawner.Structure.Live.Shapes.Corners.AsArray().ToArray());
            AssertSameObjects(before);
            Assert.AreEqual(180, spawner.TowerRoot.childCount);
            Assert.AreEqual(1, Object.FindObjectsByType<DestructibleStructure>().Length);
            Assert.AreEqual(1, Object.FindObjectsByType<ImpactTarget>().Count(t => t.IsFloor));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator LoadingClearsDebrisAndTheTowerCanBeBrokenAgain()
        {
            Shoot();
            var before = Objects();
            Assert.Greater(spawner.Structure.CountDebris().Bodies, 5);
            Save();
            Shoot();
            caster.LoadTower();
            yield return null;

            Assert.AreEqual(0, spawner.Structure.CountDebris().Bodies);
            Assert.AreEqual(0, spawner.Structure.Fallen.Count);
            Assert.AreEqual(0, Object.FindObjectsByType<Rigidbody>().Length, "No body is left in the scene");
            AssertSameObjects(before);

            Shoot();
            Assert.Greater(spawner.Structure.CountDebris().Bodies, 5, "It breaks like any tower");
            yield return null;
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator WithoutASaveTheTowerStays()
        {
            DestructibleStructure tower = spawner.Structure;
            LogAssert.Expect(LogType.Warning, $"No save to load. Press K first.\n{path}");
            caster.LoadTower();
            yield return null;
            Assert.AreSame(tower, spawner.Structure);
            Assert.AreEqual(180, tower.Live.Count);
        }

        /// <summary>Every kind of bad save: one warning, and the broken tower, its debris and its hit list stay as they are.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator ABadSaveChangesNothing()
        {
            Save();
            Hit(RayFrom(new Vector3(10f, 9f, 0.25f)), 4);
            Save();
            string good = File.ReadAllText(path), backup = SaveFile.BackupPathFor(path), older = File.ReadAllText(backup);
            StructureSnapshot other = spawner.TakeSnapshot(caster.Hits);
            other.structure = "OtherTower";
            StructureSnapshot newer = spawner.TakeSnapshot(caster.Hits);
            newer.version++;
            StructureSnapshot nonsense = spawner.TakeSnapshot(caster.Hits);
            nonsense.chunks[5].loops[0] = 99;
            Hit(RayFrom(new Vector3(10f, 14f, 0.25f)), 4);
            yield return null;

            DestructibleStructure tower = spawner.Structure;
            HitLog hits = caster.Hits;
            string standing = spawner.TakeSnapshot(hits).ToJson();
            int bodies = tower.CountDebris().Bodies;
            Assert.Greater(bodies, 5);

            var warnings = new List<string>();
            void Listen(string message, string stack, LogType type)
            {
                if (type != LogType.Log) warnings.Add(message);
            }
            Application.logMessageReceived += Listen;
            try
            {
                foreach ((string name, string file, string warning) in new[]
                {
                    ("missing", null, "No save to load. A backup exists"),
                    ("cut in half", good.Substring(0, good.Length / 2), "The save is damaged. Nothing was loaded. A backup exists"),
                    ("altered", good.Replace("\"nextHit\":1", "\"nextHit\":2"), "The save is damaged. Nothing was loaded. A backup exists"),
                    ("empty", "", "The save is damaged. Nothing was loaded. A backup exists"),
                    ("nonsense", nonsense.ToJson(), "The save is damaged. Nothing was loaded. A backup exists"),
                    ("other tower", other.ToJson(), "The save is of another tower. Nothing was loaded."),
                    ("newer game", newer.ToJson(), "The save is from a newer version of the game. Nothing was loaded."),
                })
                {
                    Assert.AreNotEqual(good, file, name);
                    if (file == null) File.Delete(path);
                    else File.WriteAllText(path, file);
                    warnings.Clear();
                    caster.LoadTower();
                    yield return null;
                    Assert.AreEqual(1, warnings.Count, $"{name}: {string.Join("\n", warnings)}");
                    StringAssert.StartsWith(warning, warnings[0], name);
                    StringAssert.Contains(path, warnings[0], name);
                    Assert.AreEqual(name != "other tower" && name != "newer game", warnings[0].Contains(backup), "Says where the backup is");
                    Assert.AreSame(tower, spawner.Structure, name);
                    Assert.AreSame(hits, caster.Hits, name);
                    Assert.AreEqual(standing, spawner.TakeSnapshot(hits).ToJson(), name);
                    Assert.AreEqual(bodies, tower.CountDebris().Bodies, name);
                    Assert.AreEqual(older, File.ReadAllText(backup), name);
                }

                // The backup under the save's name, as the message says.
                File.Copy(backup, path, true);
                caster.UseHitFile = false;
                warnings.Clear();
                caster.LoadTower();
                yield return null;
                Assert.AreEqual(0, warnings.Count, string.Join("\n", warnings));
                Assert.AreEqual(older, spawner.TakeSnapshot(caster.Hits).ToJson());
                Assert.AreEqual(180, spawner.Structure.Live.Count);
            }
            finally
            {
                Application.logMessageReceived -= Listen;
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator WhenTheSaveCannotBeWrittenItSaysSo()
        {
            Save();
            string before = File.ReadAllText(path);
            Hit(RayFrom(new Vector3(10f, 9f, 0.25f)), 4, finish: false);
            DestructibleStructure tower = spawner.Structure;
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))   // open in another program
            {
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("^Not saved!"));
                caster.SaveTower();   // waits for the break
                caster.LoadTower();   // waits for the save
                for (int frames = 0; tower.IsBuilding; frames++)
                {
                    Assert.Less(frames, 300);
                    yield return null;
                }
                for (int frames = 0; caster.IsSaving; frames++)
                {
                    Assert.Less(frames, 3000);
                    yield return null;
                }
                yield return null;
            }
            Assert.AreEqual(before, File.ReadAllText(path));
            Assert.AreSame(tower, spawner.Structure, "The older save was not loaded instead");
        }

        /// <summary>
        /// Loads one save with its hit file, without it, with a wrong or damaged one and with the setting off. The tower must be
        /// the same to the last character of a new save, and so must the next break. Only the list of old hits differs.
        /// </summary>
        [UnityTest, Timeout(120000)]
        public IEnumerator TheTowerLoadsTheSameWithAndWithoutTheHitFile()
        {
            const int count = 5;
            for (int n = 0; n < count; n++)
            {
                Hit(RayFrom(Quaternion.Euler(0f, 80f * n, 0f) * new Vector3(10f, 0f, 0.25f) + (6f + 2f * n) * Vector3.up), 1 + (n + 2) % 4);
                yield return null;
            }
            Save();
            HitRecord[] records = caster.Hits.Hits.ToArray();
            string saved = File.ReadAllText(path), hitFile = HitFile.PathFor(path), good = File.ReadAllText(hitFile);
            RaycastHit next = RayFrom(new Vector3(10f, 12.7f, 0.25f));
            HitRecord expected = Hit(next, 4);
            float3[] corners = Corners();

            // The same scene and save seed, one hit further on.
            string otherPath = path + ".other.json", other;
            caster.SavePath = otherPath;
            Save();
            other = File.ReadAllText(HitFile.PathFor(otherPath));
            File.Delete(otherPath);
            File.Delete(HitFile.PathFor(otherPath));
            caster.SavePath = path;

            var cases = new (string name, string file, bool on, string warning)[]
            {
                ("with it", good, true, null),
                ("without it", null, true, "there is no hit file"),
                ("of another save", other, true, "belongs to another save"),
                ("damaged", good.Substring(0, good.Length / 2), true, "cannot be read"),
                ("switched off", null, false, null),
            };
            var warnings = new List<string>();
            void Listen(string message, string stack, LogType type)
            {
                if (type != LogType.Log) warnings.Add(message);
            }
            Application.logMessageReceived += Listen;
            try
            {
                foreach ((string name, string file, bool on, string warning) in cases)
                {
                    if (file == null) File.Delete(hitFile);
                    else File.WriteAllText(hitFile, file);
                    caster.UseHitFile = on;
                    warnings.Clear();
                    caster.LoadTower();
                    yield return null;
                    Assert.AreEqual(warning == null ? 0 : 1, warnings.Count, $"Warnings, {name}: {string.Join("\n", warnings)}");
                    if (warning != null) StringAssert.Contains(warning, warnings[0]);
                    Assert.AreEqual(saved, spawner.TakeSnapshot(caster.Hits).ToJson(), $"The tower, {name}");
                    CollectionAssert.AreEqual(file == good ? records.Select(r => (r.Number, r.Seed, r.LocalPosition)) : Array.Empty<(int, uint, float3)>(),
                        caster.Hits.Hits.Select(r => (r.Number, r.Seed, r.LocalPosition)), $"The hit list, {name}");
                    HitRecord record = Hit(HitAgain(next), 4);
                    Assert.AreEqual((expected.Number, expected.Seed), (record.Number, record.Seed), name);
                    CollectionAssert.AreEqual(corners, Corners(), $"The next break, {name}");
                }
            }
            finally
            {
                Application.logMessageReceived -= Listen;
            }

            Save();
            Assert.IsFalse(File.Exists(hitFile), "Switched off, so not written either");
        }

        /// <summary>The same shot at the tower that stands now, at exactly the same spot.</summary>
        private RaycastHit HitAgain(RaycastHit before)
        {
            RaycastHit again = RayFrom(new Vector3(10f, before.point.y, 0.25f));
            Assert.Less(Vector3.Distance(again.point, before.point), 1e-4f);
            again.point = before.point;
            return again;
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator SavingWaitsForTheBreakAndLoadingForTheSave()
        {
            Hit(RayFrom(new Vector3(10f, 9f, 0.25f)), 4, finish: false);
            Assert.IsTrue(spawner.Structure.IsBuilding);
            float3[] corners = Corners();
            DestructibleStructure before = spawner.Structure;
            caster.SaveTower();
            caster.LoadTower();
            Assert.IsFalse(File.Exists(path), "Not while the break is being built");
            Assert.AreSame(before, spawner.Structure);
            int frames = 0;
            for (; caster.IsSaving; frames++)
            {
                Assert.Less(frames, 3000);
                yield return null;
            }
            Debug.Log($"Saved after {frames} frames");
            yield return null;
            Assert.AreNotSame(before, spawner.Structure, "Then it loaded");
            CollectionAssert.AreEqual(corners, Corners());
            Assert.AreEqual(0, Object.FindObjectsByType<Rigidbody>().Length);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator AfterARestartHitsGoOnTheSameAndTheTopStillFalls()
        {
            int[] tiers = { 4, 1, 2, 3, 1, 2, 1, 3 };
            for (int n = 0; n < tiers.Length; n++)
            {
                Hit(RayFrom(Quaternion.Euler(0f, 100f * n, 0f) * new Vector3(10f, 0f, 0.25f) + (7f + 1.5f * n) * Vector3.up), tiers[n]);
                yield return null;
            }
            Save();
            string saved = File.ReadAllText(path), savedHits = File.ReadAllText(HitFile.PathFor(path));
            var before = Objects();
            RaycastHit next = RayFrom(new Vector3(10f, 12.7f, 0.25f));
            int chunk = next.collider.GetComponent<ImpactTarget>().SlabId;
            HitRecord expected = Hit(next, 4);
            float3[] corners = Corners();

            yield return StartScene();
            Assert.AreEqual(0, caster.Hits.NextNumber);
            caster.LoadTower();
            yield return null;
            AssertSameObjects(before);
            Assert.AreEqual(8, caster.Hits.NextNumber);
            Assert.AreEqual(8, caster.Hits.Hits.Count, "From the hit file");
            Save();
            Assert.AreEqual(saved, File.ReadAllText(path), "Saved again");
            Assert.AreEqual(savedHits, File.ReadAllText(HitFile.PathFor(path)), "The hit records again");

            // The same hit again, at exactly the same spot. A new shot meets the new colliders there too.
            RaycastHit again = RayFrom(new Vector3(10f, 12.7f, 0.25f));
            Assert.AreEqual(chunk, again.collider.GetComponent<ImpactTarget>().SlabId);
            Debug.Log($"The same shot lands {Vector3.Distance(again.point, next.point) * 1e6f:0.000} micrometres away");
            Assert.Less(Vector3.Distance(again.point, next.point), 1e-4f);
            again.point = next.point;
            HitRecord record = Hit(again, 4);
            Assert.AreEqual((expected.Number, expected.Seed), (record.Number, record.Seed));
            CollectionAssert.AreEqual(corners, Corners());

            // Cut the base, as key B does: the top must come off and come down.
            var cut = new BaseCut(Resources.FindObjectsOfTypeAll<BaselineCasterData>().First());
            cut.Start(spawner.Structure);
            int standing = spawner.Structure.Live.Count, largest = 0;
            for (int frame = 0; cut.IsRunning; frame++)
            {
                Assert.Less(frame, 5000);
                yield return null;
                if (!cut.TryNextShot(Time.deltaTime, out RaycastHit at, out Vector3 way)) continue;
                Hit(at, 4, way, false);
                largest = math.max(largest, spawner.Structure.LastBreak.LargestFall);
                cut.Report(spawner.Structure.LastBreak);
            }
            Assert.Greater(largest, standing / 4);
            while (spawner.Structure.IsBuilding) yield return null;
            Rigidbody top = spawner.Structure.Bodies.OrderByDescending(b => b.mass).First();
            float height = top.worldCenterOfMass.y;
            float until = Time.time + 1.5f;
            while (Time.time < until && top != null) yield return null;
            if (top != null) Assert.Less(top.worldCenterOfMass.y, height - 0.5f, "The top came down");

            // Save in the middle of the collapse: the stump comes back, and nothing that fell.
            File.Delete(path);
            corners = Corners();
            caster.SaveTower();
            int frames = 0;
            for (; caster.IsSaving; frames++)
            {
                if (spawner.Structure.IsBuilding) corners = Corners();   // it is saved as it is when the break is built
                Assert.Less(frames, 6000);
                yield return null;
            }
            Debug.Log($"Largest group {largest} of {standing} chunks. Saved in the collapse after {frames} frames, {spawner.Structure.Live.Count} stand");
            caster.LoadTower();
            yield return null;
            CollectionAssert.AreEqual(corners, Corners());
            Assert.AreEqual(0, Object.FindObjectsByType<Rigidbody>().Length);
            Assert.AreEqual(spawner.Structure.Live.Count, spawner.TowerRoot.childCount);
        }

        /// <summary>
        /// Slice 6f: the background thread is held still while the tower breaks, K is pressed twice more and L once. Every save holds
        /// exactly the tower of its own K, as if it had been written at once, and L gets the last one.
        /// </summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator TheTowerCanChangeWhileItIsBeingSaved()
        {
            string At(float height)
            {
                Hit(RayFrom(new Vector3(10f, height, 0.25f)), 4);
                return spawner.TakeSnapshot(caster.Hits).ToJson();
            }
            using var go = new ManualResetEventSlim();
            caster.Saver.BeforeWriting = () => go.Wait(30000);
            try
            {
                string first = At(9f);
                caster.SaveTower();
                yield return null;
                string second = At(14f);
                caster.SaveTower();   // never written: a newer one replaces it before its turn
                yield return null;
                string third = At(5f);
                caster.SaveTower();
                caster.LoadTower();
                string later = At(12f);
                DestructibleStructure tower = spawner.Structure;
                for (int i = 0; i < 20; i++) yield return null;
                Assert.IsTrue(caster.IsSaving);
                Assert.IsFalse(File.Exists(path), "Nothing is written yet, and the game goes on");
                Assert.AreSame(tower, spawner.Structure, "L waits");
                Assert.AreEqual(4, new[] { first, second, third, later }.Distinct().Count());

                go.Set();
                for (int frames = 0; caster.IsSaving; frames++)
                {
                    Assert.Less(frames, 6000);
                    yield return null;
                }
                yield return null;
                Assert.AreEqual(third, File.ReadAllText(path));
                Assert.AreEqual(first, File.ReadAllText(SaveFile.BackupPathFor(path)));
                Assert.AreNotSame(tower, spawner.Structure, "Then it loaded");
                Assert.AreEqual(third, spawner.TakeSnapshot(caster.Hits).ToJson());
                Assert.AreEqual(3, caster.Hits.Hits.Count, "The hit file holds the hits up to K, not the one after it");
            }
            finally
            {
                go.Set();
            }
        }

        /// <summary>Slice 6f: stopping the game right after K does not lose the save.</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator ClosingTheSceneFinishesTheSave()
        {
            Shoot();
            string expected = spawner.TakeSnapshot(caster.Hits).ToJson();
            caster.Saver.BeforeWriting = () => Thread.Sleep(200);
            caster.SaveTower();
            Object.DestroyImmediate(caster.gameObject);
            Assert.AreEqual(expected, File.ReadAllText(path));
            yield return null;
        }

        /// <summary>Key K, and wait until the file is written.</summary>
        private void Save()
        {
            caster.SaveTower();
            caster.FinishSaving();
        }

        private float3[] Corners() => spawner.Structure.Live.Shapes.Corners.AsArray().ToArray();

        /// <summary>A level shot at the tower's middle line from outside.</summary>
        private RaycastHit RayFrom(Vector3 from)
        {
            Vector3 way = new Vector3(-from.x, 0f, -from.z).normalized;
            Assert.IsTrue(spawner.Structure.RaycastStanding(from, way, 100f, out RaycastHit hit), $"Shot from {from}");
            return hit;
        }

        private HitRecord Hit(RaycastHit at, int tier, Vector3? way = null, bool finish = true)
        {
            Assert.IsTrue(DestructibleStructure.ApplyHit(caster.Hits, at.collider.GetComponent<ImpactTarget>(), 0.25f * tier, tier,
                at.point, way ?? Vector3.left, out HitRecord record, out _));
            if (finish) spawner.Structure.FinishBuilding();
            return record;
        }

        private void Shoot()
        {
            DestructibleStructure tower = spawner.Structure;
            Assert.IsTrue(tower.RaycastStanding(new Vector3(10f, 9f, 0.25f), Vector3.left, 100f, out RaycastHit hit));
            Assert.IsTrue(DestructibleStructure.ApplyHit(new HitLog(1u), hit.collider.GetComponent<ImpactTarget>(), 1f, 4, hit.point,
                Vector3.left, out _, out _));
            tower.FinishBuilding();
        }
    }
}
