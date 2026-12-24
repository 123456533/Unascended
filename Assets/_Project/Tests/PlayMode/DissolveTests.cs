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
