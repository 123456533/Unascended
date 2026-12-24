using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks how chunks fall in the real tower (Step 4 slice 4a2): which bodies are made, their weight and push, and
    /// that cutting the base takes the top off. Runs Unity's physics step by step, without Play mode.
    /// How it looks is checked by eye in Play mode.
    /// </summary>
    public class FallingTests
    {
        private const string Data = "Assets/_Project/Data/";
        private static readonly Vector3 Front = new Vector3(10f, 9f, 0.25f);
        private const float Step = 0.02f;   // as in the project's Time settings

        private GameObject host;
        private TowerSpawner spawner;
        private DestructibleStructure tower;
        private HitLog log;
        private SimulationMode oldMode;

        [SetUp]
        public void SetUp()
        {
            oldMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            host = new GameObject("FallingTests tower");
            spawner = host.AddComponent<TowerSpawner>();
            var so = new SerializedObject(spawner);
            so.FindProperty("tower").objectReferenceValue = Load<TowerData>("Towers/BaselineTower");
            so.FindProperty("fracture").objectReferenceValue = Load<FractureData>("Fracture/BaselineFracture");
            so.FindProperty("budgets").objectReferenceValue = Load<DestructionBudgets>("Budgets/BaselineBudgets");
            foreach ((string field, string file) in new[]
                { ("slabMaterial", "StoneExterior"), ("interiorMaterial", "StoneInterior"), ("floorMaterial", "FloorPlaceholder") })
                so.FindProperty(field).objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/Art/Materials/{file}.mat");
            so.ApplyModifiedPropertiesWithoutUndo();
            Respawn(12345u);
        }

        private static T Load<T>(string file) where T : Object => AssetDatabase.LoadAssetAtPath<T>(Data + file + ".asset");

        private void Respawn(uint save)
        {
            spawner.Spawn();
            tower = spawner.Structure;
            log = new HitLog(save);
        }

        [TearDown]
        public void TearDown()
        {
            spawner.Clear();
            Object.DestroyImmediate(host);
            Physics.simulationMode = oldMode;
            // Otherwise Unity writes the project's physics settings file again, though nothing in it changed.
            EditorUtility.ClearDirty(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset")[0]);
        }

        private BreakResult Hit(Vector3 from, Vector3 direction, int tier)
        {
            Transform t = host.transform;
            direction = t.TransformDirection(direction);
            Assert.IsTrue(tower.RaycastStanding(t.TransformPoint(from), direction, 100f, out RaycastHit hit));
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, tier, hit.point,
                direction, out _, out BreakResult result));
            return result;
        }

        private static ImpactTarget[] ChunksIn(Rigidbody body) => body.GetComponentsInChildren<ImpactTarget>();

        [Test]
        public void WhatFallsBecomesBodiesWithTheRightWeightAndPush()
        {
            // Turned, so a push in the wrong coordinates shows.
            host.transform.SetPositionAndRotation(new Vector3(5f, 1f, -3f), Quaternion.Euler(0f, 30f, 0f));
            Physics.SyncTransforms();
            BreakResult result = Hit(Front, Vector3.left, 4);
            Assert.AreEqual(0, tower.Bodies.Count, "Not before every piece has its object");
            var volume = new Dictionary<int, double>();
            var loose = new HashSet<int>();
            for (int i = 0; i < tower.Live.Fallen.Length; i++)
            {
                volume.Add(tower.Live.Fallen[i].Id, tower.Live.FallenVolume(i));
                if (tower.Live.Fallen[i].Loose) loose.Add(tower.Live.Fallen[i].Id);
            }
            Assert.AreEqual(result.FallenCount, volume.Count);
            Assert.Greater(loose.Count, 10);

            tower.FinishBuilding();
            Assert.AreEqual(0, tower.Live.Fallen.Length);
            Vector3 shot = host.transform.TransformDirection(Vector3.left);
            int seen = 0;
            foreach (Rigidbody body in tower.Bodies)
            {
                ImpactTarget[] chunks = ChunksIn(body);
                seen += chunks.Length;
                double kilograms = chunks.Sum(c => volume[c.SlabId]) * 2500.0;
                Assert.AreEqual(kilograms, body.mass, kilograms * 1e-4 + 1e-6, body.name);
                bool isLoose = loose.Contains(chunks[0].SlabId);
                Assert.Less(body.mass, 20f * 2500f, "One hit makes no big group, so nothing is kicked");
                Assert.Less(Vector3.Distance(isLoose ? 2f * shot : Vector3.zero, body.linearVelocity), 1e-4f, body.name);
                Assert.IsFalse(body.isKinematic);
                Assert.IsTrue(body.useGravity);
            }
            Assert.AreEqual(result.FallenCount, seen);
            Assert.AreEqual(0, spawner.TowerRoot.GetComponentsInChildren<Rigidbody>().Length, "What stands does not move");
        }

        [Test]
        public void HitsOnFallenPiecesAreRecordedButDoNothing()
        {
            Hit(Front, Vector3.left, 4);
            tower.FinishBuilding();
            for (int i = 0; i < 10; i++) Physics.Simulate(Step);
            int stand = tower.Live.Count, bodies = tower.Bodies.Count, recorded = log.Hits.Count;
            float before = (float)tower.LastBreak.Milliseconds;
            foreach (Rigidbody body in tower.Bodies)
            {
                ImpactTarget chunk = ChunksIn(body)[0];
                Vector3 speed = body.linearVelocity;
                Assert.IsTrue(DestructibleStructure.ApplyHit(log, chunk, 1f, 4, body.worldCenterOfMass, Vector3.left,
                    out HitRecord record, out BreakResult result));
                Assert.AreEqual(chunk.SlabId, record.SlabId);
                Assert.AreEqual(0, result.PieceCount);
                Assert.AreEqual(speed, body.linearVelocity);
            }
            Assert.AreEqual(recorded + bodies, log.Hits.Count);
            Assert.AreEqual(stand, tower.Live.Count);
            Assert.AreEqual(bodies, tower.Bodies.Count);
            Assert.AreEqual(before, (float)tower.LastBreak.Milliseconds, "The readout still shows the real break");
        }

        /// <summary>Cuts the base while physics runs, at a number of frames per second. Returns the heaviest body.</summary>
        private Rigidbody Cut(int fps, out int shots)
        {
            var cut = new BaseCut(Load<BaselineCasterData>("Caster/BaselineCaster"));
            cut.Start(tower);
            shots = 0;
            float physicsTime = 0f;
            for (int frame = 1; cut.IsRunning || tower.IsBuilding; frame++)
            {
                Assert.Less(frame, 100000);
                if (cut.TryNextShot(1f / fps, out RaycastHit hit, out Vector3 direction))
                {
                    shots++;
                    DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), BaseCut.Power, 4, hit.point,
                        direction, out _, out BreakResult result);
                    cut.Report(result);
                }
                tower.ContinueBuilding(Time.frameCount + frame);
                for (physicsTime += 1f / fps; physicsTime >= Step; physicsTime -= Step) Physics.Simulate(Step);
            }
            return tower.Bodies.OrderByDescending(b => b.mass).FirstOrDefault();
        }

        [Test]
        public void CuttingTheBaseTakesTheTopOffAsOnePieceTheSameAtAnyFrameRate([Values(1u, 2u, 3u, 4u)] uint save)
        {
            List<int> Run(int fps, out Rigidbody top, out int shots)
            {
                Respawn(save);
                top = Cut(fps, out shots);
                return Enumerable.Range(0, tower.Live.Count).Select(i => tower.Live[i].Id).ToList();
            }
            List<int> slow = Run(20, out _, out int slowShots);
            List<int> fast = Run(144, out Rigidbody top, out int shots);
            TestContext.WriteLine($"Save {save}: {shots} shots, top {ChunksIn(top).Length} chunks and {top.mass / 1000f:0} t, " +
                                  $"{tower.Bodies.Count} bodies, {tower.Live.Count} chunks stand");
            CollectionAssert.AreEqual(slow, fast, "What still stands");
            Assert.AreEqual(slowShots, shots);
            Assert.AreEqual(shots, log.Hits.Count, "Every shot is a recorded hit");
            Assert.Greater(top.mass, 0.6f * 322f * 2500f, "More than 60% of the tower in one body");
        }

        [Test]
        public void TheTopDropsInsteadOfJammingOnTheRubble([Values(1u, 2u, 3u, 4u)] uint save)
        {
            Respawn(save);
            Rigidbody top = Cut(60, out _);
            int chunks = ChunksIn(top).Length;
            float start = top.worldCenterOfMass.y, seconds = 0f;
            while (start - top.worldCenterOfMass.y < 1f && seconds < 6f)
            {
                Physics.Simulate(Step);
                seconds += Step;
            }
            TestContext.WriteLine($"Save {save}: dropped 1 m after {seconds:0.0} s");
            Assert.Less(seconds, 6f, "Jammed");   // measured: 0.5 to 2.9 s
            Assert.AreEqual(chunks, ChunksIn(top).Length, "Still one piece");
        }
    }
}
