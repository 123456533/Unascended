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
    public partial class FallingTests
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

        private static readonly IcicleSpellData Icicle = Load<IcicleSpellData>("Spells/Icicle");

        /// <summary>A hit with the force of an icicle of this power. Without power it breaks but shoves nothing.</summary>
        private BreakResult Hit(Vector3 from, Vector3 direction, int tier, float power = -1f)
        {
            Transform t = host.transform;
            direction = t.TransformDirection(direction);
            Assert.IsTrue(tower.RaycastStanding(t.TransformPoint(from), direction, 100f, out RaycastHit hit));
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, tier, hit.point,
                direction, out _, out BreakResult result, power < 0f ? 0f : Icicle.MassForPower(power), Icicle.FlightSpeed));
            return result;
        }

        /// <summary>One physics step, as in the game.</summary>
        private void StepPhysics()
        {
            tower.TendLoosePieces(Step);
            Physics.Simulate(Step);
        }

        private static ImpactTarget[] ChunksIn(Rigidbody body) => body.GetComponentsInChildren<ImpactTarget>();

        [Test]
        public void WhatFallsBecomesBodiesWithTheRightWeightAndShove()
        {
            // Turned, so a push in the wrong coordinates shows.
            host.transform.SetPositionAndRotation(new Vector3(5f, 1f, -3f), Quaternion.Euler(0f, 30f, 0f));
            Physics.SyncTransforms();
            BreakResult result = Hit(Front, Vector3.left, 4, 1f);
            Vector3 hitPoint = host.transform.TransformPoint(new Vector3(3f, Front.y, Front.z));
            Assert.AreEqual(0, tower.Bodies.Count, "Not before every piece has its object");
            var volume = new Dictionary<int, double>();
            var loose = new HashSet<int>();
            for (int i = 0; i < tower.Fallen.Count; i++)
            {
                volume.Add(tower.Fallen[i].Id, tower.Fallen.VolumeOf(i));
                if (tower.Fallen[i].Loose) loose.Add(tower.Fallen[i].Id);
            }
            Assert.AreEqual(result.FallenCount, volume.Count);
            Assert.Greater(loose.Count, 10);

            tower.FinishBuilding();
            AssertBodiesMatchTheList();
            Vector3 shot = host.transform.TransformDirection(Vector3.left);
            int seen = 0;
            double momentum = 0.0;
            var speeds = new List<(float distance, float speed)>();
            foreach (Rigidbody body in tower.Bodies)
            {
                ImpactTarget[] chunks = ChunksIn(body);
                seen += chunks.Length;
                double kilograms = chunks.Sum(c => volume[c.SlabId]) * 2500.0;
                Assert.AreEqual(kilograms, body.mass, kilograms * 1e-4 + 1e-6, body.name);
                bool isLoose = loose.Contains(chunks[0].SlabId);
                float along = Vector3.Dot(body.linearVelocity, shot), away = Vector3.Distance(body.worldCenterOfMass, hitPoint);
                Assert.Less(Vector3.Distance(along * shot, body.linearVelocity), 1e-3f, "Straight along the shot or straight back");
                if (isLoose && away < 2.49f) speeds.Add((away, math.abs(along)));
                if (!isLoose || away > 2.51f) Assert.AreEqual(0f, along, 1e-4f, "Only loose pieces within reach");
                Assert.AreEqual(isLoose ? 0.05f : 0.6f, body.GetComponentInChildren<Collider>().sharedMaterial != null
                    ? body.GetComponentInChildren<Collider>().sharedMaterial.dynamicFriction : 0.6f, 1e-6f);
                momentum += body.mass * math.abs(along);
                Assert.IsFalse(body.isKinematic);
                Assert.IsTrue(body.useGravity);
            }
            speeds.Sort();
            TestContext.WriteLine($"Icicle {Icicle.MassForPower(1f):0} kg: {speeds.Count} pieces, {speeds[0].speed:0.0} m/s nearest, {speeds.Last().speed:0.0} m/s furthest");
            for (int i = 1; i < speeds.Count; i++) Assert.LessOrEqual(speeds[i].speed, speeds[i - 1].speed + 1e-3f, "Nearer is faster");
            Assert.LessOrEqual(speeds[0].speed, 6.001f, "Not faster than the limit");
            double icicle = Icicle.MassForPower(1f) * 40.0;
            Assert.Greater(momentum, icicle * 0.1);
            Assert.Less(momentum, icicle * 0.9, "The wall absorbs a part");
            Assert.AreEqual(result.FallenCount, seen);
            Assert.AreEqual(0, spawner.TowerRoot.GetComponentsInChildren<Rigidbody>().Length, "What stands does not move");
        }

        [Test]
        public void AShoveGoesBackWhenSomethingSolidIsBehind()
        {
            Hit(Front, Vector3.left, 4);
            tower.FinishBuilding();
            Rigidbody piece = tower.Bodies.First(b => ChunksIn(b).Length == 1 && b.GetComponent<Collider>().sharedMaterial != null);
            // Tier 0 is too weak to break it.
            void Shove(Vector3 direction) => DestructibleStructure.ApplyHit(log, ChunksIn(piece)[0], 0f, 0, piece.worldCenterOfMass,
                direction, out _, out _, Icicle.MassForPower(0.2f), Icicle.FlightSpeed);

            // Just above the floor, far from everything else.
            piece.position = piece.transform.position = new Vector3(15f, 0.5f, 15f);
            Physics.SyncTransforms();
            Shove(Vector3.down);
            Assert.Greater(piece.linearVelocity.y, 0.01f, "The floor is behind it, so it goes back up");
            Assert.AreEqual(0f, piece.linearVelocity.x, 1e-4f);
            piece.linearVelocity = Vector3.zero;
            Shove(Vector3.right);
            Assert.Greater(piece.linearVelocity.x, 0.01f, "Nothing behind it");
            piece.linearVelocity = Vector3.zero;
            piece.position = piece.transform.position = new Vector3(15f, 5f, 15f);
            Physics.SyncTransforms();
            Shove(Vector3.down);
            Assert.Less(piece.linearVelocity.y, -0.01f, "The floor is too far away to stop it");
        }

        [Test]
        public void LoosePiecesGripAgainAMomentAfterTheyGotAway()
        {
            Hit(Front, Vector3.left, 4);
            tower.FinishBuilding();
            Rigidbody[] loose = tower.Bodies.Where(b => b.TryGetComponent(out Collider c) && c.sharedMaterial != null).ToArray();
            Assert.Greater(loose.Length, 10);
            bool Slippery(Rigidbody b) => b.GetComponent<Collider>().sharedMaterial != null;

            // The first moves 0.6 m, the second 0.4 m, the rest stay. Physics does not run here.
            loose[0].position += Vector3.right * 0.6f;
            loose[1].position += Vector3.right * 0.4f;
            tower.TendLoosePieces(0.3f);
            Assert.IsTrue(loose.All(Slippery), "0.3 s is too soon");
            tower.TendLoosePieces(0.3f);
            Assert.IsFalse(Slippery(loose[0]), "Far enough for 0.6 s");
            for (int i = 0; i < 100; i++) tower.TendLoosePieces(1f);
            Assert.IsTrue(loose.Skip(1).All(Slippery), "Still in place, so still slippery");
        }

        [Test]
        public void NoPieceGetsFasterThanTheLimitHoweverStrongOrManyTheHits()
        {
            for (int shot = 0; shot < 4; shot++)
            {
                Hit(Front + 1.5f * shot * Vector3.up, Vector3.left, 4, 3f);   // each at the edge of the last hole
                tower.FinishBuilding();
                // Physics does not run here, so the shoves would add up.
                Assert.LessOrEqual(tower.Bodies.Max(b => b.linearVelocity.magnitude), 6.01f, $"Shot {shot}");
            }
        }

        [Test]
        public void WedgedPiecesAreTuggedOutAFewTimes()
        {
            Hit(Front, Vector3.left, 4, 0f);   // power 0: next to no shove, but the shot's direction is known
            tower.FinishBuilding();
            Rigidbody[] loose = tower.Bodies.Where(b => b.TryGetComponent(out Collider c) && c.sharedMaterial != null).ToArray();
            Assert.Greater(loose.Length, 10);
            // They are packed in the wall as they broke. Physics does not run here.
            for (int i = 1; i <= 10; i++)
            {
                foreach (Rigidbody b in loose) b.linearVelocity = Vector3.zero;
                tower.TendLoosePieces(0.3f);
                Assert.IsTrue(loose.All(b => b.linearVelocity == Vector3.zero), "Too soon");
                tower.TendLoosePieces(0.3f);
                int tugged = loose.Count(b => b.linearVelocity != Vector3.zero);
                if (i > 8) Assert.AreEqual(0, tugged, "Left alone after 8 tugs");
                else Assert.Greater(tugged, loose.Length / 2, $"Tug {i}");
                foreach (Rigidbody b in loose.Where(b => b.linearVelocity != Vector3.zero))
                {
                    Assert.AreEqual(3f, b.linearVelocity.magnitude, 1e-3f, "Gentle");
                    Assert.AreEqual(0f, b.linearVelocity.y, 1e-3f, "Sideways, never up or down");
                }
            }
        }

        [Test]
        public void APieceThatOnlyLiesThereIsNotTugged()
        {
            Hit(Front, Vector3.left, 4, 0f);
            tower.FinishBuilding();
            Rigidbody piece = tower.Bodies.First(b => b.TryGetComponent(out Collider c) && c.sharedMaterial != null);
            // Take everything else away: nothing above it and nothing beside it, as on a ledge.
            foreach (Collider c in Object.FindObjectsByType<Collider>())
                if (c.gameObject != piece.gameObject) c.enabled = false;
            Physics.SyncTransforms();
            for (int i = 0; i < 10; i++) tower.TendLoosePieces(0.6f);
            Assert.Less(piece.linearVelocity.magnitude, 0.1f);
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
                        direction, out _, out BreakResult result, Icicle.MassForPower(BaseCut.Power), Icicle.FlightSpeed);
                    cut.Report(result);
                }
                tower.ContinueBuilding(Time.frameCount + frame);
                for (physicsTime += 1f / fps; physicsTime >= Step; physicsTime -= Step) StepPhysics();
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
                StepPhysics();
                seconds += Step;
            }
            TestContext.WriteLine($"Save {save}: dropped 1 m after {seconds:0.0} s");
            Assert.Less(seconds, 6f, "Jammed");
            Assert.AreEqual(chunks, ChunksIn(top).Length, "Still one piece");
        }

        /// <summary>
        /// Load-bearing failure, slice L2: no shot at the base, only its pillars fail. Pairs side by side are the hard case: with
        /// cracks that reach only 1.5 or 2 m, the top hung on their pieces in about half of the runs. With 2.5 m in none of 40.
        /// </summary>
        [Test]
        public void TheTopDoesNotHangOnTheRubbleOfItsPillars([Values("0 3 6 9", "3 4 9 10", "4 5 6 7")] string left, [Values(1u, 2u)] uint seed)
        {
            int[] gone = Enumerable.Range(0, 12).Except(left.Split(' ').Select(int.Parse)).ToArray();
            foreach (int id in gone) tower.ObjectFor(id).SetActive(false);
            using (var ids = new Unity.Collections.NativeArray<int>(gone, Unity.Collections.Allocator.Temp)) tower.Live.Remove(ids);
            Assert.IsTrue(tower.TryBreak(170, tower.ObjectFor(170).transform.localPosition, 1, seed, out BreakResult result));
            Assert.AreEqual(4, result.Pillars.Spots);
            tower.FinishBuilding();
            Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
            float start = top.worldCenterOfMass.y, seconds = 0f;
            while (start - top.worldCenterOfMass.y < 1f && seconds < 3f)
            {
                StepPhysics();
                seconds += Step;
            }
            TestContext.WriteLine($"Slabs {left}: {result.Pillars.Pieces} pieces, dropped 1 m after {seconds:0.0} s");
            Assert.Less(seconds, 3f, "It hangs");
        }
    }
}
