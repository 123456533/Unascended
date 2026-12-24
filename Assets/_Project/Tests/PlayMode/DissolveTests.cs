using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Unascended.Tests
{
    /// <summary>Dissolving pieces in the real scene, with the game running (Step 4 slice 4e). Rules: EditMode EvaporationTests.</summary>
    public class DissolveTests
    {
        private DestructibleStructure tower;
        private BaselineCaster caster;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return SceneManager.LoadSceneAsync("BaselineTest");
            yield return null;
            tower = Object.FindAnyObjectByType<DestructibleStructure>();
            caster = Object.FindAnyObjectByType<BaselineCaster>();
        }

        [TearDown]
        public void TearDown() => Time.timeScale = 1f;

        /// <summary>The same call the caster makes when an icicle hits.</summary>
        private BreakResult IcicleHits(ImpactTarget target, float power, Vector3 point, Vector3 direction)
        {
            var values = new object[] { target, power, point, direction, null };
            typeof(BaselineCaster).GetMethod("ApplyHit", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(caster, values);
            return (BreakResult)values[4];
        }

        private BreakResult ShootWall(float power, float height)
        {
            Assert.IsTrue(tower.RaycastStanding(new Vector3(0.25f, height, -12f), Vector3.forward, 100f, out RaycastHit hit));
            return IcicleHits(hit.collider.GetComponent<ImpactTarget>(), power, hit.point, Vector3.forward);
        }

        [UnityTest]
        public IEnumerator PiecesTurnIntoParticlesThatAreGoneAfterAMoment()
        {
            BreakResult result = ShootWall(1f, 9f);
            Assert.Greater(result.EvaporatedCount, 0);
            var particles = GameObject.Find("Dissolving stone").GetComponent<ParticleSystem>();
            yield return null;
            Assert.AreEqual(30 * result.EvaporatedCount, particles.particleCount);
            yield return new WaitForSeconds(0.2f);
            Assert.Greater(particles.particleCount, 0, "Halfway");
            yield return new WaitForSeconds(0.35f);
            Assert.AreEqual(0, particles.particleCount, "0.4 s are over");
        }

        [UnityTest]
        public IEnumerator RemovedDebrisDissolvesWhereItIsAndKeepsItsSpeed()
        {
            ShootWall(1f, 9f);
            tower.FinishBuilding();
            Time.timeScale = 0f;   // nothing moves from here on, so the numbers can be compared exactly
            // The heaviest single piece that does not split first.
            Rigidbody body = tower.Bodies.Where(b => b.GetComponentsInChildren<ImpactTarget>().Length == 1 &&
                tower.Fallen.SizeOf(tower.Fallen.IndexOf(b.GetComponentInChildren<ImpactTarget>().SlabId)) <= 2f).OrderByDescending(b => b.mass).First();
            // Far from everything, turned, flying and spinning.
            body.transform.SetPositionAndRotation(new Vector3(60f, 20f, 5f), Quaternion.Euler(40f, 110f, -65f));
            Physics.SyncTransforms();
            Vector3 velocity = body.linearVelocity = new Vector3(3f, -8f, 2f);
            Vector3 turning = body.angularVelocity = new Vector3(0f, 4f, 1f);
            Vector3 balance = body.worldCenterOfMass;
            var stone = body.GetComponent<MeshCollider>();
            Vector3[] corners = stone.sharedMesh.vertices;
            Matrix4x4 there = body.transform.localToWorldMatrix;
            var bounds = new Bounds(there.MultiplyPoint3x4(corners[0]), Vector3.zero);
            foreach (Vector3 c in corners) bounds.Encapsulate(there.MultiplyPoint3x4(c));
            bounds.Expand(1e-3f);

            tower.MostBodies = 0;   // so all debris has to go, this body too
            ShootWall(0.2f, 14f);
            tower.FinishBuilding();
            Assert.AreEqual(0, tower.Bodies.Count);
            var system = GameObject.Find("Dissolving debris").GetComponent<ParticleSystem>();
            int large = tower.DebrisSplitting / 4;   // chunks over 2 m, which split in 4 first
            Assert.AreEqual(10 * (tower.Dissolved.Chunks - large), system.particleCount, "10 particles for each piece");
            var all = new ParticleSystem.Particle[system.particleCount];
            system.GetParticles(all);
            ParticleSystem.Particle[] mine = all.Where(p => Vector3.Distance(p.position, balance) < 10f).ToArray();
            Assert.AreEqual(10, mine.Length);
            foreach (ParticleSystem.Particle p in mine)
            {
                Assert.IsTrue(bounds.Contains(p.position), "Inside the piece");
                Vector3 drift = p.velocity - velocity - Vector3.Cross(turning, p.position - balance);
                Assert.AreEqual(0.5f, drift.magnitude, 1e-3f, "The speed of that spot of the piece, plus the drift");
            }
            Time.timeScale = 1f;
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(0, system.particleCount, "0.4 s are over, also for what split first");
        }

        [UnityTest]
        public IEnumerator LargeRemovedChunksSplitBeforeTheyDissolveAndLeaveNothingBehind()
        {
            // With a lower limit, in a copy of the data file, because this tower has few chunks over 2 m.
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var spawner = Object.FindAnyObjectByType<TowerSpawner>();
            FieldInfo data = typeof(TowerSpawner).GetField("fracture", hidden);
            FractureData copy = Object.Instantiate((FractureData)data.GetValue(spawner));
            typeof(FractureData).GetField("dissolveWholeSize", hidden).SetValue(copy, 0.5f);
            data.SetValue(spawner, copy);   // the next test loads the scene again
            spawner.Spawn();
            tower = spawner.Structure;
            int Meshes() => Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name == "Splitting debris");

            tower.MostBodies = 0;
            ShootWall(1f, 9f);
            tower.FinishBuilding();
            int first = tower.DebrisSplitting;
            Debug.Log($"{tower.Dissolved.Chunks} chunks removed, {first} splitting pieces");
            Assert.Greater(first, 0);
            Assert.AreEqual(0, tower.Bodies.Count, "They are no bodies");
            yield return null;
            yield return null;
            Assert.Greater(Meshes(), 0, "Drawn");
            int most = 0;
            for (float t = 0f; t < 0.55f; t += Time.deltaTime)
            {
                most = Mathf.Max(most, tower.DebrisSplitting);
                Assert.LessOrEqual(tower.DebrisSplitting, 200);
                yield return null;
            }
            Assert.Greater(most, first, "Some split again");
            Assert.AreEqual(0, tower.DebrisSplitting, "Three rounds are over");
            Assert.Greater(tower.DebrisParticles, 0, "Now they are particles");
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(0, tower.DebrisParticles);
            Assert.AreEqual(0, Meshes(), "No meshes left");
            Object.Destroy(copy);
        }

        [UnityTest]
        public IEnumerator WhatRestedOnADissolvedPieceSinks()
        {
            ShootWall(1f, 9f);
            tower.FinishBuilding();
            Rigidbody[] loose = tower.Bodies.OrderByDescending(b => b.mass).Where(b => b.GetComponentsInChildren<ImpactTarget>().Length == 1).ToArray();
            Rigidbody lower = loose[0], upper = loose[loose.Length / 2];
            foreach (Rigidbody b in loose) if (b != lower && b != upper) b.isKinematic = true;
            void Put(Rigidbody body, float bottom)
            {
                body.linearVelocity = body.angularVelocity = Vector3.zero;
                body.position = body.transform.position = new Vector3(14f, 60f, 14f);
                Physics.SyncTransforms();
                body.position = body.transform.position = new Vector3(14f, 60f + bottom - body.GetComponent<Collider>().bounds.min.y, 14f);
                Physics.SyncTransforms();
            }
            Put(lower, 0.02f);
            yield return new WaitForSeconds(1f);
            lower.isKinematic = true;   // so it cannot roll away under the other one
            Put(upper, lower.GetComponent<Collider>().bounds.max.y + 0.02f);
            upper.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ;
            yield return new WaitForSeconds(0.5f);
            upper.Sleep();   // as after lying still for a while
            float before = upper.position.y;
            Assert.IsTrue(upper.IsSleeping());

            Collider stone = lower.GetComponent<Collider>();
            BreakResult result = IcicleHits(lower.GetComponent<ImpactTarget>(), 10f, stone.bounds.center, Vector3.right);
            Assert.AreEqual(result.PieceCount, result.EvaporatedCount, "All of it");
            Assert.Greater(result.PieceCount, 1);
            yield return new WaitForSeconds(1f);
            Assert.Less(upper.position.y, before - 0.2f, "It must not hang in the air");
        }
    }
}
