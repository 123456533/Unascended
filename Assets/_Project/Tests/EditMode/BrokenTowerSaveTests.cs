using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Saves the real tower after 50 hits of all strengths and loads it into a second one (Step 6 slice 6b): every chunk,
    /// mark and attachment is the same, nothing is worked out again, and from there on the same hits do the same to both.
    /// Without Play mode, so nothing moves or lands. SaveLoadTests (PlayMode) does it with the real scene and a real file.
    /// </summary>
    public class BrokenTowerSaveTests
    {
        private const int Hits = 50;

        private readonly List<GameObject> hosts = new List<GameObject>();
        private TowerSpawner original, loaded;
        private HitLog log;

        [SetUp]
        public void SetUp()
        {
            original = MakeSpawner(withFracture: true);
            original.Spawn();
            original.Structure.MostBodies = int.MaxValue;   // so all that breaks off can be compared
            log = new HitLog(12345u);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject host in hosts)
            {
                host.GetComponent<TowerSpawner>().Clear();
                Object.DestroyImmediate(host);
            }
            hosts.Clear();
        }

        private TowerSpawner MakeSpawner(bool withFracture)
        {
            var host = new GameObject("BrokenTowerSaveTests tower");
            hosts.Add(host);
            var spawner = host.AddComponent<TowerSpawner>();
            var so = new SerializedObject(spawner);
            void Link(string field, string path)
            {
                var asset = AssetDatabase.LoadMainAssetAtPath("Assets/_Project/" + path);
                Assert.IsNotNull(asset, path);
                so.FindProperty(field).objectReferenceValue = asset;
            }
            Link("tower", "Data/Towers/BaselineTower.asset");
            Link("slabMaterial", "Art/Materials/StoneExterior.mat");
            Link("interiorMaterial", "Art/Materials/StoneInterior.mat");
            Link("floorMaterial", "Art/Materials/FloorPlaceholder.mat");
            if (withFracture) Link("fracture", "Data/Fracture/BaselineFracture.asset");
            Link("budgets", "Data/Budgets/BaselineBudgets.asset");
            so.ApplyModifiedPropertiesWithoutUndo();
            return spawner;
        }

        private static BreakResult Apply(TowerSpawner spawner, HitLog hits, int chunk, int tier, Vector3 point, Vector3 way, out HitRecord record)
        {
            GameObject go = spawner.Structure.ObjectFor(chunk);
            Assert.IsNotNull(go, $"Chunk {chunk} has no object");
            Assert.IsTrue(DestructibleStructure.ApplyHit(hits, go.GetComponent<ImpactTarget>(), 0.25f * tier, tier, point, way, out record,
                out BreakResult result, 100f, 40f, tier % 2 == 0 ? new Evaporation(1f, 0.3f) : default));
            spawner.Structure.FinishBuilding();
            return result;
        }

        // More weak shots than strong ones, so that enough is left to compare.
        private static readonly int[] Tiers = { 1, 2, 1, 3, 2, 1, 4, 1, 2, 1 };

        /// <summary>Shot number n: all strengths, from outside at some chunk that still stands, above the base while there is one.</summary>
        private static bool Aim(TowerSpawner spawner, int n, out RaycastHit hit, out Vector3 way, out int tier)
        {
            tier = Tiers[n % Tiers.Length];
            LiveChunks live = spawner.Structure.Live;
            Vector3[] middles = Enumerable.Range(0, live.Count)
                .Select(i => spawner.Structure.ObjectFor(live[i].Id).GetComponent<Collider>().bounds.center).ToArray();
            Vector3[] high = middles.Where(m => m.y > 5f).ToArray();
            if (high.Length > 0) middles = high;
            Vector3 at = middles[n * 37 % middles.Length];
            way = -new Vector3(at.x, 0f, at.z).normalized;
            return spawner.Structure.RaycastStanding(at - 20f * way, way, 40f, out hit);
        }

        private void BreakTheOriginal()
        {
            int shots = 0;
            for (; log.NextNumber < Hits; shots++)
            {
                Assert.Less(shots, 200, "Too many shots met nothing");
                if (Aim(original, shots, out RaycastHit hit, out Vector3 way, out int tier))
                    Apply(original, log, hit.collider.GetComponent<ImpactTarget>().SlabId, tier, hit.point, way, out _);
            }
            LiveChunks live = original.Structure.Live;
            LiveChunk[] chunks = Enumerable.Range(0, live.Count).Select(i => live[i]).ToArray();
            TestContext.WriteLine($"{shots} shots, {chunks.Length} chunks stand, next number {live.NextId}, " +
                                  $"{chunks.Count(c => c.PartOfWall)} part of wall, {chunks.Count(c => c.Anchored)} on the floor");

            // Or the comparison would say little.
            Assert.IsTrue(chunks.Any(c => c.Level == ChunkLevel.Slab));
            Assert.IsTrue(chunks.Any(c => c.Level > ChunkLevel.Medium));
            Assert.IsTrue(chunks.Any(c => c.PartOfWall));
            Assert.IsTrue(chunks.Any(c => c.Anchored));
            Assert.Greater(original.Structure.Fallen.Count, 0);
        }

        private string Save(TowerSpawner spawner, HitLog hits)
        {
            string json = spawner.TakeSnapshot(hits).ToJson();
            TestContext.WriteLine($"Save: {json.Length / 1024f:0.0} KB, {spawner.Structure.Live.Count} chunks, " +
                                  $"{spawner.Structure.Holds.All.Length} attachments");
            return json;
        }

        /// <summary>
        /// Slice 6f: a save written on another thread is the same to the last byte as one written at once, and so are its backup
        /// and its hit file, although the tower goes on breaking and is thrown away in the middle of it.
        /// </summary>
        [Test]
        public void ABackgroundSaveIsTheSameFileAsADirectOne()
        {
            string folder = Path.Combine(Application.temporaryCachePath, "BackgroundSaveTests");
            string direct = Path.Combine(folder, "direct.json"), background = Path.Combine(folder, "background.json");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            using var go = new ManualResetEventSlim();
            var saver = new BackgroundSave();
            try
            {
                SaveFile.Write(direct, original.TakeSnapshot(log));
                SaveFile.Write(background, original.TakeSnapshot(log));
                byte[] older = File.ReadAllBytes(direct);
                BreakTheOriginal();
                SaveFile.Write(direct, original.TakeSnapshot(log));
                HitFile.Write(direct, log);

                saver.BeforeWriting = () => go.Wait(30000);
                saver.Start(background, original.TakeSnapshot(log), log.Hits.ToArray());
                for (int n = 100, hits = 0; hits < 10; n++)
                {
                    Assert.Less(n, 200);
                    if (!Aim(original, n, out RaycastHit hit, out Vector3 way, out int tier)) continue;
                    Apply(original, log, hit.collider.GetComponent<ImpactTarget>().SlabId, tier, hit.point, way, out _);
                    hits++;
                }
                Assert.AreNotEqual(File.ReadAllText(direct), original.TakeSnapshot(log).ToJson(), "The tower changed meanwhile");
                original.Clear();
                Assert.IsFalse(saver.TryTakeResult(out _));
                CollectionAssert.AreEqual(older, File.ReadAllBytes(background), "Not written yet");
                Assert.Throws<System.InvalidOperationException>(() => saver.Start(background, null, null), "One at a time");

                go.Set();
                saver.Wait();
                Assert.IsTrue(saver.TryTakeResult(out BackgroundSaveResult result));
                Assert.IsFalse(saver.IsRunning);
                Assert.IsNull(result.Error);
                Assert.IsNull(result.HitFileError);
                Assert.AreEqual(new FileInfo(direct).Length, result.Bytes);
                CollectionAssert.AreEqual(File.ReadAllBytes(direct), File.ReadAllBytes(background));
                CollectionAssert.AreEqual(File.ReadAllBytes(SaveFile.BackupPathFor(direct)), File.ReadAllBytes(SaveFile.BackupPathFor(background)));
                CollectionAssert.AreEqual(File.ReadAllBytes(HitFile.PathFor(direct)), File.ReadAllBytes(HitFile.PathFor(background)));
            }
            finally
            {
                go.Set();
                saver.Wait();
                Directory.Delete(folder, true);
            }
        }

        private static void AssertSameStanding(TowerSpawner expected, TowerSpawner actual)
        {
            StructureSnapshotTests.AssertSame(expected.Structure.Live, actual.Structure.Live);
            StructureSnapshotTests.AssertSame(expected.Structure.Holds, actual.Structure.Holds);
        }

        [Test]
        public void AfterFiftyHitsEverythingComesBackWithoutFractureDataOrHitRecords()
        {
            BreakTheOriginal();
            string json = Save(original, log);

            // Only the text goes over: no hit list, and without fracture data nothing can be broken.
            loaded = MakeSpawner(withFracture: false);
            StructureSnapshot snapshot = StructureSnapshot.FromJson(json);
            loaded.Load(snapshot);

            AssertSameStanding(original, loaded);
            Assert.AreEqual(12345u, snapshot.saveSeed);
            Assert.AreEqual(Hits, snapshot.nextHit);
            Assert.AreEqual(0, loaded.Structure.Fallen.Count, "Debris is never restored");
            Assert.AreEqual(0, loaded.Structure.CountDebris().Bodies);
            Assert.AreEqual(0, loaded.Structure.LastBreak.PieceCount, "Nothing was broken");
            Assert.IsFalse(loaded.Structure.IsBuilding);
            Assert.AreEqual(loaded.Structure.Live.Count, loaded.TowerRoot.childCount, "One object for each chunk");

            // The file agrees with the shapes.
            using (var fresh = new Attachments(0.05f))
            {
                fresh.Update(loaded.Structure.Live);
                StructureSnapshotTests.AssertSame(fresh, loaded.Structure.Holds);
            }

            // Saving and loading again changes nothing.
            string second = Save(loaded, new HitLog(snapshot.saveSeed, snapshot.nextHit));
            Assert.AreEqual(json, second);
            loaded.Load(StructureSnapshot.FromJson(second));
            AssertSameStanding(original, loaded);
        }

        [Test]
        public void TheSameNextHitsDoTheSameToTheOriginalAndTheLoadedTower()
        {
            BreakTheOriginal();
            StructureSnapshot snapshot = StructureSnapshot.FromJson(Save(original, log));
            loaded = MakeSpawner(withFracture: true);
            loaded.Load(snapshot);
            loaded.Structure.MostBodies = int.MaxValue;
            var loadedLog = new HitLog(snapshot.saveSeed, snapshot.nextHit);

            for (int n = 0; n < 6; n++)
                if (Aim(original, 100 + 3 * n, out RaycastHit hit, out Vector3 way, out int tier)) HitBoth(hit, way, tier, loadedLog);
            Assert.Greater(log.NextNumber, Hits + 2);

            // Then the base cut, like key B. The top of both must come off at the same shot.
            var cut = new BaseCut(AssetDatabase.LoadAssetAtPath<BaselineCasterData>("Assets/_Project/Data/Caster/BaselineCaster.asset"));
            cut.Start(original.Structure);
            int largest = 0, before = loaded.Structure.Live.Count;
            while (cut.TryNextShot(10f, out RaycastHit hit, out Vector3 way))
            {
                BreakResult result = HitBoth(hit, way, 4, loadedLog);
                largest = math.max(largest, result.LargestFall);
                cut.Report(result);
            }
            TestContext.WriteLine($"Base cut: {before} chunks before, {loaded.Structure.Live.Count} after, biggest group {largest}");
            Assert.Greater(largest, before / 4, "The top fell as one group");

            // A stump comes back too.
            string stump = Save(original, log);
            Assert.AreEqual(stump, Save(loaded, loadedLog));
            loaded.Load(StructureSnapshot.FromJson(stump));
            AssertSameStanding(original, loaded);
        }

        /// <summary>The same hit on both, checking the record, the numbers and every piece, fallen ones too.</summary>
        private BreakResult HitBoth(RaycastHit hit, Vector3 way, int tier, HitLog loadedLog)
        {
            int chunk = hit.collider.GetComponent<ImpactTarget>().SlabId;
            BreakResult a = Apply(original, log, chunk, tier, hit.point, way, out HitRecord first);
            BreakResult b = Apply(loaded, loadedLog, chunk, tier, hit.point, way, out HitRecord second);
            Assert.AreEqual((first.Number, first.Seed, first.SlabId, first.LocalPosition),
                (second.Number, second.Seed, second.SlabId, second.LocalPosition));
            Assert.AreEqual((a.PieceCount, a.BrokenCount, a.ChunksNow, a.FallenCount, a.LargestFall, a.EvaporatedCount, a.TooSmallCount),
                (b.PieceCount, b.BrokenCount, b.ChunksNow, b.FallenCount, b.LargestFall, b.EvaporatedCount, b.TooSmallCount));
            AssertSameStanding(original, loaded);

            LiveChunks mine = original.Structure.Fallen, theirs = loaded.Structure.Fallen;
            for (int i = 0; i < theirs.Count; i++)
            {
                int j = mine.IndexOf(theirs[i].Id);
                Assert.GreaterOrEqual(j, 0, $"Fallen chunk {theirs[i].Id}");
                CollectionAssert.AreEqual(Corners(mine, j), Corners(theirs, i), $"Fallen chunk {theirs[i].Id}");
            }
            return a;
        }

        private static float3[] Corners(LiveChunks list, int index)
        {
            ConvexPiece piece = list.Shapes.Pieces[index];
            return list.Shapes.Corners.AsArray().GetSubArray(piece.CornerStart, piece.CornerCount).ToArray();
        }

        [Test]
        public void DroppingOldHitsChangesNothingInTheSave()
        {
            BreakTheOriginal();
            string all = Save(original, log);
            original.Spawn();
            original.Structure.MostBodies = int.MaxValue;
            log = new HitLog(12345u, 0, 10);
            BreakTheOriginal();
            Assert.AreEqual(10, log.Hits.Count);
            Assert.AreEqual(all, Save(original, log));
        }

        /// <summary>
        /// The determinism test of docs/design/baseline-test.md, apart from saving: only the hit records go over, through their
        /// file, to a tower nobody has touched. Loading never does this.
        /// </summary>
        [Test]
        public void ReplayingTheHitFileOnAFreshTowerGivesTheSameStandingChunks()
        {
            BreakTheOriginal();
            // Hits on what fell use up numbers and seeds too, so they must be in the file. The biggest ones really break.
            LiveChunks fallen = original.Structure.Fallen;
            int[] big = Enumerable.Range(0, fallen.Count).OrderByDescending(i => fallen.SizeOf(i)).Take(3).Select(i => fallen[i].Id).ToArray();
            int broke = 0;
            foreach (int id in big)
            {
                if (original.Structure.ObjectFor(id) == null) continue;   // an earlier one of these broke it too
                Vector3 middle = original.Structure.ObjectFor(id).GetComponent<Collider>().bounds.center;
                if (Apply(original, log, id, 4, middle, Vector3.forward, out _).PieceCount > 0) broke++;
            }
            Assert.Greater(broke, 0, "Something that fell was broken");
            int beforeCut = log.NextNumber;
            Assert.Greater(original.Structure.Live.Count, 100, "Enough stands to compare");
            string before = Save(original, log);
            var cut = new BaseCut(AssetDatabase.LoadAssetAtPath<BaselineCasterData>("Assets/_Project/Data/Caster/BaselineCaster.asset"));
            cut.Start(original.Structure);
            while (cut.TryNextShot(10f, out RaycastHit hit, out Vector3 way))
                cut.Report(Apply(original, log, hit.collider.GetComponent<ImpactTarget>().SlabId, 4, hit.point, way, out _));
            Assert.Greater(log.NextNumber, beforeCut);
            string after = Save(original, log);

            string path = Path.Combine(Application.temporaryCachePath, "BrokenTowerSaveTests.json");
            HitRecord[] records;
            try
            {
                File.Delete(path);   // or it would become a backup
                SaveFile.Write(path, original.TakeSnapshot(log));
                HitFile.Write(path, log);
                Assert.IsTrue(HitFile.TryRead(path, log.NextNumber, out records, out string problem), problem);
                TestContext.WriteLine($"{records.Length} hits, {new FileInfo(HitFile.PathFor(path)).Length / 1024f:0.0} KB, " +
                                      $"{original.Structure.Live.Count} chunks stand");
            }
            finally
            {
                File.Delete(path);
                File.Delete(HitFile.PathFor(path));
            }

            TowerSpawner fresh = MakeSpawner(withFracture: true);
            fresh.Spawn();
            fresh.Structure.MostBodies = int.MaxValue;
            Assert.AreEqual(180, fresh.Structure.Live.Count);
            Assert.AreEqual(log.NextNumber, records.Length);
            foreach (HitRecord r in records)
            {
                fresh.Structure.TryBreak(r.SlabId, r.LocalPosition, r.Tier, r.Seed, out _, r.Evaporation);
                fresh.Structure.FinishBuilding();
                if (r.Number == beforeCut - 1) Assert.AreEqual(before, Save(fresh, new HitLog(12345u, beforeCut)), "Before the cut");
            }
            Assert.AreEqual(after, Save(fresh, new HitLog(12345u, records.Length)), "After the cut");
        }

        /// <summary>A real save from when version 1 was fixed, in the real tower: it stands complete, saves the same again and can be broken.</summary>
        [Test]
        public void TheVersion1SampleBecomesATowerThatCanBeBroken()
        {
            StructureSnapshot snapshot = StructureSnapshot.FromJson(File.ReadAllText(SaveUpgradeTests.SampleFolder + "/save-v1.json"));
            loaded = MakeSpawner(withFracture: true);
            loaded.Load(snapshot);
            Assert.AreEqual(snapshot.chunks.Length, loaded.TowerRoot.childCount);
            var hits = new HitLog(snapshot.saveSeed, snapshot.nextHit);
            Assert.AreEqual(snapshot.ToJson(), Save(loaded, hits));
            Assert.IsTrue(Aim(loaded, 6, out RaycastHit hit, out Vector3 way, out _));
            BreakResult result = Apply(loaded, hits, hit.collider.GetComponent<ImpactTarget>().SlabId, 4, hit.point, way, out _);
            Assert.Greater(result.PieceCount, 10);
        }

        [Test]
        public void ATowerOfWhichNothingStandsComesBackEmpty()
        {
            for (int n = 0; original.Structure.Live.Count > 0; n++)
            {
                Assert.Less(n, 400);
                LiveChunks live = original.Structure.Live;
                int chunk = live[0].Id;
                Bounds bounds = original.Structure.ObjectFor(chunk).GetComponent<Collider>().bounds;
                BreakResult result = Apply(original, log, chunk, 4, bounds.center, Vector3.forward, out _);
                if (result.PieceCount > 0) continue;
                // Too small to break: take it away.
                live.Remove(new Unity.Collections.NativeArray<int>(new[] { chunk }, Unity.Collections.Allocator.Temp));
            }
            string json = Save(original, log);
            loaded = MakeSpawner(withFracture: true);
            StructureSnapshot snapshot = StructureSnapshot.FromJson(json);
            loaded.Load(snapshot);
            AssertSameStanding(original, loaded);
            Assert.AreEqual(0, loaded.Structure.Live.Count);
            Assert.AreEqual(0, loaded.SlabCount);
            Assert.AreEqual(0, loaded.TowerRoot.childCount);
            Assert.IsNotNull(loaded.Floor);
            Assert.AreEqual(json, Save(loaded, new HitLog(snapshot.saveSeed, snapshot.nextHit)));

            var cut = new BaseCut(AssetDatabase.LoadAssetAtPath<BaselineCasterData>("Assets/_Project/Data/Caster/BaselineCaster.asset"));
            cut.Start(loaded.Structure);
            Assert.IsFalse(cut.TryNextShot(10f, out _, out _), "Nothing to cut");
            Assert.IsFalse(cut.IsRunning);
        }
    }
}
